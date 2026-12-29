using ImageMagick;
using ImageMagick.Formats;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;
using Rational = ImageMagick.Rational;

namespace SimplePhotoManager.Tests.Imaging;

public sealed class ExportEncoderTests
{
    [Fact]
    public void test_TC_4_4_11_long_edge()
    {
        var jpeg = SolidJpeg(4000, 3000, 100, 90);
        var expected = new Dictionary<int, (int Width, int Height)>
        {
            [4096] = (4000, 3000),
            [2048] = (2048, 1536),
            [1080] = (1080, 810),
        };

        foreach (var (edge, size) in expected)
        {
            var output = Encode(jpeg, PhotoEdit.Default, 90, edge, true);

            Assert.Equal(size, Size(output));
        }
    }

    [Fact]
    public void test_TC_4_4_12_never_enlarges()
    {
        var jpeg = SolidJpeg(800, 600, 100, 90);

        var output = Encode(jpeg, PhotoEdit.Default, 90, 1080, true);

        Assert.Equal((800, 600), Size(output));
    }

    [Fact]
    public void test_TC_4_4_13_turns_upright()
    {
        var jpeg = SolidJpeg(40, 20, 100, 90, orientation: ImageMagick.Orientation.RightTop);
        Assert.Equal(6, Orientation(jpeg));

        var output = Encode(jpeg, PhotoEdit.Default, 90, null, true);

        Assert.Equal((20, 40), Size(output));
        Assert.Equal(1, Orientation(output));
    }

    [Fact]
    public void test_TC_4_4_14_drops_and_keeps_gps()
    {
        var jpeg = SolidJpeg(64, 48, 100, 90, exif =>
        {
            exif.SetValue(ExifTag.GPSLatitudeRef, "N");
            exif.SetValue(ExifTag.GPSLatitude, [new Rational(10, 1), new Rational(30, 1), new Rational(0, 1)]);
            exif.SetValue(ExifTag.GPSLongitudeRef, "E");
            exif.SetValue(ExifTag.GPSLongitude, [new Rational(106, 1), new Rational(40, 1), new Rational(0, 1)]);
        });
        Assert.NotEmpty(ReadMetadata(jpeg).OfType<GpsDirectory>());

        var without = Encode(jpeg, PhotoEdit.Default, 90, null, keepGps: false);
        var with = Encode(jpeg, PhotoEdit.Default, 90, null, keepGps: true);

        Assert.Empty(ReadMetadata(without).OfType<GpsDirectory>());
        Assert.NotEmpty(ReadMetadata(with).OfType<GpsDirectory>());
    }

    [Fact]
    public void test_TC_4_4_15_keeps_camera_info()
    {
        var jpeg = SolidJpeg(64, 48, 100, 90, exif =>
        {
            exif.SetValue(ExifTag.Model, "X-T1");
            exif.SetValue(ExifTag.DateTimeOriginal, "2026:12:21 10:00:00");
        });

        var output = Encode(jpeg, PhotoEdit.Default, 90, null, true);

        var directories = ReadMetadata(output);
        var ifd0 = directories.OfType<ExifIfd0Directory>().Single();
        var sub = directories.OfType<ExifSubIfdDirectory>().Single();
        Assert.Equal("X-T1", ifd0.GetString(ExifDirectoryBase.TagModel));
        Assert.Equal(
            new DateTime(2026, 12, 21, 10, 0, 0),
            sub.GetDateTime(ExifDirectoryBase.TagDateTimeOriginal));
    }

    [Fact]
    public void test_TC_4_4_16_applies_the_edit()
    {
        var jpeg = SolidJpeg(100, 100, 100, 100);
        var edit = PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Exposure = 1.0 } };

        var output = Encode(jpeg, edit, 100, null, true);

        using var image = new MagickImage(output);
        using var pixels = image.GetPixels();
        var pixel = pixels.GetPixel((int)(image.Width / 2), (int)(image.Height / 2)).ToArray()!;
        for (var channel = 0; channel < 3; channel++)
        {
            Assert.InRange((int)pixel[channel], 135, 141);
        }
    }

    [Fact]
    public void test_TC_4_4_17_quality_changes_size()
    {
        var jpeg = NoisyJpeg(256, 256, new Random(45));

        var low = Encode(jpeg, PhotoEdit.Default, 60, null, true);
        var high = Encode(jpeg, PhotoEdit.Default, 100, null, true);

        Assert.True(low.Length < high.Length, $"Chất lượng 60 có {low.Length} byte, chất lượng 100 có {high.Length} byte.");
    }

    /// <summary>
    /// Runs the real encoder on a JPEG.
    /// </summary>
    /// <param name="jpeg">The bytes of the source photo.</param>
    /// <param name="edit">The edit to apply.</param>
    /// <param name="quality">The JPEG quality.</param>
    /// <param name="maxLongEdge">The longest allowed edge, or <see langword="null"/>.</param>
    /// <param name="keepGps">Whether the GPS position is kept.</param>
    /// <returns>The bytes of the exported JPEG.</returns>
    private static byte[] Encode(byte[] jpeg, PhotoEdit edit, int quality, int? maxLongEdge, bool keepGps)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(_ => false));
        services.AddSingleton(TimeProvider.System);
        services.AddCommonPlatform().AddEditingModule().AddImaging();
        using var provider = services.BuildServiceProvider();
        var encoder = provider.GetRequiredService<IExportEncoder>();

        using var source = new MemoryStream(jpeg);
        using var target = new MemoryStream();
        encoder.Encode(source, "photo.jpg", target, edit, quality, maxLongEdge, keepGps);
        return target.ToArray();
    }

    /// <summary>
    /// Reads the metadata directories of a JPEG.
    /// </summary>
    /// <param name="jpeg">The bytes of the JPEG.</param>
    /// <returns>The directories.</returns>
    private static IReadOnlyList<MetadataExtractor.Directory> ReadMetadata(byte[] jpeg)
    {
        using var stream = new MemoryStream(jpeg);
        return ImageMetadataReader.ReadMetadata(stream).ToList();
    }

    /// <summary>
    /// Reads the EXIF orientation of a JPEG.
    /// </summary>
    /// <param name="jpeg">The bytes of the JPEG.</param>
    /// <returns>The orientation, or 0 when there is none.</returns>
    private static int Orientation(byte[] jpeg) =>
        ReadMetadata(jpeg).OfType<ExifIfd0Directory>().FirstOrDefault()?.TryGetInt32(ExifDirectoryBase.TagOrientation, out var value) == true
            ? value
            : 0;

    /// <summary>
    /// Reads the pixel size of a JPEG.
    /// </summary>
    /// <param name="jpeg">The bytes of the JPEG.</param>
    /// <returns>The width and height.</returns>
    private static (int Width, int Height) Size(byte[] jpeg)
    {
        using var image = new MagickImage(jpeg);
        return ((int)image.Width, (int)image.Height);
    }

    /// <summary>
    /// Builds a gray JPEG.
    /// </summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="gray">The gray level, from 0 to 255.</param>
    /// <param name="quality">The JPEG quality.</param>
    /// <param name="exifSetup">Fills the EXIF profile, or <see langword="null"/> for none.</param>
    /// <param name="orientation">The EXIF orientation to write, or <see langword="null"/> to leave it unset.</param>
    /// <returns>The bytes of the JPEG.</returns>
    private static byte[] SolidJpeg(
        int width,
        int height,
        byte gray,
        int quality,
        Action<ExifProfile>? exifSetup = null,
        ImageMagick.Orientation? orientation = null)
    {
        using var image = new MagickImage(MagickColor.FromRgb(gray, gray, gray), (uint)width, (uint)height);
        if (orientation is not null)
        {
            // Magick.NET rewrites the EXIF tag from the image property on write, so set both and force a profile.
            image.Orientation = orientation.Value;
            var inner = exifSetup;
            exifSetup = exif =>
            {
                inner?.Invoke(exif);
                exif.SetValue(ExifTag.Orientation, (ushort)orientation.Value);
            };
        }

        return WriteJpeg(image, quality, exifSetup);
    }

    /// <summary>
    /// Builds a JPEG of random pixels.
    /// </summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="random">The source of the noise.</param>
    /// <returns>The bytes of the JPEG.</returns>
    private static byte[] NoisyJpeg(int width, int height, Random random)
    {
        var raw = new byte[width * height * 3];
        random.NextBytes(raw);
        var settings = new MagickReadSettings
        {
            Format = MagickFormat.Rgb,
            Width = (uint)width,
            Height = (uint)height,
            Depth = 8,
        };
        using var image = new MagickImage(raw, settings);
        return WriteJpeg(image, 95, null);
    }

    /// <summary>
    /// Writes an image as JPEG.
    /// </summary>
    /// <param name="image">The image to write.</param>
    /// <param name="quality">The JPEG quality.</param>
    /// <param name="exifSetup">Fills the EXIF profile, or <see langword="null"/> for none.</param>
    /// <returns>The bytes of the JPEG.</returns>
    private static byte[] WriteJpeg(MagickImage image, int quality, Action<ExifProfile>? exifSetup)
    {
        image.Format = MagickFormat.Jpeg;
        image.Quality = (uint)quality;
        if (exifSetup is not null)
        {
            var exif = new ExifProfile();
            exifSetup(exif);
            image.SetProfile(exif);
        }

        using var stream = new MemoryStream();
        image.Write(stream);
        return stream.ToArray();
    }
}
