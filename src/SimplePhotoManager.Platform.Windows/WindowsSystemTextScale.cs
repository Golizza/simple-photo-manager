using Microsoft.Win32;
using SimplePhotoManager.SharedKernel;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Reads the Text size setting of Windows (Settings, Accessibility).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsSystemTextScale : ISystemTextScale
{
    private const string _AccessibilityKey = @"Software\Microsoft\Accessibility";
    private const string _ValueName = "TextScaleFactor";
    private const int _MinPercent = 100;
    private const int _MaxPercent = 225;

    private readonly Lazy<double> _factor = new(_Read);

    /// <inheritdoc/>
    /// <remarks>
    /// Read from the registry the first time it is asked and kept, so a later change of Text size applies on the
    /// next start of the app.
    /// </remarks>
    public double Factor => _factor.Value;

    /// <summary>
    /// Reads the <c>TextScaleFactor</c> value of the current user.
    /// </summary>
    /// <returns>The percent divided by 100, or 1.0 when the value is missing, not a DWORD or outside 100–225.</returns>
    private static double _Read()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_AccessibilityKey);

            // Only a DWORD comes back as int; a missing value, a string or a QWORD keeps the normal size.
            return key?.GetValue(_ValueName) is int percent && percent >= _MinPercent && percent <= _MaxPercent
                ? percent / 100.0
                : 1.0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // A key that cannot be read keeps the normal size rather than stopping the start of the app.
            return 1.0;
        }
    }
}
