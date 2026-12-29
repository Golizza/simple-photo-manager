using SimplePhotoManager.SharedKernel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Opens the "Default apps" page of the Windows settings, on the page of this app when Windows supports it.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsDefaultAppSettings : IDefaultAppSettings
{
    private const string _SettingsUri = "ms-settings:defaultapps?registeredAppUser=";

    /// <inheritdoc/>
    /// <remarks>
    /// Windows 11 opens the page of the app registered by <see cref="WindowsFileAssociations"/>; older versions
    /// ignore the parameter and open the general page. Failing to open the page is ignored.
    /// </remarks>
    public void OpenSettingsPage()
    {
        var uri = _SettingsUri + Uri.EscapeDataString(WindowsFileAssociations.AppName);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // Settings missing or blocked by policy: nothing useful to do, and the button must not crash the app.
        }
    }
}
