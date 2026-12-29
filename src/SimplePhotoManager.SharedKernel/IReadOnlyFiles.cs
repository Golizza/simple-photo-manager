namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Read-only access to files, used for memory cards and original photos. It has no way to write or delete.
/// </summary>
public interface IReadOnlyFiles
{
    /// <summary>
    /// Checks whether a file exists.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns><see langword="true"/> when the file exists.</returns>
    bool FileExists(string path);

    /// <summary>
    /// Checks whether a directory exists.
    /// </summary>
    /// <param name="path">The path of the directory.</param>
    /// <returns><see langword="true"/> when the directory exists.</returns>
    bool DirectoryExists(string path);

    /// <summary>
    /// Lists the files in a directory.
    /// </summary>
    /// <param name="directory">The directory to list.</param>
    /// <param name="recursive">Whether to include sub-directories.</param>
    /// <returns>The files found.</returns>
    IEnumerable<FileEntry> Enumerate(string directory, bool recursive);

    /// <summary>
    /// Lists the direct sub-directories of a directory, skipping hidden ones.
    /// </summary>
    /// <param name="directory">The directory to list.</param>
    /// <returns>The paths of the sub-directories.</returns>
    IEnumerable<string> EnumerateDirectories(string directory);

    /// <summary>
    /// Gets the drives that are currently available.
    /// </summary>
    /// <returns>The root paths of the drives.</returns>
    IReadOnlyList<string> GetRoots();

    /// <summary>
    /// Gets the name the user gave a drive, as shown by File Explorer. It never throws.
    /// </summary>
    /// <param name="root">The root path of the drive, as returned by <see cref="GetRoots"/>.</param>
    /// <returns>The name of the drive, or an empty string when it has none or it cannot be read.</returns>
    string GetVolumeLabel(string root);

    /// <summary>
    /// Tells whether a path lies on the network: a UNC path such as <c>\\server\share</c>, or a drive that Windows
    /// maps to a network share. It never throws.
    /// </summary>
    /// <param name="path">The full path of a file or folder.</param>
    /// <returns><see langword="true"/> when the path is on the network; <see langword="false"/> otherwise or when it cannot be told.</returns>
    bool IsNetworkPath(string path);

    /// <summary>
    /// Checks in the background whether a folder can be reached, giving up after a time limit. It never throws and
    /// never blocks the caller much longer than <paramref name="timeout"/>.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <param name="timeout">How long to wait for the answer.</param>
    /// <returns><see langword="true"/> when the folder exists and answered in time; <see langword="false"/> otherwise.</returns>
    bool CanReach(string path, TimeSpan timeout);

    /// <summary>
    /// Opens a file for reading.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>A readable stream of the file.</returns>
    Stream OpenRead(string path);
}
