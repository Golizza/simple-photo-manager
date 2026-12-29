namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Opens a folder or shows a file in the file manager of the system. Only reads; nothing is written anywhere.
/// </summary>
public interface IFileExplorer
{
    /// <summary>
    /// Opens a folder in the file manager, or the folder that holds a file with that file chosen.
    /// </summary>
    /// <param name="path">The full path of a folder or of a file.</param>
    /// <returns><see langword="true"/> when the file manager was started; <see langword="false"/> otherwise.</returns>
    bool Show(string path);

    /// <summary>
    /// Opens the "Open with" box of the system for a file, so the user picks the program that opens it.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>
    /// <see langword="true"/> when the box was shown, also when the user cancelled it; <see langword="false"/> when the
    /// box could not be opened.
    /// </returns>
    Task<bool> OpenWithAsync(string path);
}
