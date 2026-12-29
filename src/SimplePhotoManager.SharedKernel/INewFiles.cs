namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Creates new files only. It has no way to overwrite or delete an existing file other than a leftover part file.
/// </summary>
public interface INewFiles
{
    /// <summary>
    /// Gets the free space of the drive that holds a directory.
    /// </summary>
    /// <param name="directory">The directory to check.</param>
    /// <returns>The free space in bytes.</returns>
    long GetFreeBytes(string directory);

    /// <summary>
    /// Creates the part file of a file that is being copied.
    /// </summary>
    /// <param name="finalPath">The final path of the file; the part file is this path plus <c>.spm-part</c>.</param>
    /// <returns>A writable stream of the new part file.</returns>
    /// <exception cref="IOException">Thrown when the part file already exists or the path is on a memory card.</exception>
    Stream CreatePart(string finalPath);

    /// <summary>
    /// Renames the part file to its final name.
    /// </summary>
    /// <param name="finalPath">The final path of the file.</param>
    /// <param name="lastWriteTimeUtc">The last write time to set, or <see langword="null"/> to keep the current one.</param>
    /// <exception cref="IOException">Thrown when a file already exists at the final path or the path is on a memory card.</exception>
    void CommitPart(string finalPath, DateTime? lastWriteTimeUtc);

    /// <summary>
    /// Deletes the part file of a file, and nothing else.
    /// </summary>
    /// <param name="finalPath">The final path of the file.</param>
    /// <exception cref="IOException">Thrown when the path is on a memory card.</exception>
    void DiscardPart(string finalPath);
}
