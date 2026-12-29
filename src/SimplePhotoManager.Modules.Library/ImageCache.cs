namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Keeps recently decoded photos in memory, so stepping through a folder does not wait for the decoder, and decodes
/// the photos the user is likely to see next in the background.
/// </summary>
/// <remarks>
/// Entries are keyed by path and long edge. The size of an entry is the length of its pixel buffer; when the total
/// passes the limit, the entries used the longest time ago are dropped. Every member can be called from any thread;
/// the internal lock is only held for bookkeeping, never while decoding.
/// </remarks>
public sealed class ImageCache
{
    private readonly IImageDecoder _decoder;
    private readonly long _maxBytes;
    private readonly Lock _gate = new();
    private readonly Dictionary<_Key, _Entry> _entries = [];

    /// <summary>
    /// The finished entries, used the longest time ago first.
    /// </summary>
    private readonly LinkedList<_Entry> _order = new();

    private long _bytes;

    /// <summary>
    /// Creates an empty cache in front of a decoder.
    /// </summary>
    /// <param name="decoder">Decodes the files that are not in memory yet.</param>
    /// <param name="maxBytes">The largest total size of the pixels kept in memory, in bytes.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="decoder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxBytes"/> is negative.</exception>
    public ImageCache(IImageDecoder decoder, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(decoder);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        _decoder = decoder;
        _maxBytes = maxBytes;
    }

    /// <summary>
    /// Gets a decoded photo from memory, joins the decoding of it that is already running, or starts decoding it.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="maxLongEdge">The long edge wanted, or <see langword="null"/> for every pixel.</param>
    /// <param name="ct">
    /// Stops waiting. The decoding itself stops too unless another caller or <see cref="Prefetch"/> still wants it.
    /// </param>
    /// <returns>The result of the decoder; a failed result is kept too, since decoding again would fail the same way.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled before the result is ready.</exception>
    public async Task<DecodeResult> GetAsync(string path, int? maxLongEdge, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ct.ThrowIfCancellationRequested();

        var key = new _Key(path, maxLongEdge);
        _Entry entry;
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out entry!))
            {
                entry = _Start(key);
            }

            if (entry.Result is { } ready)
            {
                _Touch(entry);
                return ready;
            }

            entry.Waiters++;
        }

        try
        {
            return await entry.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                entry.Waiters--;
                if (entry.Waiters == 0 && !entry.Prefetched)
                {
                    _Cancel(entry);
                }
            }
        }
    }

    /// <summary>
    /// Decodes photos in the background so a later <see cref="GetAsync"/> finds them ready. Photos asked for by an
    /// earlier call and missing from this one stop decoding, unless a caller of <see cref="GetAsync"/> waits for them.
    /// </summary>
    /// <param name="paths">The full paths of the photos likely to be shown next, the most likely first.</param>
    /// <param name="maxLongEdge">The long edge wanted, or <see langword="null"/> for every pixel.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="paths"/> is <see langword="null"/>.</exception>
    public void Prefetch(IReadOnlyList<string> paths, int? maxLongEdge)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var wanted = new HashSet<_Key>();
        foreach (var path in paths)
        {
            if (!string.IsNullOrEmpty(path))
            {
                wanted.Add(new _Key(path, maxLongEdge));
            }
        }

        lock (_gate)
        {
            foreach (var entry in _entries.Values.Where(e => e.Prefetched && !wanted.Contains(e.Key)).ToList())
            {
                entry.Prefetched = false;
                if (entry.Waiters == 0)
                {
                    _Cancel(entry);
                }
            }

            foreach (var key in wanted)
            {
                if (!_entries.TryGetValue(key, out var entry))
                {
                    entry = _Start(key);
                }

                if (entry.Result is null)
                {
                    entry.Prefetched = true;
                }
                else
                {
                    // About to be shown: keep it from being the next one dropped.
                    _Touch(entry);
                }
            }
        }
    }

    /// <summary>
    /// Drops every decoded copy of a file, whatever size it was decoded at, so the next request decodes it again.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    public void Invalidate(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        lock (_gate)
        {
            // A decoding still running is only forgotten, not cancelled: its waiters still get the old pixels, but
            // _Finish no longer keeps them, so the next request decodes the new file.
            foreach (var entry in _entries.Values.Where(e => e.Key.Path == path).ToList())
            {
                _Remove(entry);
            }
        }
    }

    /// <summary>
    /// Adds an entry for a key and starts decoding it on the thread pool. Must be called while holding the lock.
    /// </summary>
    /// <param name="key">The photo and size to decode.</param>
    /// <returns>The new entry, already in the table.</returns>
    private _Entry _Start(_Key key)
    {
        var entry = new _Entry(key);
        _entries.Add(key, entry);

        // On the thread pool, so the decoding never runs inside the lock or on the caller's thread.
        var token = entry.Cancellation.Token;
        // No token for Task.Run itself: the body must always run, so it releases the cancellation source.
        entry.Task = Task.Run(() => _DecodeAsync(entry, token), CancellationToken.None);
        return entry;
    }

    /// <summary>
    /// Decodes the photo of an entry, then keeps the result in memory unless the entry was dropped meanwhile.
    /// </summary>
    /// <param name="entry">The entry to fill.</param>
    /// <param name="token">Stops the decoding when nobody wants the photo any more.</param>
    /// <returns>The result of the decoder.</returns>
    private async Task<DecodeResult> _DecodeAsync(_Entry entry, CancellationToken token)
    {
        try
        {
            var result = await _decoder.DecodeAsync(entry.Key.Path, entry.Key.MaxLongEdge, token)
                .ConfigureAwait(false);
            lock (_gate)
            {
                _Finish(entry, result);
            }

            return result;
        }
        catch
        {
            lock (_gate)
            {
                // A failed or cancelled decoding is not kept: the next request tries again.
                _Remove(entry);
                _DisposeCancellation(entry);
            }

            throw;
        }
    }

    /// <summary>
    /// Keeps a finished result, then drops the entries used the longest time ago while the total is over the limit.
    /// Must be called while holding the lock.
    /// </summary>
    /// <param name="entry">The entry that finished.</param>
    /// <param name="result">The result of the decoder.</param>
    private void _Finish(_Entry entry, DecodeResult result)
    {
        _DisposeCancellation(entry);
        if (!_entries.TryGetValue(entry.Key, out var current) || !ReferenceEquals(current, entry))
        {
            // Cancelled while the decoder was finishing anyway: nobody wants it any more.
            return;
        }

        entry.Result = result;
        entry.Bytes = result.Image?.Bgra.LongLength ?? 0;
        _bytes += entry.Bytes;
        _order.AddLast(entry.Node);

        var node = _order.First;
        while (_bytes > _maxBytes && node is not null)
        {
            var next = node.Next;
            _Remove(node.Value);
            node = next;
        }
    }

    /// <summary>
    /// Stops the decoding of an entry that is still running and forgets it. Finished entries stay in memory.
    /// Must be called while holding the lock.
    /// </summary>
    /// <param name="entry">The entry nobody waits for any more.</param>
    private void _Cancel(_Entry entry)
    {
        if (entry.Result is not null)
        {
            return;
        }

        _Remove(entry);
        if (!entry.Ended)
        {
            entry.Cancellation.Cancel();
        }
    }

    /// <summary>
    /// Takes an entry out of the table and out of the use order. Must be called while holding the lock.
    /// </summary>
    /// <param name="entry">The entry to forget.</param>
    private void _Remove(_Entry entry)
    {
        if (_entries.TryGetValue(entry.Key, out var current) && ReferenceEquals(current, entry))
        {
            _entries.Remove(entry.Key);
        }

        if (entry.Node.List is not null)
        {
            _order.Remove(entry.Node);
            _bytes -= entry.Bytes;
        }
    }

    /// <summary>
    /// Marks a finished entry as just used, so it is dropped last. Must be called while holding the lock.
    /// </summary>
    /// <param name="entry">The entry that was read.</param>
    private void _Touch(_Entry entry)
    {
        if (entry.Node.List is not null)
        {
            _order.Remove(entry.Node);
            _order.AddLast(entry.Node);
        }
    }

    /// <summary>
    /// Releases the cancellation source of an entry once its decoding has ended. Must be called while holding the
    /// lock, so no other thread cancels it at the same time.
    /// </summary>
    /// <param name="entry">The entry whose decoding ended.</param>
    private static void _DisposeCancellation(_Entry entry)
    {
        if (!entry.Ended)
        {
            entry.Ended = true;
            entry.Cancellation.Dispose();
        }
    }

    /// <summary>
    /// Identifies a cached photo: the file and the long edge it was decoded for.
    /// </summary>
    /// <param name="Path">The full path of the file.</param>
    /// <param name="MaxLongEdge">The long edge asked for, or <see langword="null"/> for every pixel.</param>
    private readonly record struct _Key(string Path, int? MaxLongEdge);

    /// <summary>
    /// One photo in memory or being decoded.
    /// </summary>
    private sealed class _Entry
    {
        /// <summary>
        /// Creates an entry whose decoding has not started yet.
        /// </summary>
        /// <param name="key">The photo and size of the entry.</param>
        public _Entry(_Key key)
        {
            Key = key;
            Node = new LinkedListNode<_Entry>(this);
        }

        /// <summary>
        /// Gets the photo and size of the entry.
        /// </summary>
        public _Key Key { get; }

        /// <summary>
        /// Gets the node of the entry in the use order; its list is <see langword="null"/> until the decoding finished.
        /// </summary>
        public LinkedListNode<_Entry> Node { get; }

        /// <summary>
        /// Gets the source that stops the decoding; disposed once <see cref="Ended"/> is set.
        /// </summary>
        public CancellationTokenSource Cancellation { get; } = new();

        /// <summary>
        /// Gets or sets a value indicating whether the decoding ended and <see cref="Cancellation"/> was disposed.
        /// </summary>
        public bool Ended { get; set; }

        /// <summary>
        /// Gets or sets the decoding, which ends with the result. Set right after the entry is created.
        /// </summary>
        public Task<DecodeResult> Task { get; set; } = null!;

        /// <summary>
        /// Gets or sets the result once the decoding finished; <see langword="null"/> while it runs.
        /// </summary>
        public DecodeResult? Result { get; set; }

        /// <summary>
        /// Gets or sets the size of the pixels of the result in bytes; 0 while running or when decoding failed.
        /// </summary>
        public long Bytes { get; set; }

        /// <summary>
        /// Gets or sets how many callers of <see cref="GetAsync"/> wait for the decoding.
        /// </summary>
        public int Waiters { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the last <see cref="Prefetch"/> asked for this photo.
        /// </summary>
        public bool Prefetched { get; set; }
    }
}
