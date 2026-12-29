using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Replaces the content of an original photo after keeping its first original in <c>.photo/originals/</c>.
/// </summary>
internal sealed class OriginalFiles : IOriginalFiles
{
    private const string _PartSuffix = ".spm-part";
    private const string _PhotoFolderName = ".photo";
    private const string _OriginalsFolderName = "originals";
    private const int _BufferSize = 81920;

    private readonly ICardGuard _cardGuard;
    private readonly IReadOnlyFiles _files;
    private readonly IPhotoDataIndex _index;

    /// <summary>
    /// Creates the service that reads photos through read-only access and refuses every path on a memory card.
    /// </summary>
    /// <param name="cardGuard">The guard that tells whether a path is on a memory card.</param>
    /// <param name="files">The read-only access used to read the photo and its backup.</param>
    /// <param name="index">The list of photo folders, told about every folder that gets a backup.</param>
    public OriginalFiles(ICardGuard cardGuard, IReadOnlyFiles files, IPhotoDataIndex index)
    {
        _cardGuard = cardGuard;
        _files = files;
        _index = index;
    }

    /// <inheritdoc/>
    public string BackupPath(string photoPath)
    {
        _EnsureNotOnCard(photoPath);
        return _Backup(photoPath);
    }

    /// <inheritdoc/>
    public bool HasBackup(string photoPath)
    {
        _EnsureNotOnCard(photoPath);
        return File.Exists(_Backup(photoPath));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A new <c>.photo</c> folder is made hidden. A copy that differs from the photo is removed. The folder of the photo
    /// is added to <see cref="IPhotoDataIndex"/>.
    /// </remarks>
    public void EnsureBackup(string photoPath)
    {
        _EnsureNotOnCard(photoPath);
        var backup = _Backup(photoPath);
        if (Path.GetDirectoryName(Path.GetFullPath(photoPath)) is { Length: > 0 } photoFolder)
        {
            _index.Remember(photoFolder);
        }

        if (File.Exists(backup))
        {
            return;
        }

        var directory = Path.GetDirectoryName(backup);
        if (!string.IsNullOrEmpty(directory))
        {
            _CreateDirectory(directory);
        }

        var part = backup + _PartSuffix;
        try
        {
            using (var source = _files.OpenRead(photoPath))
            using (var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(target, _BufferSize);
                target.Flush(flushToDisk: true);
            }

            // Read the photo again, so a bad read or a bad write of the copy is caught before the photo is replaced.
            using (var photo = _files.OpenRead(photoPath))
            using (var copy = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (!_SameContent(photo, copy))
                {
                    throw new IOException($"The backup copy differs from the photo: {photoPath}");
                }
            }

            File.Move(part, backup, overwrite: false);
        }
        catch
        {
            _TryDeleteFile(part);
            throw;
        }
    }

    /// <inheritdoc/>
    /// <remarks>The content is flushed to disk before the part file is moved over the photo.</remarks>
    public void Replace(string photoPath, Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _EnsureNotOnCard(photoPath);
        if (!File.Exists(_Backup(photoPath)))
        {
            throw new IOException($"The photo has no backup yet: {photoPath}");
        }

        _WriteOver(photoPath, content);
    }

    /// <inheritdoc/>
    public void Restore(string photoPath)
    {
        _EnsureNotOnCard(photoPath);
        var backup = _Backup(photoPath);
        if (!File.Exists(backup))
        {
            throw new IOException($"The photo has no backup: {photoPath}");
        }

        using var source = _files.OpenRead(backup);
        _WriteOver(photoPath, source);
    }

    /// <summary>
    /// Writes a stream to the part file of a photo, flushes it to disk, then moves it over the photo.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <param name="content">The new content of the photo.</param>
    /// <exception cref="IOException">Thrown when writing or moving fails; the part file is removed.</exception>
    private static void _WriteOver(string photoPath, Stream content)
    {
        var part = photoPath + _PartSuffix;
        try
        {
            // A fresh file written now, so the photo gets the time of the replacement as its last write time.
            using (var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                content.CopyTo(target, _BufferSize);
                target.Flush(flushToDisk: true);
            }

            // A rename on the same folder: the photo is either the old file or the new one, never half written.
            File.Move(part, photoPath, overwrite: true);
        }
        catch
        {
            _TryDeleteFile(part);
            throw;
        }
    }

    /// <summary>
    /// Builds the backup path of a photo without checking the card.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns>The full path of the backup.</returns>
    private static string _Backup(string photoPath)
    {
        var directory = Path.GetDirectoryName(photoPath) ?? string.Empty;
        return Path.Combine(directory, _PhotoFolderName, _OriginalsFolderName, Path.GetFileName(photoPath));
    }

    /// <summary>
    /// Compares two streams byte by byte to their ends.
    /// </summary>
    /// <param name="first">The first stream.</param>
    /// <param name="second">The second stream.</param>
    /// <returns><see langword="true"/> when both hold the same bytes.</returns>
    private static bool _SameContent(Stream first, Stream second)
    {
        var a = new byte[_BufferSize];
        var b = new byte[_BufferSize];
        while (true)
        {
            var readA = first.ReadAtLeast(a, a.Length, throwOnEndOfStream: false);
            var readB = second.ReadAtLeast(b, b.Length, throwOnEndOfStream: false);
            if (readA != readB || !a.AsSpan(0, readA).SequenceEqual(b.AsSpan(0, readB)))
            {
                return false;
            }

            if (readA == 0)
            {
                return true;
            }
        }
    }

    /// <summary>
    /// Refuses to go on when a path is on a memory card (AT-2).
    /// </summary>
    /// <param name="path">The path that is about to be used.</param>
    /// <exception cref="IOException">Thrown when <paramref name="path"/> is on a memory card.</exception>
    private void _EnsureNotOnCard(string path)
    {
        if (_cardGuard.IsOnCard(path))
        {
            throw new IOException($"Refusing to touch a photo on a memory card: {path}");
        }
    }

    /// <summary>
    /// Creates a folder and its missing parents, and hides every <c>.photo</c> folder that it creates.
    /// </summary>
    /// <param name="directory">The full path of the folder.</param>
    private static void _CreateDirectory(string directory)
    {
        var newPhotoFolders = new List<string>();
        for (var current = directory; !string.IsNullOrEmpty(current) && !Directory.Exists(current); current = Path.GetDirectoryName(current))
        {
            if (string.Equals(Path.GetFileName(current), _PhotoFolderName, StringComparison.OrdinalIgnoreCase))
            {
                newPhotoFolders.Add(current);
            }
        }

        Directory.CreateDirectory(directory);
        // Only Windows keeps a Hidden attribute; other systems hide the folder by its leading dot.
        if (OperatingSystem.IsWindows())
        {
            foreach (var folder in newPhotoFolders)
            {
                var info = new DirectoryInfo(folder);
                info.Attributes |= FileAttributes.Hidden;
            }
        }
    }

    /// <summary>
    /// Deletes a leftover part file, ignoring any error so the original failure is the one reported.
    /// </summary>
    /// <param name="path">The path of the part file.</param>
    private static void _TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done; the caller gets the first error.
        }
    }
}
