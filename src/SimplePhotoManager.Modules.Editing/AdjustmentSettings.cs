namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// The ten colour adjustment sliders applied to a photo.
/// </summary>
public sealed record AdjustmentSettings
{
    /// <summary>
    /// Gets the settings in which every slider is zero.
    /// </summary>
    public static AdjustmentSettings Default { get; } = new();

    /// <summary>
    /// Gets the exposure in stops, from -2.00 to 2.00 in steps of 0.05.
    /// </summary>
    public double Exposure { get; init; }

    /// <summary>
    /// Gets the contrast, from -100 to 100.
    /// </summary>
    public int Contrast { get; init; }

    /// <summary>
    /// Gets the highlights adjustment, from -100 to 100.
    /// </summary>
    public int Highlights { get; init; }

    /// <summary>
    /// Gets the shadows adjustment, from -100 to 100.
    /// </summary>
    public int Shadows { get; init; }

    /// <summary>
    /// Gets the colour temperature, from -100 (cool) to 100 (warm).
    /// </summary>
    public int Warmth { get; init; }

    /// <summary>
    /// Gets the tint, from -100 (green) to 100 (pink).
    /// </summary>
    public int Tint { get; init; }

    /// <summary>
    /// Gets the saturation, from -100 to 100.
    /// </summary>
    public int Saturation { get; init; }

    /// <summary>
    /// Gets the fade amount, from 0 to 100.
    /// </summary>
    public int Fade { get; init; }

    /// <summary>
    /// Gets the vignette amount, from 0 to 100.
    /// </summary>
    public int Vignette { get; init; }

    /// <summary>
    /// Gets the grain amount, from 0 to 100.
    /// </summary>
    public int Grain { get; init; }

    /// <summary>
    /// Clamps every slider to its range and rounds it to its step.
    /// </summary>
    /// <returns>The normalized copy of these settings.</returns>
    public AdjustmentSettings Normalize() => new()
    {
        Exposure = (double)_RoundToStep((decimal)Math.Clamp(Exposure, -2.0, 2.0), 0.05m),
        Contrast = Math.Clamp(Contrast, -100, 100),
        Highlights = Math.Clamp(Highlights, -100, 100),
        Shadows = Math.Clamp(Shadows, -100, 100),
        Warmth = Math.Clamp(Warmth, -100, 100),
        Tint = Math.Clamp(Tint, -100, 100),
        Saturation = Math.Clamp(Saturation, -100, 100),
        Fade = Math.Clamp(Fade, 0, 100),
        Vignette = Math.Clamp(Vignette, 0, 100),
        Grain = Math.Clamp(Grain, 0, 100),
    };

    /// <summary>
    /// Rounds a value to the nearest multiple of a step, with midpoints rounded away from zero.
    /// </summary>
    /// <param name="value">The value to round.</param>
    /// <param name="step">The positive step size.</param>
    /// <returns>The multiple of <paramref name="step"/> closest to <paramref name="value"/>.</returns>
    private static decimal _RoundToStep(decimal value, decimal step) =>
        Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
}
