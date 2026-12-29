using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SimplePhotoManager.App.Themes;

/// <summary>
/// The Windows 11 color set (Themes/Windows11Colors.axaml).
/// </summary>
/// <remarks>
/// Created with <c>new</c>, not loaded by address, so trimming keeps its compiled markup (PHOTO-6.1).
/// </remarks>
internal sealed partial class Windows11Colors : ResourceDictionary
{
    /// <summary>
    /// Creates the color set from its markup.
    /// </summary>
    public Windows11Colors() => AvaloniaXamlLoader.Load(this);
}
