namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Moves photos to the Recycle Bin of the operating system. It is the only way the app removes a photo, and it never
/// deletes a file for good (AT-4).
/// </summary>
public interface IRecycleBin
{
    /// <summary>
    /// Tells whether files at a path can be moved to the Recycle Bin.
    /// </summary>
    /// <param name="path">The path of a photo or of the folder that holds it.</param>
    /// <returns>
    /// <see langword="false"/> when the drive has no Recycle Bin (for example a network drive) or the path is on a
    /// memory card.
    /// </returns>
    bool IsAvailable(string path);

    /// <summary>
    /// Moves files to the Recycle Bin, so the user can restore them. A file that would be deleted for good is left
    /// where it is.
    /// </summary>
    /// <param name="paths">The full paths of the files, for example a JPEG and its RAW pair.</param>
    /// <exception cref="IOException">Thrown when a file could not be moved to the Recycle Bin.</exception>
    /// <exception cref="NotSupportedException">Thrown when the system has no Recycle Bin.</exception>
    void Send(IReadOnlyList<string> paths);
}
