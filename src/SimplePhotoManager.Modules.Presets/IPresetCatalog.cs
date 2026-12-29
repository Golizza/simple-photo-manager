using SimplePhotoManager.Modules.Editing;

namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// The list of built-in and user-made presets.
/// </summary>
public interface IPresetCatalog
{
    /// <summary>
    /// Gets all presets, built-in ones first.
    /// </summary>
    IReadOnlyList<Preset> All { get; }

    /// <summary>
    /// Creates a preset.
    /// </summary>
    /// <param name="name">The name, trimmed, from 1 to 40 characters.</param>
    /// <param name="settings">The adjustments to store.</param>
    /// <returns>The result of the operation.</returns>
    /// <exception cref="IOException">The preset file cannot be written.</exception>
    PresetError Create(string name, AdjustmentSettings settings);

    /// <summary>
    /// Renames a user-made preset.
    /// </summary>
    /// <param name="id">The identifier of the preset.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The result of the operation.</returns>
    /// <exception cref="IOException">The preset file cannot be written.</exception>
    PresetError Rename(Guid id, string name);

    /// <summary>
    /// Replaces the adjustments of a user-made preset.
    /// </summary>
    /// <param name="id">The identifier of the preset.</param>
    /// <param name="settings">The new adjustments.</param>
    /// <returns>The result of the operation.</returns>
    /// <exception cref="IOException">The preset file cannot be written.</exception>
    PresetError Update(Guid id, AdjustmentSettings settings);

    /// <summary>
    /// Deletes a user-made preset.
    /// </summary>
    /// <param name="id">The identifier of the preset.</param>
    /// <returns>The result of the operation.</returns>
    /// <exception cref="IOException">The preset file cannot be written.</exception>
    PresetError Delete(Guid id);

    /// <summary>
    /// Writes the chosen presets as JSON in the preset file format.
    /// </summary>
    /// <param name="ids">The identifiers of the presets to export.</param>
    /// <returns>The JSON text.</returns>
    string ExportJson(IReadOnlyList<Guid> ids);

    /// <summary>
    /// Adds the presets of a JSON text. A name that already exists gets " (2)", " (3)" and so on; every preset gets a new identifier.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns><see cref="PresetError.InvalidFile"/> when the text is not valid; otherwise <see cref="PresetError.None"/>.</returns>
    /// <exception cref="IOException">The preset file cannot be written.</exception>
    PresetError ImportJson(string json);
}
