namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Opens the page of the operating system where the user picks the default apps.
/// </summary>
public interface IDefaultAppSettings
{
    /// <summary>
    /// Opens the default apps page of the operating system settings.
    /// </summary>
    void OpenSettingsPage();
}
