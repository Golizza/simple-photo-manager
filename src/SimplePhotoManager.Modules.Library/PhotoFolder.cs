using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Default <see cref="IPhotoFolder"/> implementation.
/// </summary>
internal sealed class PhotoFolder : IPhotoFolder
{
    /// <summary>
    /// The largest number of files whose capture time is read at the same time.
    /// </summary>
    private const int _MaxParallelReads = 6;

    private readonly IReadOnlyFiles _files;
    private readonly IMetadataReader _reader;
    private readonly TimeProvider _time;

    /// <summary>
    /// Creates a folder listing that reads files and metadata through the given services.
    /// </summary>
    /// <param name="files">The read-only file access used to list folders and open files.</param>
    /// <param name="reader">The reader that extracts the capture time from a stream.</param>
    /// <param name="time">The clock whose local time zone converts file dates to local time.</param>
    public PhotoFolder(IReadOnlyFiles files, IMetadataReader reader, TimeProvider time)
    {
        _files = files;
        _reader = reader;
        _time = time;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct)
    {
        var groups = _Merge(_files.Enumerate(directory, recursive: false));
        var takenAt = new DateTime[groups.Count];
        var options = new ParallelOptions { MaxDegreeOfParallelism = _MaxParallelReads, CancellationToken = ct };
        await Parallel.ForEachAsync(
            Enumerable.Range(0, groups.Count),
            options,
            (index, _) =>
            {
                takenAt[index] = _ReadTakenAt(groups[index].Primary);
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);

        var items = new List<PhotoItem>(groups.Count);
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            items.Add(new PhotoItem(group.Primary, group.Kind, group.PairedRaw, takenAt[index]));
        }

        items.Sort(sort == PhotoSort.TakenAt ? _CompareByTakenAt : _CompareByName);
        return items;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ListRoots() => _files.GetRoots();

    /// <inheritdoc/>
    public IReadOnlyList<string> ListSubfolders(string directory)
    {
        List<string> result;
        try
        {
            // Materialize inside the try block, because enumeration may be lazy and fail while iterating.
            result = _files.EnumerateDirectories(directory).ToList();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }

        result.Sort(NaturalNameComparer.Instance);
        return result;
    }

    /// <summary>
    /// Keeps the viewable files and merges each JPEG with the RAW file of the same name.
    /// </summary>
    /// <param name="entries">The files directly inside the folder.</param>
    /// <returns>The items without capture time, in natural name order of the primary file.</returns>
    private static List<_Group> _Merge(IEnumerable<FileEntry> entries)
    {
        var viewable = entries
            .Select(entry => (Entry: entry, Kind: FileKinds.FromPath(entry.Path)))
            .Where(file => FileKinds.IsViewable(file.Kind))
            .OrderBy(file => _FileName(file.Entry.Path), NaturalNameComparer.Instance)
            .ToList();

        // Queue the RAW files by name without extension so each JPEG takes at most one of them.
        var raws = new Dictionary<string, Queue<FileEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in viewable.Where(file => file.Kind == FileKind.Raw))
        {
            var stem = _Stem(file.Entry.Path);
            if (!raws.TryGetValue(stem, out var queue))
            {
                queue = new Queue<FileEntry>();
                raws.Add(stem, queue);
            }

            queue.Enqueue(file.Entry);
        }

        var paired = new HashSet<FileEntry>(ReferenceEqualityComparer.Instance);
        var result = new List<_Group>(viewable.Count);
        foreach (var file in viewable.Where(file => file.Kind == FileKind.Jpeg))
        {
            FileEntry? raw = null;
            if (raws.TryGetValue(_Stem(file.Entry.Path), out var queue) && queue.Count > 0)
            {
                raw = queue.Dequeue();
                paired.Add(raw);
            }

            result.Add(new _Group(file.Entry, file.Kind, raw));
        }

        foreach (var file in viewable.Where(file => file.Kind != FileKind.Jpeg && !paired.Contains(file.Entry)))
        {
            result.Add(new _Group(file.Entry, file.Kind, null));
        }

        return result;
    }

    /// <summary>
    /// Reads the local capture time of a file, falling back to its local write time.
    /// </summary>
    /// <param name="entry">The file to read.</param>
    /// <returns>The capture time from the metadata, or the last write time in the local time zone.</returns>
    private DateTime _ReadTakenAt(FileEntry entry)
    {
        try
        {
            using var stream = _files.OpenRead(entry.Path);
            var taken = _reader.Read(stream, _FileName(entry.Path)).TakenAt;
            if (taken is { } value)
            {
                return value;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file that cannot be opened is still listed, dated by its last write time.
        }

        var utc = DateTime.SpecifyKind(entry.LastWriteTimeUtc, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, _time.LocalTimeZone);
        return DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
    }

    /// <summary>
    /// Orders items by capture time, then by natural name.
    /// </summary>
    /// <param name="x">The first item.</param>
    /// <param name="y">The second item.</param>
    /// <returns>A negative number when <paramref name="x"/> comes first, zero when equal, a positive number otherwise.</returns>
    private static int _CompareByTakenAt(PhotoItem x, PhotoItem y)
    {
        var byTime = x.TakenAt.CompareTo(y.TakenAt);
        return byTime != 0 ? byTime : _CompareByName(x, y);
    }

    /// <summary>
    /// Orders items by the natural name of their primary file.
    /// </summary>
    /// <param name="x">The first item.</param>
    /// <param name="y">The second item.</param>
    /// <returns>A negative number when <paramref name="x"/> comes first, zero when equal, a positive number otherwise.</returns>
    private static int _CompareByName(PhotoItem x, PhotoItem y)
    {
        var byName = NaturalNameComparer.Instance.Compare(_FileName(x.Primary.Path), _FileName(y.Primary.Path));
        return byName != 0 ? byName : string.CompareOrdinal(x.Primary.Path, y.Primary.Path);
    }

    /// <summary>
    /// Gets the file name part of a path, accepting both <c>/</c> and <c>\</c> as separators.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The text after the last separator, or the whole path when there is none.</returns>
    private static string _FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>
    /// Gets the file name of a path without its extension.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The file name up to its last dot, or the whole file name when it has no dot.</returns>
    private static string _Stem(string path)
    {
        var name = _FileName(path);
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    /// <summary>
    /// A listed item before its capture time is known.
    /// </summary>
    /// <param name="Primary">The file that is shown.</param>
    /// <param name="Kind">The kind of <paramref name="Primary"/>.</param>
    /// <param name="PairedRaw">The RAW file paired with <paramref name="Primary"/>, or <see langword="null"/>.</param>
    private sealed record _Group(FileEntry Primary, FileKind Kind, FileEntry? PairedRaw);
}
