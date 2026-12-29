using SimplePhotoManager.Modules.Editing;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

public sealed class AdjustmentSettingsTests
{
    [Fact]
    public void test_TC_3_1_10_normalize_clamps_to_range()
    {
        var settings = AdjustmentSettings.Default with
        {
            Exposure = 2.37,
            Contrast = 150,
            Highlights = -101,
            Fade = -5,
            Grain = 101,
        };

        var result = settings.Normalize();

        Assert.Equal(2.00, result.Exposure);
        Assert.Equal(100, result.Contrast);
        Assert.Equal(-100, result.Highlights);
        Assert.Equal(0, result.Fade);
        Assert.Equal(100, result.Grain);
    }

    [Fact]
    public void test_TC_3_1_11_normalize_rounds_exposure_to_step()
    {
        Assert.Equal(0.10, (AdjustmentSettings.Default with { Exposure = 0.12 }).Normalize().Exposure);
        Assert.Equal(-0.15, (AdjustmentSettings.Default with { Exposure = -0.125 }).Normalize().Exposure);
        Assert.Equal(0.05, (AdjustmentSettings.Default with { Exposure = 0.025 }).Normalize().Exposure);
    }

    [Fact]
    public void test_TC_3_1_12_default_is_all_zero()
    {
        var d = AdjustmentSettings.Default;

        Assert.Equal(0.0, d.Exposure);
        Assert.Equal(0, d.Contrast);
        Assert.Equal(0, d.Highlights);
        Assert.Equal(0, d.Shadows);
        Assert.Equal(0, d.Warmth);
        Assert.Equal(0, d.Tint);
        Assert.Equal(0, d.Saturation);
        Assert.Equal(0, d.Fade);
        Assert.Equal(0, d.Vignette);
        Assert.Equal(0, d.Grain);
    }
}
