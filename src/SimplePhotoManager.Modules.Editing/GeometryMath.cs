namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// Calculates frame sizes for rotation, straightening and cropping.
/// </summary>
public static class GeometryMath
{
    /// <summary>
    /// Gets the factor by which the frame shrinks so a straightened photo has no empty corners.
    /// </summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <param name="degrees">The straighten angle in degrees.</param>
    /// <returns>The scale from 0 to 1.</returns>
    public static double StraightenScale(double width, double height, double degrees)
    {
        // An angle of zero must keep the frame exactly, and a degenerate frame has nothing to shrink.
        if (degrees == 0 || width <= 0 || height <= 0)
        {
            return 1.0;
        }

        var radians = Math.Abs(degrees) * Math.PI / 180.0;
        var longOverShort = Math.Max(width / height, height / width);
        return 1.0 / (Math.Cos(radians) + (longOverShort * Math.Sin(radians)));
    }

    /// <summary>
    /// Gets the size of the photo after the geometry edits.
    /// </summary>
    /// <param name="source">The size of the source photo.</param>
    /// <param name="geometry">The geometry edits.</param>
    /// <returns>The output size in pixels.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="geometry"/> is <see langword="null"/>.</exception>
    public static PixelSize OutputSize(PixelSize source, GeometrySettings geometry)
    {
        var rect = _CropRect(source, geometry);
        return new PixelSize(rect.Width, rect.Height);
    }

    /// <summary>
    /// Normalizes a number of quarter turns to the range 0 to 3.
    /// </summary>
    /// <param name="quarterTurns">The number of clockwise quarter turns, possibly negative or above 3.</param>
    /// <returns>The equivalent number of clockwise quarter turns from 0 to 3.</returns>
    internal static int _NormalizeTurns(int quarterTurns) => ((quarterTurns % 4) + 4) % 4;

    /// <summary>
    /// Computes the straightened frame and the crop rectangle inside it, in pixels.
    /// </summary>
    /// <param name="source">The size of the source photo, already turned upright.</param>
    /// <param name="geometry">The geometry edits.</param>
    /// <returns>
    /// The size of the frame after quarter turns, the size of the frame after straightening, and the crop rectangle
    /// inside the straightened frame.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="geometry"/> is <see langword="null"/>.</exception>
    internal static (int TurnedWidth, int TurnedHeight, int FrameWidth, int FrameHeight, int X, int Y, int Width, int Height)
        _CropRect(PixelSize source, GeometrySettings geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        var turns = _NormalizeTurns(geometry.QuarterTurns);
        var turnedWidth = Math.Max(0, turns % 2 == 0 ? source.Width : source.Height);
        var turnedHeight = Math.Max(0, turns % 2 == 0 ? source.Height : source.Width);

        var frameWidth = turnedWidth;
        var frameHeight = turnedHeight;
        if (geometry.StraightenDegrees != 0 && turnedWidth > 0 && turnedHeight > 0)
        {
            var k = StraightenScale(turnedWidth, turnedHeight, geometry.StraightenDegrees);
            frameWidth = Math.Max(1, (int)Math.Floor(k * turnedWidth));
            frameHeight = Math.Max(1, (int)Math.Floor(k * turnedHeight));
        }

        if (frameWidth == 0 || frameHeight == 0)
        {
            return (turnedWidth, turnedHeight, frameWidth, frameHeight, 0, 0, 0, 0);
        }

        var crop = geometry.Crop;
        var width = _Clamp(_Round(crop.Width * frameWidth), 1, frameWidth);
        int height;
        var ratio = _Ratio(geometry, turnedWidth, turnedHeight);
        if (ratio is double r)
        {
            height = Math.Max(1, _Round(width / r));
            if (height > frameHeight)
            {
                height = frameHeight;
                width = _Clamp(_Round(height * r), 1, frameWidth);
            }
        }
        else
        {
            height = _Clamp(_Round(crop.Height * frameHeight), 1, frameHeight);
        }

        var x = _Clamp(_Round(crop.X * frameWidth), 0, frameWidth - width);
        var y = _Clamp(_Round(crop.Y * frameHeight), 0, frameHeight - height);
        return (turnedWidth, turnedHeight, frameWidth, frameHeight, x, y, width, height);
    }

    /// <summary>
    /// Gets the locked width-to-height ratio of the crop.
    /// </summary>
    /// <param name="geometry">The geometry edits.</param>
    /// <param name="turnedWidth">The frame width after quarter turns.</param>
    /// <param name="turnedHeight">The frame height after quarter turns.</param>
    /// <returns>The ratio of width to height, or <see langword="null"/> when the crop is free.</returns>
    private static double? _Ratio(GeometrySettings geometry, int turnedWidth, int turnedHeight)
    {
        double? ratio = geometry.Aspect switch
        {
            CropAspect.Original => (double)turnedWidth / turnedHeight,
            CropAspect.Square => 1.0,
            CropAspect.Ratio4x5 => 4.0 / 5.0,
            CropAspect.Ratio3x2 => 3.0 / 2.0,
            CropAspect.Ratio16x9 => 16.0 / 9.0,
            CropAspect.Ratio9x16 => 9.0 / 16.0,
            _ => null,
        };
        return ratio is double r && geometry.AspectFlipped ? 1.0 / r : ratio;
    }

    /// <summary>
    /// Rounds a pixel count to the nearest integer, halves away from zero.
    /// </summary>
    /// <param name="value">The value to round.</param>
    /// <returns>The rounded value.</returns>
    private static int _Round(double value) =>
        double.IsFinite(value) ? (int)Math.Round(Math.Clamp(value, int.MinValue, int.MaxValue), MidpointRounding.AwayFromZero) : 0;

    /// <summary>
    /// Limits an integer to a range.
    /// </summary>
    /// <param name="value">The value to limit.</param>
    /// <param name="min">The lowest allowed value.</param>
    /// <param name="max">The highest allowed value; when below <paramref name="min"/>, <paramref name="min"/> wins.</param>
    /// <returns>The value limited to the range.</returns>
    private static int _Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));
}
