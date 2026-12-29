using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Stand-in for operating systems where the app cannot open the default apps page yet.
/// </summary>
internal sealed class EmptyDefaultAppSettings : IDefaultAppSettings
{
    /// <inheritdoc/>
    /// <remarks>Does nothing.</remarks>
    public void OpenSettingsPage()
    {
    }
}
