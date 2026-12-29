using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

public sealed class PhotoRendererTests
{
    private const uint Seed = 12345;

    private static IPhotoRenderer CreateRenderer() =>
        new ServiceCollection().AddEditingModule().BuildServiceProvider().GetRequiredService<IPhotoRenderer>();

    [Fact]
    public void test_TC_3_4_12_no_empty_corners()
    {
        var bgra = new byte[300 * 200 * 4];
        Array.Fill(bgra, (byte)255);
        var source = new PixelImage(300, 200, bgra);
        var renderer = CreateRenderer();

        foreach (var degrees in new[] { -15.0, -7.5, -0.1, 0.1, 7.5, 15.0 })
        {
            var edit = PhotoEdit.Default with
            {
                Geometry = GeometrySettings.Default with { StraightenDegrees = degrees },
            };
            var result = renderer.Render(source, edit, Seed);

            Assert.True(result.Width > 0 && result.Height > 0, $"Empty output at {degrees} degrees.");
            Assert.Equal(result.Width * result.Height * 4, result.Bgra.Length);
            for (var i = 0; i < result.Bgra.Length; i++)
            {
                if (i % 4 == 3)
                {
                    continue;
                }

                Assert.True(
                    result.Bgra[i] >= 254,
                    $"Byte {i} (pixel {i / 4}, channel {i % 4}) is {result.Bgra[i]} at {degrees} degrees.");
            }
        }
    }

    [Fact]
    public void test_TC_3_4_13_rotation_direction()
    {
        byte[] bgra = [0, 0, 255, 255, 255, 0, 0, 255];
        var source = new PixelImage(2, 1, bgra);
        var edit = PhotoEdit.Default with { Geometry = GeometrySettings.Default with { QuarterTurns = 1 } };

        var result = CreateRenderer().Render(source, edit, Seed);

        Assert.Equal(1, result.Width);
        Assert.Equal(2, result.Height);
        Assert.Equal(new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, result.Bgra);
    }

    [Fact]
    public void test_TC_3_4_14_default_and_source_unchanged()
    {
        var original = new byte[32 * 24 * 4];
        new Random(34).NextBytes(original);
        var bytes = (byte[])original.Clone();
        var source = new PixelImage(32, 24, bytes);
        var renderer = CreateRenderer();

        var first = renderer.Render(source, PhotoEdit.Default, Seed);
        Assert.Equal(original, first.Bgra);
        Assert.Equal(original, bytes);

        renderer.Render(source, PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Exposure = 1 } }, Seed);
        Assert.Equal(original, bytes);
    }
}
