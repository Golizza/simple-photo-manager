using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SimplePhotoManager.App.Themes;

/// <summary>
/// The Stitch color set (Themes/StitchColors.axaml).
/// </summary>
/// <remarks>
/// Created with <c>new</c>, not loaded by address, so trimming keeps its compiled markup (PHOTO-6.1).
/// </remarks>
internal sealed partial class StitchColors : ResourceDictionary
{
    /// <summary>
    /// Creates the color set from its markup.
    /// </summary>
    public StitchColors() => AvaloniaXamlLoader.Load(this);
}
