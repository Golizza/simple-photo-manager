using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Presets;
using Xunit;

namespace SimplePhotoManager.Tests.Presets;

/// <summary>
/// Tests of preset intensity scaling.
/// </summary>
public class PresetScalingTests
{
    /// <summary>
    /// Gets the settings used by the tests: default with contrast 40.
    /// </summary>
    private static AdjustmentSettings S40 { get; } = AdjustmentSettings.Default with { Contrast = 40 };

    [Fact]
    public void test_TC_4_1_01_contrast_40_at_50()
    {
        Assert.Equal(20, PresetScaling.Scale(40, 50, 1));
    }

    [Fact]
    public void test_TC_4_1_02_midpoint_negative()
    {
        Assert.Equal(-8, PresetScaling.Scale(-15, 50, 1));
    }

    [Fact]
    public void test_TC_4_1_03_midpoint_positive()
    {
        Assert.Equal(8, PresetScaling.Scale(15, 50, 1));
    }

    [Fact]
    public void test_TC_4_1_04_exposure()
    {
        Assert.Equal(0.10, PresetScaling.Scale(0.20, 50, 0.05));
        Assert.Equal(0.05, PresetScaling.Scale(0.05, 50, 0.05));
    }

    [Fact]
    public void test_TC_4_1_05_zero_and_full()
    {
        Assert.Equal(AdjustmentSettings.Default, PresetScaling.Scale(S40, 0));
        Assert.Equal(S40, PresetScaling.Scale(S40, 100));
    }
}
