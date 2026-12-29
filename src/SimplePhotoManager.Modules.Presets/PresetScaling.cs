using SimplePhotoManager.Modules.Editing;

namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// Scales preset values by an intensity percentage.
/// </summary>
public static class PresetScaling
{
    private const double _ExposureStep = 0.05;
    private const double _SliderStep = 1;

    /// <summary>
    /// Scales one value by a percentage and rounds it to the nearest step, with midpoints away from zero.
    /// </summary>
    /// <param name="value">The value to scale.</param>
    /// <param name="percent">The intensity, from 0 to 100.</param>
    /// <param name="step">The step of the slider the value belongs to.</param>
    /// <returns>The scaled value.</returns>
    public static double Scale(double value, int percent, double step)
    {
        // Decimal arithmetic keeps values such as 0.05 exact, so a midpoint is really detected as a midpoint.
        var decimalStep = (decimal)step;
        var scaled = (decimal)value * percent / 100m;
        return (double)(Math.Round(scaled / decimalStep, MidpointRounding.AwayFromZero) * decimalStep);
    }

    /// <summary>
    /// Scales every slider of a set of adjustments by a percentage.
    /// </summary>
    /// <param name="settings">The adjustments to scale.</param>
    /// <param name="percent">The intensity, from 0 to 100.</param>
    /// <returns>The scaled adjustments.</returns>
    public static AdjustmentSettings Scale(AdjustmentSettings settings, int percent)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new AdjustmentSettings
        {
            Exposure = Scale(settings.Exposure, percent, _ExposureStep),
            Contrast = _ScaleInt(settings.Contrast, percent),
            Highlights = _ScaleInt(settings.Highlights, percent),
            Shadows = _ScaleInt(settings.Shadows, percent),
            Warmth = _ScaleInt(settings.Warmth, percent),
            Tint = _ScaleInt(settings.Tint, percent),
            Saturation = _ScaleInt(settings.Saturation, percent),
            Fade = _ScaleInt(settings.Fade, percent),
            Vignette = _ScaleInt(settings.Vignette, percent),
            Grain = _ScaleInt(settings.Grain, percent),
        };
    }

    /// <summary>
    /// Scales a whole-number slider value with a step of 1.
    /// </summary>
    /// <param name="value">The value to scale.</param>
    /// <param name="percent">The intensity, from 0 to 100.</param>
    /// <returns>The scaled value.</returns>
    private static int _ScaleInt(int value, int percent) => (int)Scale(value, percent, _SliderStep);
}
