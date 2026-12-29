using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// The default <see cref="IPhotoRenderer"/>.
/// </summary>
internal sealed class PhotoRenderer : IPhotoRenderer
{
    /// <inheritdoc/>
    /// <remarks>
    /// Follows architecture §8.6: quarter turns clockwise, then straightening (a positive angle turns the content
    /// clockwise) with bilinear sampling, then the crop, and finally <see cref="ColorPipeline"/> on the new buffer.
    /// Without straightening, pixels are copied exactly.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="source"/> or <paramref name="edit"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the pixel buffer of <paramref name="source"/> is smaller than its width × height × 4 bytes.
    /// </exception>
    public PixelImage Render(PixelImage source, PhotoEdit edit, uint grainSeed)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(source.Bgra);
        if (source.Width < 0 || source.Height < 0 || source.Bgra.Length < (long)source.Width * source.Height * 4)
        {
            throw new ArgumentException("The pixel buffer does not match the image size.", nameof(source));
        }

        var geometry = edit.Geometry;
        var rect = GeometryMath._CropRect(new PixelSize(source.Width, source.Height), geometry);
        if (rect.Width == 0 || rect.Height == 0)
        {
            return new PixelImage(0, 0, []);
        }

        var turns = GeometryMath._NormalizeTurns(geometry.QuarterTurns);
        var output = new byte[rect.Width * rect.Height * 4];
        if (geometry.StraightenDegrees == 0)
        {
            _CopyTurned(source, turns, rect.X, rect.Y, rect.Width, rect.Height, output);
        }
        else
        {
            _SampleStraightened(source, turns, geometry.StraightenDegrees, rect, output);
        }

        ColorPipeline.Apply(output, rect.Width, rect.Height, edit.Adjustments, grainSeed);
        return new PixelImage(rect.Width, rect.Height, output);
    }

    /// <summary>
    /// Copies a rectangle of the quarter-turned image into the output without resampling.
    /// </summary>
    /// <param name="source">The source image.</param>
    /// <param name="turns">The number of clockwise quarter turns, from 0 to 3.</param>
    /// <param name="left">The left edge of the rectangle in the turned image.</param>
    /// <param name="top">The top edge of the rectangle in the turned image.</param>
    /// <param name="width">The rectangle width.</param>
    /// <param name="height">The rectangle height.</param>
    /// <param name="output">The buffer that receives <paramref name="width"/> × <paramref name="height"/> pixels.</param>
    private static void _CopyTurned(PixelImage source, int turns, int left, int top, int width, int height, byte[] output)
    {
        var src = source.Bgra;
        if (turns == 0)
        {
            // Rows are contiguous in both buffers, so copy whole rows.
            for (var y = 0; y < height; y++)
            {
                Buffer.BlockCopy(src, (((top + y) * source.Width) + left) * 4, output, y * width * 4, width * 4);
            }

            return;
        }

        var o = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var s = _TurnedOffset(source, turns, left + x, top + y);
                output[o] = src[s];
                output[o + 1] = src[s + 1];
                output[o + 2] = src[s + 2];
                output[o + 3] = src[s + 3];
                o += 4;
            }
        }
    }

    /// <summary>
    /// Fills the output with the crop rectangle of the straightened frame, sampling the turned image bilinearly.
    /// </summary>
    /// <param name="source">The source image.</param>
    /// <param name="turns">The number of clockwise quarter turns, from 0 to 3.</param>
    /// <param name="degrees">The straighten angle; positive turns the content clockwise.</param>
    /// <param name="rect">The turned size, the straightened frame and the crop rectangle inside it.</param>
    /// <param name="output">The buffer that receives the cropped pixels.</param>
    private static void _SampleStraightened(
        PixelImage source,
        int turns,
        double degrees,
        (int TurnedWidth, int TurnedHeight, int FrameWidth, int FrameHeight, int X, int Y, int Width, int Height) rect,
        byte[] output)
    {
        var src = source.Bgra;
        var radians = degrees * Math.PI / 180.0;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var maxX = rect.TurnedWidth - 1;
        var maxY = rect.TurnedHeight - 1;

        // The straightened frame shares its centre with the turned image; pixel centres sit at half-pixel offsets.
        var frameCentreX = rect.FrameWidth / 2.0;
        var frameCentreY = rect.FrameHeight / 2.0;
        var turnedCentreX = (rect.TurnedWidth / 2.0) - 0.5;
        var turnedCentreY = (rect.TurnedHeight / 2.0) - 0.5;

        var o = 0;
        for (var y = 0; y < rect.Height; y++)
        {
            var py = rect.Y + y + 0.5 - frameCentreY;
            for (var x = 0; x < rect.Width; x++)
            {
                var px = rect.X + x + 0.5 - frameCentreX;

                // Inverse of a clockwise rotation in y-down coordinates.
                var tx = (px * cos) + (py * sin) + turnedCentreX;
                var ty = (-px * sin) + (py * cos) + turnedCentreY;

                var x0 = (int)Math.Floor(tx);
                var y0 = (int)Math.Floor(ty);
                var fx = tx - x0;
                var fy = ty - y0;
                var xa = Math.Clamp(x0, 0, maxX);
                var xb = Math.Clamp(x0 + 1, 0, maxX);
                var ya = Math.Clamp(y0, 0, maxY);
                var yb = Math.Clamp(y0 + 1, 0, maxY);

                var s00 = _TurnedOffset(source, turns, xa, ya);
                var s10 = _TurnedOffset(source, turns, xb, ya);
                var s01 = _TurnedOffset(source, turns, xa, yb);
                var s11 = _TurnedOffset(source, turns, xb, yb);
                var w00 = (1 - fx) * (1 - fy);
                var w10 = fx * (1 - fy);
                var w01 = (1 - fx) * fy;
                var w11 = fx * fy;
                for (var c = 0; c < 4; c++)
                {
                    var v = (src[s00 + c] * w00) + (src[s10 + c] * w10) + (src[s01 + c] * w01) + (src[s11 + c] * w11);
                    output[o + c] = (byte)Math.Clamp(Math.Floor(v + 0.5), 0, 255);
                }

                o += 4;
            }
        }
    }

    /// <summary>
    /// Gets the byte offset in the source buffer of a pixel addressed in the quarter-turned image.
    /// </summary>
    /// <param name="source">The source image.</param>
    /// <param name="turns">The number of clockwise quarter turns, from 0 to 3.</param>
    /// <param name="x">The column in the turned image.</param>
    /// <param name="y">The row in the turned image.</param>
    /// <returns>The offset of the pixel's first byte in <see cref="PixelImage.Bgra"/>.</returns>
    private static int _TurnedOffset(PixelImage source, int turns, int x, int y)
    {
        var (sx, sy) = turns switch
        {
            1 => (y, source.Height - 1 - x),
            2 => (source.Width - 1 - x, source.Height - 1 - y),
            3 => (source.Width - 1 - y, x),
            _ => (x, y),
        };
        return ((sy * source.Width) + sx) * 4;
    }
}
