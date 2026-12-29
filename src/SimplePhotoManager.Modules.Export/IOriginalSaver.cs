namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// Writes the saved edit of a photo into the photo file itself, and brings the first original back.
/// </summary>
public interface IOriginalSaver
{
    /// <summary>
    /// Tells whether a photo may be saved into: a JPEG, not on a memory card, in a folder where edits can be written.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns><see langword="true"/> when <see cref="Save"/> can run.</returns>
    bool CanSave(string photoPath);

    /// <summary>
    /// Tells whether the first original of a photo was kept.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns><see langword="true"/> when the backup exists.</returns>
    bool HasBackup(string photoPath);

    /// <summary>
    /// Writes the saved edit into the photo at full size, then sets the saved edit to the default.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns>How it ended.</returns>
    SaveOriginalOutcome Save(string photoPath);

    /// <summary>
    /// Puts the first original back into the photo, then sets the saved edit to the default.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns>How it ended; <see cref="SaveOriginalOutcome.NotAllowed"/> when there is no backup.</returns>
    SaveOriginalOutcome Restore(string photoPath);
}
