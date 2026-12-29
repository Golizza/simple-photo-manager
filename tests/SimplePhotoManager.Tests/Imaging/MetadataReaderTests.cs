using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Imaging;

public sealed class MetadataReaderTests : IDisposable
{
    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "spm-metadata-" + Guid.NewGuid().ToString("N"));

    public MetadataReaderTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void test_TC_1_1_06_reads_make_model_taken_at_and_orientation()
    {
        var path = WriteJpeg("exif.jpg", withExif: true);

        var metadata = ReadFile(path, "DSC01234.JPG");

        Assert.Equal("Sony", metadata.Make);
        Assert.Equal("ILCE-7C", metadata.Model);
        Assert.Equal(new DateTime(2026, 12, 21, 10, 15, 30), metadata.TakenAt);
        Assert.Equal(DateTimeKind.Unspecified, metadata.TakenAt!.Value.Kind);
        Assert.Equal(6, metadata.Orientation);
    }

    [Fact]
    public void test_TC_1_1_07_jpeg_without_exif_gives_empty_fields()
    {
        var path = WriteJpeg("plain.jpg", withExif: false);

        var metadata = ReadFile(path, "plain.jpg");

        Assert.Null(metadata.Make);
        Assert.Null(metadata.Model);
        Assert.Null(metadata.TakenAt);
        Assert.Equal(1, metadata.Orientation);
    }

    [Fact]
    public void test_TC_1_1_08_broken_file_does_not_throw()
    {
        var garbage = new byte[1000];
        new Random(42).NextBytes(garbage);
        garbage[0] = 0xFF;
        garbage[1] = 0xD8;

        var reader = CreateReader();
        foreach (var bytes in new[] { garbage, Array.Empty<byte>() })
        {
            using var stream = new MemoryStream(bytes);
            var metadata = reader.Read(stream, "broken.jpg");

            Assert.Null(metadata.Make);
            Assert.Null(metadata.Model);
            Assert.Null(metadata.TakenAt);
            Assert.Equal(1, metadata.Orientation);
        }
    }

    [Fact]
    public void test_TC_1_1_09_source_file_is_unchanged()
    {
        var path = WriteJpeg("hash.jpg", withExif: true);
        var before = Hash(path);

        ReadFile(path, "DSC01234.JPG");

        Assert.Equal(before, Hash(path));
    }

    private static IMetadataReader CreateReader()
    {
        var services = new ServiceCollection().AddImaging();
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(IMetadataReader));
        Assert.True(descriptor is not null, "AddImaging() chưa đăng ký IMetadataReader");

        if (descriptor.ImplementationInstance is IMetadataReader instance)
        {
            return instance;
        }

        if (descriptor.ImplementationFactory is not null)
        {
            // Nhà máy của hiện thực không dùng provider cho bộ đọc này.
            return (IMetadataReader)descriptor.ImplementationFactory(null!);
        }

        var type = descriptor.ImplementationType;
        Assert.True(type is not null, "IMetadataReader không có kiểu hiện thực");
        return (IMetadataReader)Activator.CreateInstance(type, nonPublic: true)!;
    }

    private static PhotoMetadata ReadFile(string path, string fileName)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return CreateReader().Read(stream, fileName);
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private string WriteJpeg(string name, bool withExif)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, BuildJpeg(64, 48, withExif));
        return path;
    }

    // JPEG tối thiểu, đủ khung (SOI, APP1, DQT, SOF0, SOS, EOI) để bộ đọc siêu dữ liệu nhận dạng.
    private static byte[] BuildJpeg(int width, int height, bool withExif)
    {
        using var output = new MemoryStream();
        output.Write([0xFF, 0xD8]);

        if (withExif)
        {
            var tiff = BuildTiff();
            var length = 2 + 6 + tiff.Length;
            output.Write([0xFF, 0xE1, (byte)(length >> 8), (byte)length]);
            output.Write("Exif\0\0"u8);
            output.Write(tiff);
        }

        output.Write([0xFF, 0xDB, 0x00, 0x43, 0x00]);
        output.Write(Enumerable.Repeat((byte)1, 64).ToArray());
        output.Write([0xFF, 0xC0, 0x00, 0x0B, 0x08,
            (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 0x01, 0x01, 0x11, 0x00]);
        output.Write([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);
        output.Write([0x00, 0x00]);
        output.Write([0xFF, 0xD9]);
        return output.ToArray();
    }

    // TIFF little-endian: IFD0 (Make, Model, Orientation, trỏ tới Exif IFD) và Exif IFD (DateTimeOriginal).
    private static byte[] BuildTiff()
    {
        var make = Encoding.ASCII.GetBytes("Sony\0");
        var model = Encoding.ASCII.GetBytes("ILCE-7C\0");
        var taken = Encoding.ASCII.GetBytes("2026:12:21 10:15:30\0");

        const int ifd0Offset = 8;
        const int ifd0Size = 2 + 4 * 12 + 4;
        var makeOffset = ifd0Offset + ifd0Size;
        var modelOffset = makeOffset + make.Length;
        var exifIfdOffset = (modelOffset + model.Length + 1) & ~1;
        var exifIfdSize = 2 + 12 + 4;
        var takenOffset = exifIfdOffset + exifIfdSize;

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        writer.Write((byte)'I');
        writer.Write((byte)'I');
        writer.Write((ushort)42);
        writer.Write((uint)ifd0Offset);

        writer.Write((ushort)4);
        WriteEntry(writer, 0x010F, 2, (uint)make.Length, (uint)makeOffset);
        WriteEntry(writer, 0x0110, 2, (uint)model.Length, (uint)modelOffset);
        WriteEntry(writer, 0x0112, 3, 1, 6);
        WriteEntry(writer, 0x8769, 4, 1, (uint)exifIfdOffset);
        writer.Write((uint)0);

        writer.Write(make);
        writer.Write(model);
        while (stream.Length < exifIfdOffset)
        {
            writer.Write((byte)0);
        }

        writer.Write((ushort)1);
        WriteEntry(writer, 0x9003, 2, (uint)taken.Length, (uint)takenOffset);
        writer.Write((uint)0);
        writer.Write(taken);

        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteEntry(BinaryWriter writer, ushort tag, ushort type, uint count, uint value)
    {
        writer.Write(tag);
        writer.Write(type);
        writer.Write(count);
        writer.Write(value);
    }
}
