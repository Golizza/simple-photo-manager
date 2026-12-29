using SimplePhotoManager.Modules.Library;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// Decodes thumbnails in the background, a few at a time, newest request first, and drops requests that are
/// cancelled before or while they run.
/// </summary>
/// <remarks>
/// Every member must be called on the user interface thread; results are delivered there through
/// <see cref="IUiDispatcher"/>.
/// </remarks>
internal sealed class ThumbnailLoader
{
    /// <summary>
    /// The largest number of images decoded at the same time, so decoding does not take every core.
    /// </summary>
    private const int _MaxParallel = 4;

    private readonly IImageDecoder _decoder;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly Dictionary<object, _Job> _jobs = new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<_Job> _pending = new();
    private int _running;

    /// <summary>
    /// Creates a loader that decodes with the given decoder.
    /// </summary>
    /// <param name="decoder">The decoder of image files.</param>
    /// <param name="uiDispatcher">Moves results back to the user interface thread.</param>
    public ThumbnailLoader(IImageDecoder decoder, IUiDispatcher uiDispatcher)
    {
        _decoder = decoder;
        _uiDispatcher = uiDispatcher;
    }

    /// <summary>
    /// Asks for a thumbnail. A request with the same key replaces the older one unless it asks for the same image.
    /// </summary>
    /// <param name="key">Identifies the requester, usually the cell that shows the thumbnail.</param>
    /// <param name="path">The full path of the image file.</param>
    /// <param name="maxLongEdge">The long edge of the thumbnail in pixels.</param>
    /// <param name="done">Called on the user interface thread with the result, unless the request is cancelled.</param>
    public void Request(object key, string path, int maxLongEdge, Action<DecodeResult> done)
    {
        if (_jobs.TryGetValue(key, out var existing))
        {
            if (existing.Path == path && existing.MaxLongEdge == maxLongEdge)
            {
                // Still waiting: move it to the front, the user is looking at it now.
                if (existing.Node.List is not null)
                {
                    _pending.Remove(existing.Node);
                    _pending.AddLast(existing.Node);
                }

                return;
            }

            Cancel(key);
        }

        var job = new _Job(key, path, maxLongEdge, done);
        _jobs.Add(key, job);
        _pending.AddLast(job.Node);
        _Pump();
    }

    /// <summary>
    /// Drops the request of a key: removes it from the queue, or cancels the decoding that is running.
    /// </summary>
    /// <param name="key">The key given to <see cref="Request"/>.</param>
    public void Cancel(object key)
    {
        if (!_jobs.Remove(key, out var job))
        {
            return;
        }

        if (job.Node.List is not null)
        {
            _pending.Remove(job.Node);
        }
        else
        {
            job.Cancellation.Cancel();
        }
    }

    /// <summary>
    /// Drops every request.
    /// </summary>
    public void CancelAll()
    {
        foreach (var key in _jobs.Keys.ToList())
        {
            Cancel(key);
        }
    }

    /// <summary>
    /// Starts waiting requests, newest first, while fewer than <see cref="_MaxParallel"/> are running.
    /// </summary>
    private void _Pump()
    {
        while (_running < _MaxParallel && _pending.Last is { } node)
        {
            _pending.RemoveLast();
            _running++;
            _ = _RunAsync(node.Value);
        }
    }

    /// <summary>
    /// Decodes one request in the background, then hands the result over on the user interface thread.
    /// </summary>
    /// <param name="job">The request to run.</param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _RunAsync(_Job job)
    {
        DecodeResult? result = null;
        try
        {
            var token = job.Cancellation.Token;
            result = await Task.Run(() => _decoder.DecodeAsync(job.Path, job.MaxLongEdge, token), token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The cell was scrolled away; nothing to show.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            result = new DecodeResult(null, DecodeError.Corrupt);
        }

        _uiDispatcher.Post(() =>
        {
            _running--;
            job.Cancellation.Dispose();
            if (_jobs.TryGetValue(job.Key, out var current) && ReferenceEquals(current, job))
            {
                _jobs.Remove(job.Key);
                if (result is not null)
                {
                    job.Done(result);
                }
            }

            _Pump();
        });
    }

    /// <summary>
    /// One thumbnail request.
    /// </summary>
    private sealed class _Job
    {
        /// <summary>
        /// Creates a request that is not queued yet.
        /// </summary>
        /// <param name="key">Identifies the requester.</param>
        /// <param name="path">The full path of the image file.</param>
        /// <param name="maxLongEdge">The long edge of the thumbnail in pixels.</param>
        /// <param name="done">Called with the result.</param>
        public _Job(object key, string path, int maxLongEdge, Action<DecodeResult> done)
        {
            Key = key;
            Path = path;
            MaxLongEdge = maxLongEdge;
            Done = done;
            Node = new LinkedListNode<_Job>(this);
        }

        /// <summary>
        /// Gets the key of the requester.
        /// </summary>
        public object Key { get; }

        /// <summary>
        /// Gets the full path of the image file.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// Gets the long edge of the thumbnail in pixels.
        /// </summary>
        public int MaxLongEdge { get; }

        /// <summary>
        /// Gets the callback that receives the result.
        /// </summary>
        public Action<DecodeResult> Done { get; }

        /// <summary>
        /// Gets the node of this request in the waiting queue; its list is <see langword="null"/> once started.
        /// </summary>
        public LinkedListNode<_Job> Node { get; }

        /// <summary>
        /// Gets the source that cancels the decoding once it has started.
        /// </summary>
        public CancellationTokenSource Cancellation { get; } = new();
    }
}
