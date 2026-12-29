namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// A rectangle whose values are fractions from 0 to 1 of a frame.
/// </summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct NormalizedRect(double X, double Y, double Width, double Height);
