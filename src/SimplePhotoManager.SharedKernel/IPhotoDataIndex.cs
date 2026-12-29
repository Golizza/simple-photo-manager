namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Remembers the photo folders that have a <c>.photo</c> folder written or seen by the app.
/// </summary>
public interface IPhotoDataIndex
{
    /// <summary>
    /// Adds a photo folder to the list; a folder that is already there is not added again.
    /// </summary>
    /// <param name="photoFolder">The full path of the folder that holds the photos and the <c>.photo</c> folder.</param>
    void Remember(string photoFolder);

    /// <summary>
    /// Lists the folders remembered so far.
    /// </summary>
    /// <returns>The full paths of the folders, each once.</returns>
    IReadOnlyList<string> Folders();

    /// <summary>
    /// Removes a photo folder from the list.
    /// </summary>
    /// <param name="photoFolder">The full path of the folder to remove.</param>
    void Forget(string photoFolder);
}
