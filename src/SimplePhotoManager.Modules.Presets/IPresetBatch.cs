namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// Applies a preset to many photos at once and undoes the last batch.
/// </summary>
public interface IPresetBatch
{
    /// <summary>
    /// Gets a value that tells whether a batch can be undone.
    /// </summary>
    bool CanUndo { get; }

    /// <summary>
    /// Applies a preset to photos, keeping their crop and rotation. The new batch replaces the one that can be undone.
    /// </summary>
    /// <param name="photoPaths">The paths of the photos.</param>
    /// <param name="preset">The preset to apply.</param>
    /// <param name="percent">The strength of the preset, in percent.</param>
    /// <returns>The number of photos applied, skipped and failed.</returns>
    BatchResult Apply(IReadOnlyList<string> photoPaths, Preset preset, int percent);

    /// <summary>
    /// Restores the edits that the last batch replaced. Does nothing when there is no batch to undo.
    /// </summary>
    void UndoLast();
}
