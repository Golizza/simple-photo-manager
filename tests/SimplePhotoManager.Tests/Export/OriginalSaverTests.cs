using System.Security.Cryptography;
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
using Directory = System.IO.Directory;
using Rational = ImageMagick.Rational;

namespace SimplePhotoManager.Tests.Export;

/// <summary>
/// An <see cref="IOriginalFiles"/> that hands every call to the real one, except <see cref="Replace"/>, which fails.
/// </summary>
internal sealed class FailingReplaceOriginalFiles : IOriginalFiles
{
    private readonly IOriginalFiles _inner;

    /// <summary>
    /// Initializes the fake around the real implementation.
    /// </summary>
    /// <param name="inner">The real implementation.</param>
    public FailingReplaceOriginalFiles(IOriginalFiles inner) => _inner = inner;

    /// <inheritdoc/>
    public string BackupPath(string photoPath) => _inner.BackupPath(photoPath);

    /// <inheritdoc/>
    public bool HasBackup(string photoPath) => _inner.HasBackup(photoPath);

    /// <inheritdoc/>
    public void EnsureBackup(string photoPath) => _inner.EnsureBackup(photoPath);

    /// <inheritdoc/>
    public void Replace(string photoPath, Stream content) => throw new IOException("disk error");

    /// <inheritdoc/>
    public void Restore(string photoPath) => _inner.Restore(photoPath);
}

/// <summary>
/// An <see cref="IReadOnlyFiles"/> that returns different bytes for the second read of one file.
/// </summary>
internal sealed class DifferentSecondReadFiles : ReadOnlyFilesFake
{
    private readonly string _path;
    private int _reads;

    /// <summary>
    /// Initializes the fake around the real implementation.
    /// </summary>
    /// <param name="inner">The real implementation.</param>
    /// <param name="path">The full path of the file whose second read differs.</param>
    public DifferentSecondReadFiles(IReadOnlyFiles inner, string path)
        : base(inner)
    {
        _path = path.Replace('\\', '/');
    }

    /// <inheritdoc/>
    public override Stream OpenRead(string path)
    {
        if (!string.Equals(path.Replace('\\', '/'), _path, StringComparison.OrdinalIgnoreCase)
            || Interlocked.Increment(ref _reads) != 2)
        {
            return Inner.OpenRead(path);
        }

        using var real = Inner.OpenRead(path);
        using var copy = new MemoryStream();
        real.CopyTo(copy);
        var bytes = copy.ToArray();
        bytes[bytes.Length / 2] ^= 0xFF;
        return new MemoryStream(bytes);
    }
}

public sealed class OriginalSaverTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "spm-3-10-" + Guid.NewGuid().ToString("N")).Replace('\\', '/');

    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photos.
    /// </summary>
    public OriginalSaverTests() => Directory.CreateDirectory(Folder);

    private string Folder => _root + "/Photos";

    /// <summary>
    /// Deletes the temporary folder and the services.
    /// </summary>
    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>
    /// The services a test works with.
    /// </summary>
    private sealed class Harness
    {
        public required IOriginalSaver Saver { get; init; }

        public required IOriginalFiles Files { get; init; }

        public required IEditStore Store { get; init; }

        public required IExportEncoder Encoder { get; init; }
    }

    /// <summary>
    /// Builds the real services, optionally with a card guard or a wrapper around a real service.
    /// </summary>
    /// <param name="onCard">Tells which paths are on a memory card; <see langword="null"/> for none.</param>
    /// <param name="wrapRead">Wraps the real <see cref="IReadOnlyFiles"/>; <see langword="null"/> for the real one.</param>
    /// <param name="wrapOriginal">Wraps the real <see cref="IOriginalFiles"/>; <see langword="null"/> for the real one.</param>
    /// <returns>The harness.</returns>
    private Harness Build(
        Func<string, bool>? onCard = null,
        Func<IReadOnlyFiles, IReadOnlyFiles>? wrapRead = null,
        Func<IOriginalFiles, IOriginalFiles>? wrapOriginal = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(onCard ?? (_ => false)));
        services.AddSingleton(TimeProvider.System);
        services.AddCommonPlatform().AddEditingModule().AddExportModule().AddImaging();

        if (wrapRead is not null)
        {
            var first = services.BuildServiceProvider();
            _providers.Add(first);
            services.AddSingleton(wrapRead(first.GetRequiredService<IReadOnlyFiles>()));
        }

        if (wrapOriginal is not null)
        {
            var second = services.BuildServiceProvider();
            _providers.Add(second);
            services.AddSingleton(wrapOriginal(second.GetRequiredService<IOriginalFiles>()));
        }

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return new Harness
        {
            Saver = provider.GetRequiredService<IOriginalSaver>(),
            Files = provider.GetRequiredService<IOriginalFiles>(),
            Store = provider.GetRequiredService<IEditStore>(),
            Encoder = provider.GetRequiredService<IExportEncoder>(),
        };
    }

    /// <summary>
    /// Writes a sample JPEG into the photo folder.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The full path of the file.</returns>
    private string Photo(string name)
    {
        var path = Folder + "/" + name;
        File.WriteAllBytes(path, SampleJpeg());
        return path;
    }

    /// <summary>
    /// Builds a JPEG with a gradient, camera, time, GPS and the orientation 6 in its EXIF.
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
        image.Orientation = ImageMagick.Orientation.RightTop;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Model, "X-T1");
        exif.SetValue(ExifTag.DateTimeOriginal, "2026:12:21 10:00:00");
        exif.SetValue(ExifTag.Orientation, (ushort)ImageMagick.Orientation.RightTop);
        exif.SetValue(ExifTag.GPSLatitudeRef, "N");
        exif.SetValue(ExifTag.GPSLatitude, [new Rational(10, 1), new Rational(30, 1), new Rational(0, 1)]);
        exif.SetValue(ExifTag.GPSLongitudeRef, "E");
        exif.SetValue(ExifTag.GPSLongitude, [new Rational(106, 1), new Rational(40, 1), new Rational(0, 1)]);
        image.SetProfile(exif);
        using var stream = new MemoryStream();
        image.Write(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Computes the SHA-256 of a file.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The hash as hexadecimal text.</returns>
    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>
    /// Builds an edit with an exposure and a contrast.
    /// </summary>
    /// <param name="exposure">The exposure.</param>
    /// <param name="contrast">The contrast.</param>
    /// <returns>The edit.</returns>
    private static PhotoEdit Edit(double exposure, int contrast = 0) =>
        PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Exposure = exposure, Contrast = contrast } };

    /// <summary>
    /// Lists the half-written files under the temporary folder.
    /// </summary>
    /// <returns>The full paths of the <c>.spm-part</c> files.</returns>
    private List<string> PartFiles() =>
        Directory.EnumerateFiles(_root, "*.spm-part", SearchOption.AllDirectories).ToList();

    /// <summary>
    /// Reads the metadata directories of a JPEG file.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The directories.</returns>
    private static List<MetadataExtractor.Directory> Metadata(string path)
    {
        using var stream = File.OpenRead(path);
        return ImageMetadataReader.ReadMetadata(stream).ToList();
    }

    /// <summary>
    /// Fails with the position of the first different byte when two arrays differ.
    /// </summary>
    /// <param name="expected">The bytes that must be there.</param>
    /// <param name="actual">The bytes that are there.</param>
    private static void AssertSameBytes(byte[] expected, byte[] actual)
    {
        var index = actual.AsSpan().CommonPrefixLength(expected);
        Assert.True(
            index == expected.Length && actual.Length == expected.Length,
            "The file has " + actual.Length + " bytes, expected " + expected.Length + "; they differ from byte " + index);
    }

    [Fact]
    public void test_TC_3_10_01_first_save_keeps_original()
    {
        var h = Build();
        var a = Photo("A.jpg");
        var before = Sha(a);
        h.Store.Save(a, Edit(1.0));

        var outcome = h.Saver.Save(a);

        Assert.Equal(SaveOriginalOutcome.Saved, outcome);
        var backup = Folder + "/.photo/originals/A.jpg";
        Assert.True(File.Exists(backup), "The backup is missing");
        Assert.Equal(before, Sha(backup));
        Assert.NotEqual(before, Sha(a));
        Assert.Empty(PartFiles());
    }

    [Fact]
    public void test_TC_3_10_02_photo_carries_the_edit()
    {
        var h = Build();
        var a = Photo("A.jpg");
        var original = File.ReadAllBytes(a);
        h.Store.Save(a, Edit(1.0));
        h.Saver.Save(a);

        using var source = new MemoryStream(original);
        using var target = new MemoryStream();
        h.Encoder.Encode(source, "A.jpg", target, Edit(1.0), 95, null, true);

        AssertSameBytes(target.ToArray(), File.ReadAllBytes(a));
    }

    [Fact]
    public void test_TC_3_10_03_edit_back_to_default()
    {
        var h = Build();
        var a = Photo("A.jpg");
        h.Store.Save(a, Edit(1.0));
        h.Saver.Save(a);

        Assert.Equal(PhotoEdit.Default, h.Store.Load(a));
    }

    [Fact]
    public void test_TC_3_10_04_keeps_exif()
    {
        var h = Build();
        var a = Photo("A.jpg");
        var before = Metadata(a);
        Assert.NotEmpty(before.OfType<GpsDirectory>());
        h.Store.Save(a, Edit(1.0));
        h.Saver.Save(a);

        var after = Metadata(a);

        Assert.Equal(
            before.OfType<ExifIfd0Directory>().Single().GetString(ExifDirectoryBase.TagModel),
            after.OfType<ExifIfd0Directory>().Single().GetString(ExifDirectoryBase.TagModel));
        Assert.Equal(
            before.OfType<ExifSubIfdDirectory>().Single().GetDateTime(ExifDirectoryBase.TagDateTimeOriginal),
            after.OfType<ExifSubIfdDirectory>().Single().GetDateTime(ExifDirectoryBase.TagDateTimeOriginal));
        var gpsBefore = before.OfType<GpsDirectory>().Single().GetGeoLocation();
        var gpsAfter = after.OfType<GpsDirectory>().Single().GetGeoLocation();
        Assert.NotNull(gpsBefore);
        Assert.NotNull(gpsAfter);
        Assert.Equal(gpsBefore.Value.Latitude, gpsAfter.Value.Latitude, 6);
        Assert.Equal(gpsBefore.Value.Longitude, gpsAfter.Value.Longitude, 6);
        Assert.True(
            after.OfType<ExifIfd0Directory>().Single().TryGetInt32(ExifDirectoryBase.TagOrientation, out var orientation),
            "The saved photo has no orientation");
        Assert.Equal(1, orientation);
    }

    [Fact]
    public void test_TC_3_10_05_second_save_keeps_backup()
    {
        var h = Build();
        var a = Photo("A.jpg");
        var original = Sha(a);
        h.Store.Save(a, Edit(1.0));
        Assert.Equal(SaveOriginalOutcome.Saved, h.Saver.Save(a));
        var afterFirst = Sha(a);
        h.Store.Save(a, Edit(0, contrast: 40));

        var outcome = h.Saver.Save(a);

        Assert.Equal(SaveOriginalOutcome.Saved, outcome);
        Assert.Equal(original, Sha(Folder + "/.photo/originals/A.jpg"));
        Assert.NotEqual(afterFirst, Sha(a));
    }

    [Fact]
    public void test_TC_3_10_06_nothing_to_save()
    {
        var h = Build();
        var a = Photo("A.jpg");
        var before = Sha(a);

        var outcome = h.Saver.Save(a);

        Assert.Equal(SaveOriginalOutcome.NothingToSave, outcome);
        Assert.Equal(before, Sha(a));
        Assert.False(Directory.Exists(Folder + "/.photo/originals"), "The backup folder was created");
    }

    [Fact]
    public void test_TC_3_10_07_restore()
    {
        var h = Build();
        var a = Photo("A.jpg");
        var original = Sha(a);
        h.Store.Save(a, Edit(1.0));
        Assert.Equal(SaveOriginalOutcome.Saved, h.Saver.Save(a));
        h.Store.Save(a, Edit(0, contrast: 40));
        Assert.Equal(SaveOriginalOutcome.Saved, h.Saver.Save(a));
        Assert.NotEqual(original, Sha(a));

        var outcome = h.Saver.Restore(a);

        Assert.Equal(SaveOriginalOutcome.Saved, outcome);
        Assert.Equal(original, Sha(a));
        var backup = Folder + "/.photo/originals/A.jpg";
        Assert.True(File.Exists(backup), "The backup is gone");
        Assert.Equal(original, Sha(backup));
        Assert.Equal(PhotoEdit.Default, h.Store.Load(a));
    }

    [Fact]
    public void test_TC_3_10_08_restore_without_backup()
    {
        var h = Build();
        Photo("A.jpg");
        var b = Photo("B.jpg");
        var before = Sha(b);

        var outcome = h.Saver.Restore(b);

        Assert.Equal(SaveOriginalOutcome.NotAllowed, outcome);
        Assert.Equal(before, Sha(b));
    }

    [Fact]
    public void test_TC_3_10_09_failure_while_writing()
    {
        var h = Build(wrapOriginal: real => new FailingReplaceOriginalFiles(real));
        var a = Photo("A.jpg");
        var before = Sha(a);
        h.Store.Save(a, Edit(1.0));

        var outcome = h.Saver.Save(a);

        Assert.Equal(SaveOriginalOutcome.Failed, outcome);
        Assert.Equal(before, Sha(a));
        Assert.Equal(Edit(1.0), h.Store.Load(a));
    }

    [Fact]
    public void test_TC_2_17_12_save_original_when_network_is_lost()
    {
        var h = Build(wrapOriginal: real => new FailingReplaceOriginalFiles(real));
        var a = Photo("A.jpg");
        var before = Sha(a);
        h.Store.Save(a, Edit(1.0));
        var editsBefore = EditFileHashes();

        var outcome = h.Saver.Save(a);

        Assert.Equal(SaveOriginalOutcome.Failed, outcome);
        Assert.Equal(before, Sha(a));
        Assert.Equal(editsBefore, EditFileHashes());
    }

    /// <summary>
    /// Hashes the edit files of the photo folder, not the backups.
    /// </summary>
    /// <returns>One line per file: its path and SHA-256, in path order.</returns>
    private List<string> EditFileHashes() =>
        Directory.Exists(Folder + "/.photo")
            ? Directory.GetFiles(Folder + "/.photo", "*", SearchOption.AllDirectories)
                .Select(path => path.Replace('\\', '/'))
                .Where(path => !path.Contains("/originals/", StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => path + " " + Sha(path))
                .ToList()
            : [];

    [Fact]
    public void test_TC_3_10_10_wrong_backup_copy()
    {
        var a = Photo("A.jpg");
        var before = Sha(a);
        var direct = Build(wrapRead: real => new DifferentSecondReadFiles(real, a));

        Assert.ThrowsAny<Exception>(() => direct.Files.EnsureBackup(a));

        Assert.False(direct.Files.HasBackup(a), "A backup was left behind");
        Assert.False(File.Exists(Folder + "/.photo/originals/A.jpg"), "The backup file was left behind");
        Assert.Empty(PartFiles());

        var saving = Build(wrapRead: real => new DifferentSecondReadFiles(real, a));
        saving.Store.Save(a, Edit(1.0));

        var outcome = saving.Saver.Save(a);

        Assert.Equal(SaveOriginalOutcome.Failed, outcome);
        Assert.Equal(before, Sha(a));
        Assert.False(File.Exists(Folder + "/.photo/originals/A.jpg"), "The backup file was left behind");
        Assert.Empty(PartFiles());
    }

    [Fact]
    public void test_TC_3_10_11_on_card()
    {
        var a = Photo("A.jpg");
        var before = Sha(a);
        var h = Build(onCard: _ => true);

        Assert.False(h.Saver.CanSave(a));
        Assert.ThrowsAny<IOException>(() => h.Files.BackupPath(a));
        Assert.ThrowsAny<IOException>(() => h.Files.HasBackup(a));
        Assert.ThrowsAny<IOException>(() => h.Files.EnsureBackup(a));
        Assert.ThrowsAny<IOException>(() => h.Files.Replace(a, new MemoryStream([1, 2, 3])));
        Assert.ThrowsAny<IOException>(() => h.Files.Restore(a));

        Assert.Equal(before, Sha(a));
        Assert.False(Directory.Exists(Folder + "/.photo"), "Something was written next to the photo");
        Assert.Empty(PartFiles());
    }

    [Fact]
    public void test_TC_3_10_12_not_a_jpeg()
    {
        var h = Build();
        var png = Folder + "/P.png";
        using (var image = new MagickImage(MagickColors.Gray, 32, 32))
        {
            image.Format = MagickFormat.Png;
            image.Write(png);
        }

        var before = Sha(png);
        h.Store.Save(png, Edit(1.0));

        Assert.False(h.Saver.CanSave(png));
        Assert.Equal(SaveOriginalOutcome.NotAllowed, h.Saver.Save(png));
        Assert.Equal(before, Sha(png));
    }

    [Fact]
    public void test_TC_3_10_13_never_overwrites_backup()
    {
        var h = Build();
        var a = Photo("A.jpg");
        var backup = Folder + "/.photo/originals/A.jpg";
        Directory.CreateDirectory(Folder + "/.photo/originals");
        File.WriteAllBytes(backup, [9, 8, 7, 6, 5]);
        var kept = Sha(backup);

        h.Files.EnsureBackup(a);

        Assert.Equal(kept, Sha(backup));
    }

    [Fact]
    public void test_TC_3_10_14_raw_jpeg_pair()
    {
        var h = Build();
        var jpg = Photo("C.JPG");
        var arw = Folder + "/C.ARW";
        var raw = new byte[2000];
        new Random(12345).NextBytes(raw);
        File.WriteAllBytes(arw, raw);
        var rawBefore = Sha(arw);
        var jpgBefore = Sha(jpg);
        h.Store.Save(jpg, Edit(1.0));

        var outcome = h.Saver.Save(jpg);

        Assert.Equal(SaveOriginalOutcome.Saved, outcome);
        Assert.NotEqual(jpgBefore, Sha(jpg));
        Assert.Equal(rawBefore, Sha(arw));
    }
}
