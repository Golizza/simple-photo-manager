namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// The outcome of applying a preset to a batch of photos.
/// </summary>
/// <param name="Applied">The number of photos that received the preset.</param>
/// <param name="Skipped">The number of photos left alone because they are not JPEG files.</param>
/// <param name="Failed">The number of photos whose edit could not be saved.</param>
public sealed record BatchResult(int Applied, int Skipped, int Failed);
