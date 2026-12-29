using SimplePhotoManager.Modules.Presets;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One preset offered in the box that applies a preset to the photos chosen in the grid.
/// </summary>
public sealed class ViewingBatchPreset
{
    /// <summary>
    /// Creates the item of one preset of the catalog.
    /// </summary>
    /// <param name="preset">The preset.</param>
    internal ViewingBatchPreset(Preset preset)
    {
        Preset = preset;
    }

    /// <summary>
    /// Gets the name of the preset as shown in the list.
    /// </summary>
    public string Name => PresetNames.Display(Preset);

    /// <summary>
    /// Gets the preset applied when this item is chosen.
    /// </summary>
    internal Preset Preset { get; }
}
