using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <inheritdoc cref="IReadOnlyFiles"/>
internal sealed class ReadOnlyFiles : IReadOnlyFiles
{
    /// <inheritdoc/>
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc/>
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <inheritdoc/>
    /// <remarks>Hidden, system and inaccessible files are skipped.</remarks>
    public IEnumerable<FileEntry> Enumerate(string directory, bool recursive)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
        };
        return new DirectoryInfo(directory)
            .EnumerateFiles("*", options)
            .Select(file => new FileEntry(file.FullName, file.Length, file.LastWriteTimeUtc));
    }

    /// <inheritdoc/>
    /// <remarks>Folders with the hidden attribute or a name starting with a dot are skipped.</remarks>
    public IEnumerable<string> EnumerateDirectories(string directory)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        return new DirectoryInfo(directory)
            .EnumerateDirectories("*", options)
            .Where(dir => !dir.Name.StartsWith('.'))
            .Select(dir => dir.FullName);
    }

    /// <inheritdoc/>
    /// <remarks>Only drives that are ready are returned.</remarks>
    public IReadOnlyList<string> GetRoots() =>
        DriveInfo.GetDrives()
            .Where(drive => drive.IsReady)
            .Select(drive => drive.RootDirectory.FullName)
            .ToList();

    /// <inheritdoc/>
    /// <remarks>A drive that is not ready, gone or not allowed gives an empty string.</remarks>
    public string GetVolumeLabel(string root)
    {
        try
        {
            return new DriveInfo(root).VolumeLabel;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return "";
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// UNC paths are told from their text alone, device paths such as <c>\\?\C:\</c> excepted; a path with a drive
    /// letter asks the drive for its type, on Windows only.
    /// </remarks>
    public bool IsNetworkPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (path.Length > 2 && _IsSeparator(path[0]) && _IsSeparator(path[1]))
        {
            // \\?\UNC\server\share is a long UNC path; \\?\C:\ and \\.\ are local device paths.
            if (path[2] is '?' or '.')
            {
                return path.Length > 8 && path[3] == '\\' && path.AsSpan(4).StartsWith("UNC\\", StringComparison.OrdinalIgnoreCase);
            }

            return !_IsSeparator(path[2]);
        }

        if (!OperatingSystem.IsWindows() || path.Length < 2 || path[1] != ':' || !char.IsAsciiLetter(path[0]))
        {
            return false;
        }

        try
        {
            return new DriveInfo(path[..1]).DriveType == DriveType.Network;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The check runs on a thread of the pool; when it does not answer in time it is left to finish on its own, and
    /// its answer is dropped.
    /// </remarks>
    public bool CanReach(string path, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        // Task.Wait only takes a span between zero and int.MaxValue milliseconds.
        var wait = timeout < TimeSpan.Zero ? TimeSpan.Zero
            : timeout.TotalMilliseconds > int.MaxValue ? TimeSpan.FromMilliseconds(int.MaxValue)
            : timeout;
        try
        {
            var check = Task.Run(() => _DirectoryExistsSafe(path));
            return check.Wait(wait) && check.Result;
        }
        catch (Exception ex) when (ex is AggregateException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Asks whether a directory exists without letting any error out.
    /// </summary>
    /// <param name="path">The path of the directory.</param>
    /// <returns><see langword="true"/> when the directory exists; <see langword="false"/> otherwise or on error.</returns>
    private static bool _DirectoryExistsSafe(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// Tells whether a character separates the parts of a path, whatever the system.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for <c>\</c> and <c>/</c>.</returns>
    private static bool _IsSeparator(char c) => c is '\\' or '/';

    /// <inheritdoc/>
    /// <remarks>The file is opened read-only and other readers are allowed, but no writers.</remarks>
    public Stream OpenRead(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
}
