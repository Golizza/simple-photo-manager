using System.Security.Cryptography;
using ImageMagick;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;
using Directory = System.IO.Directory;

namespace SimplePhotoManager.Tests.Export;

public sealed class ExportNetworkTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "spm-2-17-export-" + Guid.NewGuid().ToString("N")).Replace('\\', '/');

    /// <summary>
    /// Creates the temporary folder.
    /// </summary>
    public ExportNetworkTests() => Directory.CreateDirectory(_root);

    /// <summary>
    /// Deletes the temporary folder.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>
    /// Builds a small JPEG with a gradient.
    /// </summary>
    /// <returns>The bytes of the JPEG.</returns>
    private static byte[] SampleJpeg()
    {
        const int width = 96;
        const int height = 64;
        var raw = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 3;
                raw[i] = (byte)(x * 2);
                raw[i + 1] = (byte)(y * 3);
                raw[i + 2] = (byte)(x + y);
            }
        }

        var settings = new MagickReadSettings { Format = MagickFormat.Rgb, Width = width, Height = height, Depth = 8 };
        using var image = new MagickImage(raw, settings);
        image.Format = MagickFormat.Jpeg;
        image.Quality = 90;
        using var stream = new MemoryStream();
        image.Write(stream);
        return stream.ToArray();
    }

    [Fact]
    public async Task test_TC_2_17_07_leftover_part_does_not_block_export()
    {
        var source = _root + "/src/A.jpg";
        Directory.CreateDirectory(_root + "/src");
        File.WriteAllBytes(source, SampleJpeg());
        var before = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));
        Directory.CreateDirectory(_root + "/out");
        File.WriteAllBytes(_root + "/out/A.jpg.spm-part", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        var services = new ServiceCollection();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(_ => false));
        services.AddSingleton(TimeProvider.System);
        services.AddCommonPlatform().AddEditingModule().AddExportModule().AddImaging();
        using var provider = services.BuildServiceProvider();

        var results = await provider.GetRequiredService<IExportRunner>().RunAsync(
            [source],
            new ExportOptions { TargetDirectory = _root + "/out" },
            null,
            TestContext.Current.CancellationToken);

        var result = Assert.Single(results);
        Assert.Equal(ExportOutcome.Exported, result.Outcome);
        Assert.True(File.Exists(_root + "/out/A.jpg"), "The exported file is missing.");
        Assert.Empty(Directory.GetFiles(_root, "*.spm-part", SearchOption.AllDirectories));
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))));
    }
}
