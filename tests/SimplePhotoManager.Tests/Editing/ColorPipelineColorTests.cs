using SimplePhotoManager.Modules.Editing;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

public sealed class ColorPipelineColorTests
{
    private const uint Seed = 12345;

    [Fact]
    public void test_TC_3_2_01_warm()
    {
        AssertRgb(Run(128, 128, 128, AdjustmentSettings.Default with { Warmth = 100 }), 144, 128, 108);
    }

    [Fact]
    public void test_TC_3_2_02_pink_tint()
    {
        AssertRgb(Run(128, 128, 128, AdjustmentSettings.Default with { Tint = 100 }), 128, 115, 128);
    }

    [Fact]
    public void test_TC_3_2_03_cool_lowers_red_raises_blue()
    {
        var result = Run(128, 128, 128, AdjustmentSettings.Default with { Warmth = -100 });

        Assert.True(
            result[2] < 128 && result[1] == 128 && result[0] > 128,
            $"Warmth -100 gave {Describe(result)}.");
    }

    [Fact]
    public void test_TC_3_2_04_saturation_minus_100_is_gray()
    {
        var result = Run(200, 100, 50, AdjustmentSettings.Default with { Saturation = -100 });

        AssertRgb(result, 118, 118, 118);
        Assert.True(result[2] == result[1] && result[1] == result[0], $"Channels differ: {Describe(result)}.");
    }

    [Fact]
    public void test_TC_3_2_05_fully_gray_for_any_color()
    {
        const int count = 1000;
        var pixels = new byte[count * 4];
        var random = new Random(32);
        for (var i = 0; i < count; i++)
        {
            pixels[i * 4] = (byte)random.Next(256);
            pixels[i * 4 + 1] = (byte)random.Next(256);
            pixels[i * 4 + 2] = (byte)random.Next(256);
            pixels[i * 4 + 3] = 255;
        }
        var original = (byte[])pixels.Clone();

        ColorPipeline.Apply(pixels, count, 1, AdjustmentSettings.Default with { Saturation = -100 }, Seed);

        for (var i = 0; i < count; i++)
        {
            var b = pixels[i * 4];
            var g = pixels[i * 4 + 1];
            var r = pixels[i * 4 + 2];
            Assert.True(
                r == g && g == b,
                $"Point {i} input ({original[i * 4 + 2]},{original[i * 4 + 1]},{original[i * 4]}) gave ({r},{g},{b}).");
        }
    }

    [Fact]
    public void test_TC_3_2_06_several_bars_together()
    {
        var settings = AdjustmentSettings.Default with
        {
            Exposure = 0.20,
            Contrast = 10,
            Highlights = -15,
            Shadows = 20,
            Saturation = 10,
        };

        AssertRgb(Run(150, 100, 50, settings), 166, 108, 50);
    }

    [Fact]
    public void test_TC_3_2_07_default_leaves_every_byte_unchanged()
    {
        var original = new byte[64 * 64 * 4];
        new Random(33).NextBytes(original);
        var pixels = (byte[])original.Clone();

        ColorPipeline.Apply(pixels, 64, 64, AdjustmentSettings.Default, Seed);

        Assert.Equal(original, pixels);
    }

    /// <summary>Runs the pipeline on one opaque pixel given as (R, G, B).</summary>
    private static byte[] Run(byte r, byte g, byte b, AdjustmentSettings settings)
    {
        var pixels = new byte[] { b, g, r, 255 };
        ColorPipeline.Apply(pixels, 1, 1, settings, Seed);
        return pixels;
    }

    /// <summary>Asserts the pixel equals (R, G, B) within ±1 per channel and alpha stays 255.</summary>
    private static void AssertRgb(byte[] bgra, int r, int g, int b)
    {
        Assert.True(
            Math.Abs(bgra[2] - r) <= 1 && Math.Abs(bgra[1] - g) <= 1 && Math.Abs(bgra[0] - b) <= 1,
            $"Expected ({r},{g},{b}) ±1 but got {Describe(bgra)}.");
        Assert.Equal(255, bgra[3]);
    }

    /// <summary>Formats a BGRA pixel as (R,G,B).</summary>
    private static string Describe(byte[] bgra) => $"({bgra[2]},{bgra[1]},{bgra[0]})";
}
