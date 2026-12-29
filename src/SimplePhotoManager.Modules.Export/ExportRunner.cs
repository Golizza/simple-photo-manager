using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// Exports edited photos as JPEG files.
/// </summary>
internal sealed class ExportRunner : IExportRunner
{
    private const string _DefaultFolderName = "Xuat";
    private const string _Extension = ".jpg";
    private const int _MinQuality = 60;
    private const int _MaxQuality = 100;
    private const int _MaxParallel = 4;

    private readonly IReadOnlyFiles _files;
    private readonly INewFiles _newFiles;
    private readonly ICardGuard _cardGuard;
    private readonly IEditStore _editStore;
    private readonly IExportEncoder _encoder;

    /// <summary>
    /// Creates a runner that reads photos only through read-only access and writes only new files (AT-1, AT-3).
    /// </summary>
    /// <param name="files">The read-only access used to open the photos and to see which names are taken.</param>
    /// <param name="newFiles">The access that creates the exported files.</param>
    /// <param name="cardGuard">Tells which paths are on a memory card.</param>
    /// <param name="editStore">Loads the saved edit of each photo.</param>
    /// <param name="encoder">Turns one photo into a JPEG stream.</param>
    public ExportRunner(
        IReadOnlyFiles files, INewFiles newFiles, ICardGuard cardGuard, IEditStore editStore, IExportEncoder encoder)
    {
        _files = files;
        _newFiles = newFiles;
        _cardGuard = cardGuard;
        _editStore = editStore;
        _encoder = encoder;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Target names are chosen one after another before any photo is written, so no two photos share a name; then up to
    /// <c>max(1, cores − 2)</c> photos, never more than 4, are encoded at once. A photo or target folder on a memory
    /// card fails without writing anything. A failing photo does not stop the others. Cancelling keeps the finished
    /// files, marks the rest <see cref="ExportOutcome.Cancelled"/> and returns normally.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="photoPaths"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    public async Task<IReadOnlyList<ExportItemResult>> RunAsync(
        IReadOnlyList<string> photoPaths, ExportOptions options, IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(photoPaths);
        ArgumentNullException.ThrowIfNull(options);

        var total = photoPaths.Count;
        var results = new ExportItemResult?[total];
        var jobs = _Plan(photoPaths, options, results);
        var progressState = new _ProgressState(total, progress);
        if (jobs.Count < total)
        {
            progressState.Add(total - jobs.Count);
        }

        var settings = new _EncodeSettings(
            Math.Clamp(options.Quality, _MinQuality, _MaxQuality), _MaxLongEdge(options.Size), options.KeepGps);
        var parallel = Math.Min(Math.Clamp(Environment.ProcessorCount - 2, 1, _MaxParallel), jobs.Count);
        var next = -1;

        // Encoding is synchronous and heavy, so each worker runs on the thread pool; the token is not given to
        // Task.Run because a worker that never starts would leave its photos without a result.
        var workers = Enumerable.Range(0, parallel).Select(_ => Task.Run(() =>
        {
            int index;
            while ((index = Interlocked.Increment(ref next)) < jobs.Count)
            {
                var job = jobs[index];
                var result = ct.IsCancellationRequested
                    ? new ExportItemResult(job.Source, ExportOutcome.Cancelled, null, null)
                    : _ExportOne(job, settings, ct);
                results[job.Index] = result;
                if (result.Outcome != ExportOutcome.Cancelled)
                {
                    progressState.Add(1);
                }
            }
        }));
        await Task.WhenAll(workers).ConfigureAwait(false);

        return results.Select((result, i) =>
            result ?? new ExportItemResult(photoPaths[i], ExportOutcome.Cancelled, null, null)).ToArray();
    }

    /// <summary>
    /// Chooses the target of every photo in input order and fails the photos that touch a memory card.
    /// </summary>
    /// <param name="photoPaths">The photos to export.</param>
    /// <param name="options">The choices of the user.</param>
    /// <param name="results">Receives the result of each photo that fails here.</param>
    /// <returns>The photos to encode, with their unique target paths.</returns>
    private List<_Job> _Plan(IReadOnlyList<string> photoPaths, ExportOptions options, ExportItemResult?[] results)
    {
        var jobs = new List<_Job>(photoPaths.Count);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < photoPaths.Count; i++)
        {
            var source = photoPaths[i];
            var directory = options.TargetDirectory
                ?? Path.Combine(Path.GetDirectoryName(source) ?? string.Empty, _DefaultFolderName);
            if (_cardGuard.IsOnCard(source) || _cardGuard.IsOnCard(directory))
            {
                // AT-2: nothing may be written on a memory card, and photos are never exported from one.
                results[i] = new ExportItemResult(source, ExportOutcome.Failed, null, "The photo or the target folder is on a memory card.");
                continue;
            }

            jobs.Add(new _Job(i, source, _UniqueTarget(directory, Path.GetFileNameWithoutExtension(source), taken)));
        }

        return jobs;
    }

    /// <summary>
    /// Finds the first free name <c>name.jpg</c>, <c>name_1.jpg</c>, <c>name_2.jpg</c>… in a folder and reserves it.
    /// </summary>
    /// <param name="directory">The target folder.</param>
    /// <param name="baseName">The file name of the photo without its extension.</param>
    /// <param name="taken">The paths already given to earlier photos of the batch; the chosen path is added.</param>
    /// <returns>The full target path.</returns>
    private string _UniqueTarget(string directory, string baseName, HashSet<string> taken)
    {
        for (var n = 0; ; n++)
        {
            var name = n == 0 ? baseName + _Extension : $"{baseName}_{n}{_Extension}";
            var path = Path.Combine(directory, name);
            if (!taken.Contains(path) && !_files.FileExists(path))
            {
                taken.Add(path);
                return path;
            }
        }
    }

    /// <summary>
    /// Encodes one photo into a part file and gives it its final name, removing the part file on failure.
    /// </summary>
    /// <param name="job">The photo and its target.</param>
    /// <param name="settings">The encoding settings of the batch.</param>
    /// <param name="ct">Tells whether a failure comes from cancelling.</param>
    /// <returns>The result of the photo.</returns>
    private ExportItemResult _ExportOne(_Job job, _EncodeSettings settings, CancellationToken ct)
    {
        try
        {
            var edit = _editStore.Load(job.Source);
            _newFiles.DiscardPart(job.Target);
            using (var source = _files.OpenRead(job.Source))
            using (var target = _newFiles.CreatePart(job.Target))
            {
                _encoder.Encode(
                    source, Path.GetFileName(job.Source), target, edit, settings.Quality, settings.MaxLongEdge, settings.KeepGps);
            }

            _newFiles.CommitPart(job.Target, null);
            return new ExportItemResult(job.Source, ExportOutcome.Exported, job.Target, null);
        }
        catch (OperationCanceledException)
        {
            _DiscardQuietly(job.Target);
            return new ExportItemResult(job.Source, ExportOutcome.Cancelled, null, null);
        }
        catch (Exception ex)
        {
            // One damaged photo or write error must not stop the batch (architecture §11).
            _DiscardQuietly(job.Target);
            return ct.IsCancellationRequested
                ? new ExportItemResult(job.Source, ExportOutcome.Cancelled, null, null)
                : new ExportItemResult(job.Source, ExportOutcome.Failed, null, ex.Message);
        }
    }

    /// <summary>
    /// Removes the part file of a target, ignoring a failure so that the original error is the one reported.
    /// </summary>
    /// <param name="target">The final path of the file.</param>
    private void _DiscardQuietly(string target)
    {
        try
        {
            _newFiles.DiscardPart(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The part file stays; the next export of the same name removes it before writing.
        }
    }

    /// <summary>
    /// Gives the longest allowed edge of a size choice.
    /// </summary>
    /// <param name="size">The size chosen by the user.</param>
    /// <returns>The edge in pixels, or <see langword="null"/> to keep the size.</returns>
    private static int? _MaxLongEdge(ExportSize size) => size switch
    {
        ExportSize.Edge4096 => 4096,
        ExportSize.Edge2048 => 2048,
        ExportSize.Edge1080 => 1080,
        _ => null,
    };

    /// <summary>
    /// One photo to encode.
    /// </summary>
    /// <param name="Index">The position of the photo in the input.</param>
    /// <param name="Source">The path of the photo.</param>
    /// <param name="Target">The unique path of the exported file.</param>
    private sealed record _Job(int Index, string Source, string Target);

    /// <summary>
    /// The encoding settings shared by every photo of a batch.
    /// </summary>
    /// <param name="Quality">The JPEG quality, already within 60 to 100.</param>
    /// <param name="MaxLongEdge">The longest allowed edge, or <see langword="null"/>.</param>
    /// <param name="KeepGps">Whether the GPS position is kept.</param>
    private sealed record _EncodeSettings(int Quality, int? MaxLongEdge, bool KeepGps);

    /// <summary>
    /// Counts finished photos and reports them in increasing order across threads.
    /// </summary>
    private sealed class _ProgressState
    {
        private readonly object _gate = new();
        private readonly int _total;
        private readonly IProgress<ExportProgress>? _progress;
        private int _done;

        /// <summary>
        /// Creates the counter of a batch.
        /// </summary>
        /// <param name="total">The number of photos in the batch.</param>
        /// <param name="progress">Receives the reports, or <see langword="null"/>.</param>
        public _ProgressState(int total, IProgress<ExportProgress>? progress)
        {
            _total = total;
            _progress = progress;
        }

        /// <summary>
        /// Adds finished photos and reports the new count.
        /// </summary>
        /// <param name="count">The number of photos that just finished.</param>
        public void Add(int count)
        {
            // Counting and reporting under one lock keeps the reports in increasing order.
            lock (_gate)
            {
                _done += count;
                _progress?.Report(new ExportProgress(_done, _total));
            }
        }
    }
}
