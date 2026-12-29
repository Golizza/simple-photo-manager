using SimplePhotoManager.Modules.Editing;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

public sealed class ColorPipelineToneTests
{
    private const uint Seed = 12345;

    [Fact]
    public void test_TC_3_1_01_default_leaves_every_byte_unchanged()
    {
        var original = new byte[64 * 64 * 4];
        new Random(31).NextBytes(original);
        var pixels = (byte[])original.Clone();

        ColorPipeline.Apply(pixels, 64, 64, AdjustmentSettings.Default, Seed);

        Assert.Equal(original, pixels);
    }

    [Fact]
    public void test_TC_3_1_02_exposure_plus_one()
    {
        AssertGray(100, AdjustmentSettings.Default with { Exposure = 1.00 }, 138);
    }

    [Fact]
    public void test_TC_3_1_03_exposure_minus_one()
    {
        AssertGray(200, AdjustmentSettings.Default with { Exposure = -1.00 }, 146);
    }

    [Fact]
    public void test_TC_3_1_04_contrast_in_shadows()
    {
        AssertGray(64, AdjustmentSettings.Default with { Contrast = 50 }, 53);
    }

    [Fact]
    public void test_TC_3_1_05_contrast_in_highlights()
    {
        AssertGray(192, AdjustmentSettings.Default with { Contrast = 50 }, 203);
    }

    [Fact]
    public void test_TC_3_1_06_highlights_reduced()
    {
        AssertGray(200, AdjustmentSettings.Default with { Highlights = -100 }, 170);
    }

    [Fact]
    public void test_TC_3_1_07_shadows_raised()
    {
        AssertGray(50, AdjustmentSettings.Default with { Shadows = 100 }, 79);
    }

    [Fact]
    public void test_TC_3_1_08_correct_direction()
    {
        var bright = Run(200, 255, AdjustmentSettings.Default with { Highlights = 100 });
        var dark = Run(50, 255, AdjustmentSettings.Default with { Shadows = -100 });

        Assert.True(bright[2] > 200 && bright[1] > 200 && bright[0] > 200, $"Highlights +100 gave {Describe(bright)}.");
        Assert.True(dark[2] < 50 && dark[1] < 50 && dark[0] < 50, $"Shadows -100 gave {Describe(dark)}.");
    }

    [Fact]
    public void test_TC_3_1_09_alpha_is_kept()
    {
        var result = Run(100, 128, AdjustmentSettings.Default with { Exposure = 1.00 });

        Assert.Equal(128, result[3]);
    }

    private static void AssertGray(byte gray, AdjustmentSettings settings, int expected)
    {
        var result = Run(gray, 255, settings);

        Assert.True(
            Math.Abs(result[2] - expected) <= 1 && Math.Abs(result[1] - expected) <= 1 && Math.Abs(result[0] - expected) <= 1,
            $"Expected ({expected},{expected},{expected}) ±1 but got {Describe(result)}.");
        Assert.Equal(255, result[3]);
    }

    private static byte[] Run(byte gray, byte alpha, AdjustmentSettings settings)
    {
        var pixels = new byte[] { gray, gray, gray, alpha };
        ColorPipeline.Apply(pixels, 1, 1, settings, Seed);
        return pixels;
    }

    private static string Describe(byte[] bgra) => $"({bgra[2]},{bgra[1]},{bgra[0]})";
}
