namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// The geometry edits applied to a photo: quarter turns, straightening and crop.
/// </summary>
public sealed record GeometrySettings
{
    /// <summary>
    /// Gets the settings that leave the photo unchanged.
    /// </summary>
    public static GeometrySettings Default { get; } = new();

    /// <summary>
    /// Gets the number of clockwise quarter turns, from 0 to 3.
    /// </summary>
    public int QuarterTurns { get; init; }

    /// <summary>
    /// Gets the straighten angle in degrees, from -15.0 to 15.0 in steps of 0.1.
    /// </summary>
    public double StraightenDegrees { get; init; }

    /// <summary>
    /// Gets the aspect ratio the crop is locked to.
    /// </summary>
    public CropAspect Aspect { get; init; }

    /// <summary>
    /// Gets a value indicating whether the width and height of the aspect ratio are swapped.
    /// </summary>
    public bool AspectFlipped { get; init; }

    /// <summary>
    /// Gets the crop rectangle as fractions of the straightened frame.
    /// </summary>
    public NormalizedRect Crop { get; init; } = new(0, 0, 1, 1);
}
