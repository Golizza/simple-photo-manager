namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Reads and writes the data files of the app itself. It is not used for photos.
/// </summary>
public interface IAppDataFiles
{
    /// <summary>
    /// Reads a text file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The content, or <see langword="null"/> when the file does not exist.</returns>
    string? ReadText(string path);

    /// <summary>
    /// Checks whether files can be written in a directory.
    /// </summary>
    /// <param name="directory">The directory to check.</param>
    /// <returns><see langword="true"/> when the directory is writable.</returns>
    bool CanWrite(string directory);

    /// <summary>
    /// Writes a text file by writing a temporary file and replacing the target, so no half-written file is left.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="content">The content to write.</param>
    void WriteText(string path, string content);
}
