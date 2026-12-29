namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Keeps the "Pick" mark of photos in the hidden <c>.photo</c> folder next to the photos.
/// </summary>
public interface IPickStore
{
    /// <summary>
    /// Tells whether picks can be written for a folder.
    /// </summary>
    /// <param name="directory">The photo folder.</param>
    /// <returns><see langword="false"/> when the folder is on a card, is read-only, or holds a newer file version.</returns>
    bool CanWrite(string directory);

    /// <summary>
    /// Loads the picked file names of a folder.
    /// </summary>
    /// <param name="directory">The photo folder.</param>
    /// <returns>The file names of <see cref="PhotoItem.Primary"/>, compared without regard to case.</returns>
    IReadOnlySet<string> Load(string directory);

    /// <summary>
    /// Marks or unmarks a photo.
    /// </summary>
    /// <param name="directory">The photo folder.</param>
    /// <param name="fileName">The file name of <see cref="PhotoItem.Primary"/>.</param>
    /// <param name="picked">Whether the photo is picked.</param>
    /// <exception cref="IOException">Thrown when <see cref="CanWrite"/> is <see langword="false"/> or writing fails.</exception>
    void Set(string directory, string fileName, bool picked);
}
