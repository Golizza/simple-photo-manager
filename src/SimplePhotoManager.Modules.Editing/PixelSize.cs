namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// A size in whole pixels.
/// </summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
public readonly record struct PixelSize(int Width, int Height);
