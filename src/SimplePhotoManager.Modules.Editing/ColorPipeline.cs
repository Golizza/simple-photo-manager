namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// Applies <see cref="AdjustmentSettings"/> to pixel buffers.
/// </summary>
public static class ColorPipeline
{
    /// <summary>
    /// Linear-light value of every 8-bit sRGB code, so step 1 needs no power function on the input side.
    /// </summary>
    private static readonly double[] _linearOfByte = _BuildLinearTable();

    /// <summary>
    /// Applies the adjustments in place to a BGRA pixel buffer.
    /// </summary>
    /// <remarks>
    /// Implements steps 1–4 of architecture §8.5: exposure, warmth and tint in one linear-light pass (step 1),
    /// highlights and shadows (step 2), contrast (step 3), saturation (step 4), fade (step 5), vignette (step 6)
    /// and grain (step 7). Grain depends only on <paramref name="grainSeed"/> and the grain cell, so the same
    /// photo always gets the same pattern. Steps whose sliders are all
    /// zero are skipped, so <see cref="AdjustmentSettings.Default"/>
    /// leaves every byte unchanged. Alpha is never modified.
    /// </remarks>
    /// <param name="bgra">The pixels in B, G, R, A byte order.</param>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="settings">The adjustments to apply.</param>
    /// <param name="grainSeed">The seed for the grain pattern.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="width"/> or <paramref name="height"/> is negative.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="bgra"/> holds fewer than <paramref name="width"/> × <paramref name="height"/> pixels.
    /// </exception>
    public static void Apply(Span<byte> bgra, int width, int height, AdjustmentSettings settings, uint grainSeed)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        var byteCount = (long)width * height * 4;
        if (bgra.Length < byteCount)
        {
            throw new ArgumentException("The buffer is smaller than width × height × 4 bytes.", nameof(bgra));
        }

        var exposureGain = settings.Exposure == 0 ? 1 : Math.Pow(2, settings.Exposure);
        var warmth = settings.Warmth / 100.0;
        var tint = settings.Tint / 100.0;
        var redGain = exposureGain * (1 + (0.30 * warmth));
        var greenGain = exposureGain * (1 - (0.20 * tint));
        var blueGain = exposureGain * (1 - (0.30 * warmth));
        var highlights = settings.Highlights / 100.0;
        var shadows = settings.Shadows / 100.0;
        var contrast = settings.Contrast / 100.0;
        var saturationFactor = 1 + (settings.Saturation / 100.0);
        var doLinear = settings.Exposure != 0 || warmth != 0 || tint != 0;
        var doHighlightsShadows = highlights != 0 || shadows != 0;
        var doContrast = contrast != 0;
        var doSaturation = settings.Saturation != 0;
        var fade = settings.Fade / 100.0;
        var vignette = settings.Vignette / 100.0;
        var grain = settings.Grain / 100.0;
        var doFade = fade != 0;
        var doVignette = vignette != 0;
        var doGrain = grain != 0;
        if (!doLinear && !doHighlightsShadows && !doContrast && !doSaturation && !doFade && !doVignette && !doGrain)
        {
            return;
        }

        var fadeOffset = 0.15 * fade;
        var fadeScale = 1 - (0.20 * fade);
        var vignetteColumns = doVignette ? _BuildVignetteOffsets(width, width, height) : [];
        var vignetteRows = doVignette ? _BuildVignetteOffsets(height, width, height) : [];
        var longSide = Math.Max(width, height);
        var grainColumns = doGrain ? _BuildGrainCells(width, longSide) : [];
        var grainRows = doGrain ? _BuildGrainCells(height, longSide) : [];
        var grainAmount = 0.12 * grain;

        var pixels = bgra[..(int)byteCount];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            // The loop only runs when width > 0, because the buffer is otherwise empty.
            var pixelIndex = i / 4;
            var x = pixelIndex % width;
            var py = pixelIndex / width;
            double b;
            double g;
            double r;
            if (doLinear)
            {
                b = _Encode(_Clamp01(_linearOfByte[pixels[i]] * blueGain));
                g = _Encode(_Clamp01(_linearOfByte[pixels[i + 1]] * greenGain));
                r = _Encode(_Clamp01(_linearOfByte[pixels[i + 2]] * redGain));
            }
            else
            {
                b = pixels[i] / 255.0;
                g = pixels[i + 1] / 255.0;
                r = pixels[i + 2] / 255.0;
            }

            if (doHighlightsShadows)
            {
                var y = _Luma(r, g, b);
                var oneMinusY = 1 - y;
                var d = (0.9 * shadows * y * oneMinusY * oneMinusY) + (0.9 * highlights * y * y * oneMinusY);
                r = _Clamp01(r + d);
                g = _Clamp01(g + d);
                b = _Clamp01(b + d);
            }

            if (doContrast)
            {
                var y = _Luma(r, g, b);
                var d = 0.9 * contrast * y * (1 - y) * ((2 * y) - 1);
                r = _Clamp01(r + d);
                g = _Clamp01(g + d);
                b = _Clamp01(b + d);
            }

            if (doSaturation)
            {
                var y = _Luma(r, g, b);

                // At -100 the factor is exactly zero, so every channel becomes exactly Y and rounds identically.
                r = _Clamp01(y + ((r - y) * saturationFactor));
                g = _Clamp01(y + ((g - y) * saturationFactor));
                b = _Clamp01(y + ((b - y) * saturationFactor));
            }

            if (doFade)
            {
                r = fadeOffset + (r * fadeScale);
                g = fadeOffset + (g * fadeScale);
                b = fadeOffset + (b * fadeScale);
            }

            if (doVignette)
            {
                var factor = _VignetteFactor(vignetteColumns[x] + vignetteRows[py], vignette);
                r *= factor;
                g *= factor;
                b *= factor;
            }

            if (doGrain)
            {
                var y = _Luma(r, g, b);
                var n = _GrainNoise(grainSeed, grainColumns[x], grainRows[py]);
                var d = grainAmount * n * (0.25 + (3 * y * (1 - y)));
                r += d;
                g += d;
                b += d;
            }

            pixels[i] = _ToByte(b);
            pixels[i + 1] = _ToByte(g);
            pixels[i + 2] = _ToByte(r);
        }
    }

    /// <summary>
    /// Derives the grain seed of a photo from its file name.
    /// </summary>
    /// <param name="fileName">The file name without folder.</param>
    /// <returns>The 32-bit FNV-1a hash of the lower-cased UTF-8 file name.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fileName"/> is <see langword="null"/>.</exception>
    public static uint GrainSeed(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var hash = 2166136261u;
        foreach (var value in System.Text.Encoding.UTF8.GetBytes(fileName.ToLowerInvariant()))
        {
            hash ^= value;
            hash = unchecked(hash * 16777619u);
        }

        return hash;
    }

    /// <summary>
    /// Builds, for one axis, the squared distance of each pixel centre from the image centre along that axis,
    /// divided by the squared half diagonal.
    /// </summary>
    /// <param name="size">The number of pixels along the axis.</param>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <returns>One normalised squared offset per pixel along the axis.</returns>
    private static double[] _BuildVignetteOffsets(int size, int width, int height)
    {
        var halfDiagonalSquared = (((double)width * width) + ((double)height * height)) / 4;
        var offsets = new double[size];
        for (var i = 0; i < size; i++)
        {
            var d = i + 0.5 - (size / 2.0);
            offsets[i] = d * d / halfDiagonalSquared;
        }

        return offsets;
    }

    /// <summary>
    /// Computes the vignette multiplier of step 6 for a pixel.
    /// </summary>
    /// <param name="radiusSquared">The squared distance to the centre divided by the squared half diagonal.</param>
    /// <param name="vignette">The vignette strength, <c>Vignette / 100</c>.</param>
    /// <returns>The factor every channel is multiplied by.</returns>
    private static double _VignetteFactor(double radiusSquared, double vignette)
    {
        var u = _Clamp01((Math.Sqrt(radiusSquared) - 0.3) / 0.7);
        return 1 - (0.7 * vignette * u * u * (3 - (2 * u)));
    }

    /// <summary>
    /// Builds, for one axis, the grain cell index of each pixel so the grain size does not depend on resolution.
    /// </summary>
    /// <param name="size">The number of pixels along the axis.</param>
    /// <param name="longSide">The length of the longer image side in pixels.</param>
    /// <returns>One cell index per pixel along the axis.</returns>
    private static uint[] _BuildGrainCells(int size, int longSide)
    {
        var cells = new uint[size];
        for (var i = 0; i < size; i++)
        {
            cells[i] = (uint)Math.Floor((i + 0.5) * 3000 / longSide);
        }

        return cells;
    }

    /// <summary>
    /// Hashes a grain cell into a noise value of step 7.
    /// </summary>
    /// <param name="seed">The grain seed of the photo.</param>
    /// <param name="gx">The cell column.</param>
    /// <param name="gy">The cell row.</param>
    /// <returns>The noise value in the range −1 to 1.</returns>
    private static double _GrainNoise(uint seed, uint gx, uint gy)
    {
        unchecked
        {
            var h = seed ^ (gx * 0x9E3779B1u) ^ (gy * 0x85EBCA77u);
            h ^= h >> 16;
            h *= 0x7FEB352Du;
            h ^= h >> 15;
            h *= 0x846CA68Bu;
            h ^= h >> 16;
            return (h / 4294967295.0 * 2) - 1;
        }
    }

    /// <summary>
    /// Builds the table that maps each 8-bit sRGB code to its linear-light value.
    /// </summary>
    /// <returns>An array of 256 linear values in the range 0 to 1.</returns>
    private static double[] _BuildLinearTable()
    {
        var table = new double[256];
        for (var i = 0; i < table.Length; i++)
        {
            table[i] = _Linearize(i / 255.0);
        }

        return table;
    }

    /// <summary>
    /// Converts an encoded sRGB value to linear light using the standard sRGB transfer curve.
    /// </summary>
    /// <param name="c">The encoded value in the range 0 to 1.</param>
    /// <returns>The linear-light value.</returns>
    private static double _Linearize(double c) =>
        c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    /// <summary>
    /// Converts a linear-light value to encoded sRGB using the standard sRGB transfer curve.
    /// </summary>
    /// <param name="l">The linear value in the range 0 to 1.</param>
    /// <returns>The encoded sRGB value.</returns>
    private static double _Encode(double l) =>
        l <= 0.0031308 ? l * 12.92 : (1.055 * Math.Pow(l, 1 / 2.4)) - 0.055;

    /// <summary>
    /// Computes the Rec. 709 luma of encoded sRGB channel values.
    /// </summary>
    /// <param name="r">The red channel in the range 0 to 1.</param>
    /// <param name="g">The green channel in the range 0 to 1.</param>
    /// <param name="b">The blue channel in the range 0 to 1.</param>
    /// <returns>The luma in the range 0 to 1.</returns>
    private static double _Luma(double r, double g, double b) => (0.2126 * r) + (0.7152 * g) + (0.0722 * b);

    /// <summary>
    /// Limits a value to the range 0 to 1.
    /// </summary>
    /// <param name="c">The value to limit.</param>
    /// <returns>The value clamped to the range 0 to 1.</returns>
    private static double _Clamp01(double c) => c < 0 ? 0 : c > 1 ? 1 : c;

    /// <summary>
    /// Rounds a channel value to an 8-bit code; this is the only rounding in the pipeline.
    /// </summary>
    /// <param name="c">The channel value.</param>
    /// <returns>The byte <c>floor(clamp01(c) × 255 + 0.5)</c>.</returns>
    private static byte _ToByte(double c) => (byte)Math.Floor((_Clamp01(c) * 255) + 0.5);
}
