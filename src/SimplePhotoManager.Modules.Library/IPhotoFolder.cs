namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Lists the photos and sub-folders of a folder.
/// </summary>
public interface IPhotoFolder
{
    /// <summary>
    /// Lists the viewable photos directly inside a folder, merging RAW and JPEG pairs.
    /// </summary>
    /// <param name="directory">The folder to list.</param>
    /// <param name="sort">The order of the result.</param>
    /// <param name="ct">A token to cancel the listing.</param>
    /// <returns>The photo items in the requested order.</returns>
    Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct);

    /// <summary>
    /// Lists the roots of the folder tree, which are the drives that are present.
    /// </summary>
    /// <returns>The root paths.</returns>
    IReadOnlyList<string> ListRoots();

    /// <summary>
    /// Lists the direct sub-folders of a folder.
    /// </summary>
    /// <param name="directory">The folder to look in.</param>
    /// <returns>Full paths in natural name order, or an empty list when the folder cannot be read.</returns>
    IReadOnlyList<string> ListSubfolders(string directory);
}
