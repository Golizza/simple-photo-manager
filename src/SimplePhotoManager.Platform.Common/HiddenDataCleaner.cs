using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Counts and deletes the hidden data in the <c>.photo</c> folders of the remembered photo folders.
/// </summary>
/// <remarks>
/// Only edit files, Pick lists, their damaged copies and the saved originals are touched; any other file in a
/// <c>.photo</c> folder stays, and so does the folder. Links are never followed and folders on a memory card are left
/// alone (AT-2). This is the only place that deletes saved originals (the exception of AT-1).
/// </remarks>
internal sealed class HiddenDataCleaner : IHiddenDataCleaner
{
    private const string _PhotoFolderName = ".photo";
    private const string _EditsFolderName = "edits";
    private const string _OriginalsFolderName = "originals";
    private const string _PicksFileName = "picks.json";
    private const string _EditSuffix = ".json";
    private const string _DamagedMarker = ".hong-";

    private readonly IPhotoDataIndex _index;
    private readonly ICardGuard _cardGuard;

    /// <summary>
    /// Creates the cleaner over the list of photo folders.
    /// </summary>
    /// <param name="index">The photo folders whose <c>.photo</c> folder is looked at.</param>
    /// <param name="cardGuard">Tells which folders are on a memory card and must not be touched.</param>
    public HiddenDataCleaner(IPhotoDataIndex index, ICardGuard cardGuard)
    {
        _index = index;
        _cardGuard = cardGuard;
    }

    /// <summary>
    /// What a file of the hidden data is.
    /// </summary>
    private enum _Kind
    {
        /// <summary>An edit file, <c>edits/*.json</c>.</summary>
        Edit,

        /// <summary>The Pick list, <c>picks.json</c>.</summary>
        Pick,

        /// <summary>A saved original in <c>originals/</c>.</summary>
        Original,

        /// <summary>A damaged copy of an edit file or of the Pick list; deleted but not counted.</summary>
        Damaged,
    }

    /// <summary>
    /// What was found in one photo folder.
    /// </summary>
    private enum _State
    {
        /// <summary>The folder or its <c>.photo</c> folder is gone.</summary>
        Missing,

        /// <summary>The folder is on a memory card or cannot be looked at safely; it is skipped.</summary>
        Skipped,

        /// <summary>The <c>.photo</c> folder was listed.</summary>
        Listed,
    }

    /// <inheritdoc/>
    /// <remarks>Folders on a memory card, behind a link or that cannot be read count as skipped.</remarks>
    public HiddenDataSummary Measure(CancellationToken ct)
    {
        var totals = new _Totals();
        foreach (var folder in _index.Folders())
        {
            ct.ThrowIfCancellationRequested();
            var state = _List(folder, out var files);
            if (state == _State.Skipped)
            {
                totals.Skipped++;
                continue;
            }

            if (files.Count == 0)
            {
                continue;
            }

            totals.Folders++;
            foreach (var (path, kind) in files)
            {
                totals.Add(kind, _SizeOf(path));
            }
        }

        return totals.ToSummary();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Empty <c>edits/</c>, <c>originals/</c> and <c>.photo/</c> folders are removed afterwards. A folder that is gone
    /// or has no hidden data left is removed from <see cref="IPhotoDataIndex"/>. A file that cannot be deleted is
    /// skipped and the deleting goes on.
    /// </remarks>
    public HiddenDataSummary Clean(IProgress<int>? progress, CancellationToken ct)
    {
        var totals = new _Totals();
        var deleted = 0;
        foreach (var folder in _index.Folders())
        {
            ct.ThrowIfCancellationRequested();
            var state = _List(folder, out var files);
            if (state == _State.Missing)
            {
                _index.Forget(folder);
                continue;
            }

            if (state == _State.Skipped)
            {
                totals.Skipped++;
                continue;
            }

            var failed = 0;
            var deletedHere = 0;
            foreach (var (path, kind) in files)
            {
                // Checked before each file, so a cancel stops after the file being deleted.
                ct.ThrowIfCancellationRequested();
                var size = _SizeOf(path);
                try
                {
                    File.Delete(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                               or System.Security.SecurityException)
                {
                    failed++;
                    totals.Skipped++;
                    continue;
                }

                deletedHere++;
                totals.Add(kind, size);
                deleted++;
                progress?.Report(deleted);
            }

            if (deletedHere > 0)
            {
                totals.Folders++;
            }

            var photo = Path.Combine(folder, _PhotoFolderName);
            _DeleteIfEmpty(Path.Combine(photo, _EditsFolderName));
            _DeleteIfEmpty(Path.Combine(photo, _OriginalsFolderName));
            _DeleteIfEmpty(photo);
            if (failed == 0)
            {
                _index.Forget(folder);
            }
        }

        return totals.ToSummary();
    }

    /// <summary>
    /// Lists the hidden data files of one photo folder without following any link.
    /// </summary>
    /// <param name="folder">The photo folder.</param>
    /// <param name="files">The files of the hidden data with what they are; empty unless the folder was listed.</param>
    /// <returns>Whether the folder is gone, skipped or listed.</returns>
    private _State _List(string folder, out List<(string Path, _Kind Kind)> files)
    {
        files = [];
        try
        {
            if (!Directory.Exists(folder))
            {
                return _State.Missing;
            }

            if (_cardGuard.IsOnCard(folder))
            {
                return _State.Skipped;
            }

            var photo = Path.Combine(folder, _PhotoFolderName);
            if (_IsLink(photo))
            {
                return _State.Skipped;
            }

            if (!Directory.Exists(photo))
            {
                return _State.Missing;
            }

            var edits = Path.Combine(photo, _EditsFolderName);
            var originals = Path.Combine(photo, _OriginalsFolderName);
            if (_IsLink(edits) || _IsLink(originals))
            {
                return _State.Skipped;
            }

            if (Directory.Exists(edits))
            {
                foreach (var path in Directory.EnumerateFiles(edits))
                {
                    var name = Path.GetFileName(path);
                    if (name.EndsWith(_EditSuffix, StringComparison.OrdinalIgnoreCase))
                    {
                        files.Add((path, _Kind.Edit));
                    }
                    else if (name.Contains(_EditSuffix + _DamagedMarker, StringComparison.OrdinalIgnoreCase))
                    {
                        files.Add((path, _Kind.Damaged));
                    }
                }
            }

            foreach (var path in Directory.EnumerateFiles(photo))
            {
                var name = Path.GetFileName(path);
                if (string.Equals(name, _PicksFileName, StringComparison.OrdinalIgnoreCase))
                {
                    files.Add((path, _Kind.Pick));
                }
                else if (name.StartsWith(_PicksFileName + _DamagedMarker, StringComparison.OrdinalIgnoreCase))
                {
                    files.Add((path, _Kind.Damaged));
                }
            }

            if (Directory.Exists(originals))
            {
                foreach (var path in Directory.EnumerateFiles(originals))
                {
                    files.Add((path, _Kind.Original));
                }
            }

            return _State.Listed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            files = [];
            return _State.Skipped;
        }
    }

    /// <summary>
    /// Tells whether a path is a symbolic link or a junction.
    /// </summary>
    /// <param name="path">The path to look at; it may not exist.</param>
    /// <returns><see langword="true"/> when the path exists and is a link of any kind.</returns>
    private static bool _IsLink(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists && !Directory.Exists(path))
        {
            // A dangling link is neither a file nor a folder, yet still has the reparse point attribute.
            return info.LinkTarget is not null;
        }

        return info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    /// <summary>
    /// Reads the size of a file.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The size in bytes, or 0 when it cannot be read.</returns>
    private static long _SizeOf(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Removes a folder when it is there and holds nothing; ignores any error.
    /// </summary>
    /// <param name="directory">The full path of the folder.</param>
    private static void _DeleteIfEmpty(string directory)
    {
        try
        {
            if (Directory.Exists(directory) && !_IsLink(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory, recursive: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or System.Security.SecurityException)
        {
            // The folder stays; it holds no hidden data any more.
        }
    }

    /// <summary>
    /// Adds up the counts of a measuring or a deleting.
    /// </summary>
    private sealed class _Totals
    {
        /// <summary>Gets or sets the number of folders with hidden data.</summary>
        public int Folders { get; set; }

        /// <summary>Gets or sets the number of edit files.</summary>
        public int Edits { get; set; }

        /// <summary>Gets or sets the number of Pick lists.</summary>
        public int Picks { get; set; }

        /// <summary>Gets or sets the number of saved originals.</summary>
        public int Originals { get; set; }

        /// <summary>Gets or sets the total size in bytes.</summary>
        public long Bytes { get; set; }

        /// <summary>Gets or sets the number of folders and files skipped.</summary>
        public int Skipped { get; set; }

        /// <summary>
        /// Adds one file.
        /// </summary>
        /// <param name="kind">What the file is.</param>
        /// <param name="size">Its size in bytes.</param>
        public void Add(_Kind kind, long size)
        {
            Bytes += size;
            switch (kind)
            {
                case _Kind.Edit:
                    Edits++;
                    break;
                case _Kind.Pick:
                    Picks++;
                    break;
                case _Kind.Original:
                    Originals++;
                    break;
                case _Kind.Damaged:
                    break;
            }
        }

        /// <summary>
        /// Builds the result.
        /// </summary>
        /// <returns>The counts as a <see cref="HiddenDataSummary"/>.</returns>
        public HiddenDataSummary ToSummary() => new(Folders, Edits, Picks, Originals, Bytes, Skipped);
    }
}
