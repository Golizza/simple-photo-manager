using SimplePhotoManager.Modules.Editing;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

public sealed class ColorPipelineEffectTests
{
    private const uint Seed = 12345;

    [Fact]
    public void test_TC_3_3_01_fade_black()
    {
        AssertPixel(1, 0, 0, Apply(1, 1, 0, Default with { Fade = 100 }), 38, 38, 38);
    }

    [Fact]
    public void test_TC_3_3_02_fade_white()
    {
        AssertPixel(1, 0, 0, Apply(1, 1, 255, Default with { Fade = 100 }), 242, 242, 242);
    }

    [Fact]
    public void test_TC_3_3_03_vignette_keeps_center()
    {
        var pixels = Apply(101, 101, 200, Default with { Vignette = 100 });
        AssertPixel(101, 50, 50, pixels, 200, 200, 200);
    }

    [Fact]
    public void test_TC_3_3_04_vignette_at_corner()
    {
        var pixels = Apply(101, 101, 200, Default with { Vignette = 100 });
        AssertPixel(101, 0, 0, pixels, 60, 60, 60);
    }

    [Fact]
    public void test_TC_3_3_05_inside_radius_unchanged()
    {
        var pixels = Apply(101, 101, 200, Default with { Vignette = 100 });
        AssertPixel(101, 60, 50, pixels, 200, 200, 200);
    }

    [Fact]
    public void test_TC_3_3_06_seed_by_name()
    {
        Assert.Equal(3599815574u, ColorPipeline.GrainSeed("DSC01234.JPG"));
        Assert.Equal(3599815574u, ColorPipeline.GrainSeed("dsc01234.jpg"));
    }

    [Fact]
    public void test_TC_3_3_07_grain_values()
    {
        var pixels = Apply(3000, 2, 128, Default with { Grain = 100 }, 3599815574u);

        AssertPixel(3000, 0, 0, pixels, 127, 127, 127);
        AssertPixel(3000, 1, 0, pixels, 109, 109, 109);
        AssertPixel(3000, 0, 1, pixels, 133, 133, 133);
    }

    [Fact]
    public void test_TC_3_3_08_grain_is_repeatable()
    {
        var settings = Default with { Grain = 50 };
        var first = Apply(300, 200, 128, settings, 777);
        var second = Apply(300, 200, 128, settings, 777);

        Assert.Equal(first, second);
    }

    [Fact]
    public void test_TC_3_3_09_different_names_different_grain()
    {
        var settings = Default with { Grain = 50 };
        var a = Apply(300, 200, 128, settings, ColorPipeline.GrainSeed("a.jpg"));
        var b = Apply(300, 200, 128, settings, ColorPipeline.GrainSeed("b.jpg"));

        Assert.NotEqual(a, b);
    }

    /// <summary>
    /// Gets the neutral settings used as the base of every test.
    /// </summary>
    private static AdjustmentSettings Default => AdjustmentSettings.Default;

    /// <summary>
    /// Creates an opaque gray BGRA image.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="value">The value of the R, G and B channels.</param>
    /// <returns>The pixel buffer.</returns>
    private static byte[] Gray(int width, int height, byte value)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = value;
            pixels[i + 1] = value;
            pixels[i + 2] = value;
            pixels[i + 3] = 255;
        }

        return pixels;
    }

    /// <summary>
    /// Creates a gray image and runs the pipeline over it.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="gray">The value of the R, G and B channels.</param>
    /// <param name="settings">The adjustments to apply.</param>
    /// <param name="seed">The grain seed.</param>
    /// <returns>The processed pixel buffer.</returns>
    private static byte[] Apply(int width, int height, byte gray, AdjustmentSettings settings, uint seed = Seed)
    {
        var pixels = Gray(width, height, gray);
        ColorPipeline.Apply(pixels, width, height, settings, seed);
        return pixels;
    }

    /// <summary>
    /// Asserts that a pixel equals the expected color within ±1 per channel.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <param name="pixels">The BGRA pixel buffer.</param>
    /// <param name="r">The expected red value.</param>
    /// <param name="g">The expected green value.</param>
    /// <param name="b">The expected blue value.</param>
    private static void AssertPixel(int width, int x, int y, byte[] pixels, int r, int g, int b)
    {
        var i = ((y * width) + x) * 4;
        Assert.True(
            Math.Abs(pixels[i + 2] - r) <= 1 && Math.Abs(pixels[i + 1] - g) <= 1 && Math.Abs(pixels[i] - b) <= 1,
            $"Pixel ({x},{y}): expected ({r},{g},{b}) ±1 but got ({pixels[i + 2]},{pixels[i + 1]},{pixels[i]}).");
    }
}
