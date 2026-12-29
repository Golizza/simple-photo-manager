using SimplePhotoManager.Modules.Presets;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// Gives the name of a preset as shown to the user.
/// </summary>
/// <remarks>
/// The catalog keeps one fixed name for each preset that comes with the app; the screens show it in the language of
/// the app. Presets are recognised by their fixed identifiers, so the catalog stays free of texts for the user.
/// </remarks>
internal static class PresetNames
{
    private static readonly Dictionary<Guid, Func<string>> _BuiltIns = new()
    {
        [new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000001")] = () => Strings.Preset_Clear,
        [new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000002")] = () => Strings.Preset_WarmAfternoon,
        [new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000003")] = () => Strings.Preset_Faded,
        [new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000004")] = () => Strings.Preset_BlackAndWhite,
    };

    /// <summary>
    /// Gets the name to show for a preset.
    /// </summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The translated name of a preset that comes with the app, or the name the user gave.</returns>
    public static string Display(Preset preset) =>
        preset.BuiltIn && _BuiltIns.TryGetValue(preset.Id, out var name) ? name() : preset.Name;
}
