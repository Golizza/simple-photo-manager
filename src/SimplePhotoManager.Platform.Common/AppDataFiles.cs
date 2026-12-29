using System.Text;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <inheritdoc cref="IAppDataFiles"/>
internal sealed class AppDataFiles : IAppDataFiles
{
    private const string _TempSuffix = ".tmp";
    private const string _PhotoFolderName = ".photo";

    private static readonly UTF8Encoding _Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly StringComparison _PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private readonly ICardGuard _cardGuard;
    private readonly IAppPaths _paths;
    private readonly IPhotoDataIndex _index;

    /// <summary>
    /// Creates the service that reads and writes the data files of the app.
    /// </summary>
    /// <param name="cardGuard">The guard that tells whether a path is on a memory card.</param>
    /// <param name="paths">The paths that tell where the data directory is.</param>
    /// <param name="index">The list of photo folders, told about every <c>.photo</c> folder written or read.</param>
    public AppDataFiles(ICardGuard cardGuard, IAppPaths paths, IPhotoDataIndex index)
    {
        _cardGuard = cardGuard;
        _paths = paths;
        _index = index;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only paths inside the data directory or inside a <c>.photo</c> folder are allowed. A file found inside a
    /// <c>.photo</c> folder adds the photo folder to <see cref="IPhotoDataIndex"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is not an allowed place.</exception>
    public string? ReadText(string path)
    {
        var fullPath = _EnsureAllowed(path);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        var text = File.ReadAllText(fullPath, _Utf8NoBom);
        // Folders with a .photo made before the list existed are learnt here, when the app opens them again.
        _RememberPhotoFolder(fullPath);
        return text;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A folder on a memory card is never writable. Otherwise a randomly named file is created and deleted in the
    /// folder, or in its nearest existing parent when the folder does not exist yet.
    /// </remarks>
    public bool CanWrite(string directory)
    {
        try
        {
            if (_cardGuard.IsOnCard(directory))
            {
                return false;
            }

            var existing = Path.GetFullPath(directory);
            while (!Directory.Exists(existing))
            {
                var parent = Path.GetDirectoryName(existing);
                if (string.IsNullOrEmpty(parent))
                {
                    return false;
                }

                existing = parent;
            }

            var probe = Path.Combine(existing, "." + Guid.NewGuid().ToString("N") + _TempSuffix);
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }

            File.Delete(probe);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                                          or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only paths inside the data directory or inside a <c>.photo</c> folder are allowed. The content is written as
    /// UTF-8 without BOM to <c>&lt;path&gt;.tmp</c>, flushed to disk and moved over the target; a new <c>.photo</c>
    /// folder is made hidden.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is not an allowed place.</exception>
    /// <exception cref="IOException">Thrown when <paramref name="path"/> is on a memory card, or when writing fails.</exception>
    public void WriteText(string path, string content)
    {
        var fullPath = _EnsureAllowed(path);
        if (_cardGuard.IsOnCard(fullPath))
        {
            throw new IOException($"Refusing to write on a memory card: {fullPath}");
        }

        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            _CreateDirectory(directory);
        }

        var tempPath = fullPath + _TempSuffix;
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = _Utf8NoBom.GetBytes(content);
                stream.Write(bytes, 0, bytes.Length);
                // Push the bytes to the disk before the move, so a power loss cannot leave an empty target.
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            _TryDeleteFile(tempPath);
            throw;
        }

        _RememberPhotoFolder(fullPath);
    }

    /// <summary>
    /// Adds the photo folder that holds the <c>.photo</c> folder of a path to <see cref="IPhotoDataIndex"/>; does
    /// nothing for a path in the data directory or outside any <c>.photo</c> folder.
    /// </summary>
    /// <param name="fullPath">The full path of a file that was written or read.</param>
    private void _RememberPhotoFolder(string fullPath)
    {
        if (_IsInside(fullPath, Path.GetFullPath(_paths.DataDirectory)))
        {
            return;
        }

        for (var parent = Path.GetDirectoryName(fullPath); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
        {
            if (string.Equals(Path.GetFileName(parent), _PhotoFolderName, _PathComparison))
            {
                if (Path.GetDirectoryName(parent) is { Length: > 0 } photoFolder)
                {
                    _index.Remember(photoFolder);
                }

                return;
            }
        }
    }

    /// <summary>
    /// Resolves a path and checks that it is inside the data directory or inside a <c>.photo</c> folder.
    /// </summary>
    /// <param name="path">The path given by the caller.</param>
    /// <returns>The full path, with <c>..</c> resolved.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is not an allowed place.</exception>
    private string _EnsureAllowed(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (_IsInside(fullPath, Path.GetFullPath(_paths.DataDirectory)) || _HasPhotoFolderParent(fullPath))
        {
            return fullPath;
        }

        throw new ArgumentException($"Path is outside the data directory and any .photo folder: {path}", nameof(path));
    }

    /// <summary>
    /// Checks whether a full path lies strictly below a folder.
    /// </summary>
    /// <param name="fullPath">The full path to check.</param>
    /// <param name="folder">The full path of the folder.</param>
    /// <returns><see langword="true"/> when <paramref name="fullPath"/> is below <paramref name="folder"/>.</returns>
    private static bool _IsInside(string fullPath, string folder)
    {
        var prefix = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        return fullPath.Length > prefix.Length && fullPath.StartsWith(prefix, _PathComparison);
    }

    /// <summary>
    /// Checks whether one of the parent folders of a full path is named <c>.photo</c>.
    /// </summary>
    /// <param name="fullPath">The full path to check.</param>
    /// <returns><see langword="true"/> when a parent folder is named <c>.photo</c>.</returns>
    private static bool _HasPhotoFolderParent(string fullPath)
    {
        for (var parent = Path.GetDirectoryName(fullPath); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
        {
            if (string.Equals(Path.GetFileName(parent), _PhotoFolderName, _PathComparison))
            {
                return true;
            }
        }

        return false;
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
            if (string.Equals(Path.GetFileName(current), _PhotoFolderName, _PathComparison))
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
    /// Deletes a leftover temporary file, ignoring any error so the original failure is the one reported.
    /// </summary>
    /// <param name="path">The path of the temporary file.</param>
    private static void _TryDeleteFile(string path)
    {
        try
        {
            // File.Exists is false for a folder, so a folder in the way is left alone.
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
