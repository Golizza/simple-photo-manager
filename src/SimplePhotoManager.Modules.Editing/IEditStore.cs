namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// Stores the edits of a photo next to it, in the <c>.photo</c> folder, without touching the photo file.
/// </summary>
public interface IEditStore
{
    /// <summary>
    /// Tells whether edits can be saved for photos in a folder.
    /// </summary>
    /// <param name="directory">The folder that holds the photos.</param>
    /// <returns><see langword="false"/> when the folder is on a card or cannot be written; otherwise <see langword="true"/>.</returns>
    bool CanWrite(string directory);

    /// <summary>
    /// Loads the saved edit of a photo.
    /// </summary>
    /// <param name="photoPath">The path of the photo file.</param>
    /// <returns>The saved edit, or <see cref="PhotoEdit.Default"/> when there is none or the file is damaged.</returns>
    PhotoEdit Load(string photoPath);

    /// <summary>
    /// Saves the edit of a photo. Saving <see cref="PhotoEdit.Default"/> writes the default edit and keeps the file.
    /// </summary>
    /// <param name="photoPath">The path of the photo file.</param>
    /// <param name="edit">The edit to save.</param>
    /// <exception cref="IOException">The folder cannot be written, the saved file is from a newer version, or the write fails.</exception>
    void Save(string photoPath, PhotoEdit edit);
}
