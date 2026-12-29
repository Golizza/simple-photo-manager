using SimplePhotoManager.Modules.Editing;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

public sealed class GeometryMathTests
{
    private static readonly GeometrySettings G = GeometrySettings.Default;
    private static readonly PixelSize Source = new(6000, 4000);

    [Fact]
    public void test_TC_3_4_01_straighten_scale()
    {
        Assert.InRange(GeometryMath.StraightenScale(6000, 4000, 5.0), 0.887368 - 0.000001, 0.887368 + 0.000001);
        Assert.InRange(GeometryMath.StraightenScale(6000, 4000, -5.0), 0.887368 - 0.000001, 0.887368 + 0.000001);
        Assert.Equal(1.0, GeometryMath.StraightenScale(6000, 4000, 0));
    }

    [Fact]
    public void test_TC_3_4_02_size_after_straighten()
    {
        Assert.Equal(new PixelSize(5324, 3549), GeometryMath.OutputSize(Source, G with { StraightenDegrees = 5 }));
    }

    [Fact]
    public void test_TC_3_4_03_quarter_turn()
    {
        Assert.Equal(new PixelSize(4000, 6000), GeometryMath.OutputSize(Source, G with { QuarterTurns = 1 }));
    }

    [Fact]
    public void test_TC_3_4_04_free()
    {
        Assert.Equal(new PixelSize(3000, 2000), GeometryMath.OutputSize(Source, G with { Crop = new(0, 0, 0.5, 0.5) }));
    }

    [Fact]
    public void test_TC_3_4_05_original_ratio()
    {
        var g = G with { Aspect = CropAspect.Original, Crop = new(0, 0, 0.5, 0.5) };
        Assert.Equal(new PixelSize(3000, 2000), GeometryMath.OutputSize(Source, g));
    }

    [Fact]
    public void test_TC_3_4_06_square()
    {
        var g = G with { Aspect = CropAspect.Square, Crop = new(0, 0, 0.5, 0.75) };
        Assert.Equal(new PixelSize(3000, 3000), GeometryMath.OutputSize(Source, g));
    }

    [Fact]
    public void test_TC_3_4_07_ratio_4x5()
    {
        var g = G with { Aspect = CropAspect.Ratio4x5, Crop = new(0, 0, 0.5, 0.9375) };
        Assert.Equal(new PixelSize(3000, 3750), GeometryMath.OutputSize(Source, g));
    }

    [Fact]
    public void test_TC_3_4_08_ratio_3x2()
    {
        var g = G with { Aspect = CropAspect.Ratio3x2, Crop = new(0, 0, 1, 1) };
        Assert.Equal(new PixelSize(6000, 4000), GeometryMath.OutputSize(Source, g));
    }

    [Fact]
    public void test_TC_3_4_09_ratio_16x9()
    {
        var g = G with { Aspect = CropAspect.Ratio16x9, Crop = new(0, 0, 1, 0.84375) };
        Assert.Equal(new PixelSize(6000, 3375), GeometryMath.OutputSize(Source, g));
    }

    [Fact]
    public void test_TC_3_4_10_ratio_9x16()
    {
        var g = G with { Aspect = CropAspect.Ratio9x16, Crop = new(0, 0, 0.375, 1) };
        Assert.Equal(new PixelSize(2250, 4000), GeometryMath.OutputSize(Source, g));
    }

    [Fact]
    public void test_TC_3_4_11_flipped_ratio()
    {
        var g = G with { Aspect = CropAspect.Ratio4x5, AspectFlipped = true, Crop = new(0, 0, 0.5, 0.6) };
        Assert.Equal(new PixelSize(3000, 2400), GeometryMath.OutputSize(Source, g));
    }
}
