namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// The order in which photos of a folder are listed.
/// </summary>
public enum PhotoSort
{
    /// <summary>
    /// Oldest capture time first.
    /// </summary>
    TakenAt,

    /// <summary>
    /// Natural order of the file name.
    /// </summary>
    Name,
}
