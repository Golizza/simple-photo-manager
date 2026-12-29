using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <inheritdoc cref="IAppPaths"/>
internal sealed class AppPaths : IAppPaths
{
    private const string _VariableName = "SPM_DATA_DIR";
    private const string _InstalledMarker = "installed.txt";
    private const string _InstalledFolder = "SimplePhotoManager";
    private const string _DevFolder = "SimplePhotoManager-Dev";

    /// <summary>
    /// Creates the paths and picks the data directory once, from the environment variable or the install marker.
    /// </summary>
    public AppPaths()
    {
        DataDirectory = _ChooseDataDirectory();
        PicturesDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    }

    /// <inheritdoc/>
    /// <remarks>Picked once when the object is created; no folder is created.</remarks>
    public string DataDirectory { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// Asked of the system once when the object is created, so a Pictures folder moved to OneDrive is followed;
    /// empty when the system has none. Whether the folder exists is not checked.
    /// </remarks>
    public string PicturesDirectory { get; }

    /// <summary>
    /// Picks the data directory: the <c>SPM_DATA_DIR</c> variable when set, otherwise a folder under the roaming
    /// application data that depends on whether the app is installed.
    /// </summary>
    /// <returns>The path of the data directory.</returns>
    private static string _ChooseDataDirectory()
    {
        var fromVariable = Environment.GetEnvironmentVariable(_VariableName);
        if (!string.IsNullOrEmpty(fromVariable))
        {
            return fromVariable;
        }

        var applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        // The installer drops a marker next to the executable, so a build run from the source tree keeps its data apart.
        var installed = File.Exists(Path.Combine(AppContext.BaseDirectory, _InstalledMarker));
        return Path.Combine(applicationData, installed ? _InstalledFolder : _DevFolder);
    }
}
