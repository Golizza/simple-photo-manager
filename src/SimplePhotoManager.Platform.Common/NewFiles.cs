using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <inheritdoc cref="INewFiles"/>
internal sealed class NewFiles : INewFiles
{
    private const string _PartSuffix = ".spm-part";

    private readonly ICardGuard _cardGuard;

    /// <summary>
    /// Creates the service that refuses to touch paths on a memory card.
    /// </summary>
    /// <param name="cardGuard">The guard that tells whether a path is on a memory card.</param>
    public NewFiles(ICardGuard cardGuard)
    {
        _cardGuard = cardGuard;
    }

    /// <inheritdoc/>
    /// <remarks>Works for a folder that does not exist yet by asking its nearest existing parent; nothing is created.</remarks>
    public long GetFreeBytes(string directory)
    {
        var path = Path.GetFullPath(directory);
        // The drive lookup fails on a missing folder on some systems, so climb to a folder that exists.
        while (!Directory.Exists(path) && Path.GetDirectoryName(path) is { Length: > 0 } parent)
        {
            path = parent;
        }

        return new DriveInfo(path).AvailableFreeSpace;
    }

    /// <inheritdoc/>
    /// <remarks>The parent folder is created when it does not exist yet.</remarks>
    public Stream CreatePart(string finalPath)
    {
        _EnsureNotOnCard(finalPath);
        var directory = Path.GetDirectoryName(Path.GetFullPath(finalPath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        return new FileStream(finalPath + _PartSuffix, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    /// <inheritdoc/>
    public void CommitPart(string finalPath, DateTime? lastWriteTimeUtc)
    {
        _EnsureNotOnCard(finalPath);
        File.Move(finalPath + _PartSuffix, finalPath, overwrite: false);
        if (lastWriteTimeUtc is { } time)
        {
            File.SetLastWriteTimeUtc(finalPath, DateTime.SpecifyKind(time, DateTimeKind.Utc));
        }
    }

    /// <inheritdoc/>
    public void DiscardPart(string finalPath)
    {
        _EnsureNotOnCard(finalPath);
        // File.Delete throws when the parent folder is missing, so check first; a missing part file is not an error.
        var partPath = finalPath + _PartSuffix;
        if (File.Exists(partPath))
        {
            File.Delete(partPath);
        }
    }

    /// <summary>
    /// Refuses to go on when a path is on a memory card (AT-2).
    /// </summary>
    /// <param name="path">The path that is about to be written.</param>
    /// <exception cref="IOException">Thrown when <paramref name="path"/> is on a memory card.</exception>
    private void _EnsureNotOnCard(string path)
    {
        if (_cardGuard.IsOnCard(path))
        {
            throw new IOException($"Refusing to write on a memory card: {path}");
        }
    }
}
