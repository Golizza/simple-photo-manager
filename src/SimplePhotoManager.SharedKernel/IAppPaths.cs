namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Tells where the app keeps its own data, and where the photos of the user usually are.
/// </summary>
public interface IAppPaths
{
    /// <summary>
    /// Gets the folder that holds the data files of the app.
    /// </summary>
    string DataDirectory { get; }

    /// <summary>
    /// Gets the Pictures folder of the user, opened by the viewing screen the first time; empty when the system has
    /// none.
    /// </summary>
    string PicturesDirectory { get; }
}
