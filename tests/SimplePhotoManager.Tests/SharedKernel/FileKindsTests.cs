using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.SharedKernel;

public class FileKindsTests
{
    [Fact]
    public void test_TC_1_1_01_every_req_extension_maps_to_its_group()
    {
        var groups = new (FileKind Kind, string[] Extensions)[]
        {
            (FileKind.Jpeg, ["jpg", "jpeg"]),
            (FileKind.Heic, ["heic", "heif", "hif"]),
            (FileKind.Raw, ["cr2", "cr3", "arw", "nef", "nrw", "raf", "orf", "rw2", "pef", "srw", "dng"]),
            (FileKind.Video, ["mp4", "mov", "mts", "m2ts", "avi"]),
        };

        foreach (var (kind, extensions) in groups)
        {
            foreach (var extension in extensions)
            {
                var actual = FileKinds.FromPath("a." + extension);
                Assert.True(actual == kind, $"a.{extension}: kỳ vọng {kind}, nhận {actual}");
            }
        }
    }

    [Fact]
    public void test_TC_1_1_02_extension_is_case_insensitive()
    {
        Assert.Equal(FileKind.Raw, FileKinds.FromPath("DSC0001.ARW"));
        Assert.Equal(FileKind.Heic, FileKinds.FromPath("x.Hif"));
        Assert.Equal(FileKind.Video, FileKinds.FromPath("clip.M2TS"));
        Assert.Equal(FileKind.Jpeg, FileKinds.FromPath("C:/Anh/IMG_1.JPEG"));
    }

    [Fact]
    public void test_TC_1_1_03_viewable_only_images_and_unknown_files()
    {
        foreach (var path in new[] { "a.png", "a.webp", "a.gif", "a.bmp", "a.tif", "a.tiff" })
        {
            var actual = FileKinds.FromPath(path);
            Assert.True(actual == FileKind.OtherImage, $"{path}: kỳ vọng OtherImage, nhận {actual}");
        }

        foreach (var path in new[] { "a.pdf", "a.mkv", "README" })
        {
            var actual = FileKinds.FromPath(path);
            Assert.True(actual == FileKind.Unsupported, $"{path}: kỳ vọng Unsupported, nhận {actual}");
        }
    }

    [Fact]
    public void test_TC_1_1_04_importable_kinds()
    {
        var kinds = new[]
        {
            FileKind.Jpeg, FileKind.Heic, FileKind.Raw, FileKind.Video, FileKind.OtherImage, FileKind.Unsupported,
        };
        var expected = new[] { true, true, true, true, false, false };

        for (var i = 0; i < kinds.Length; i++)
        {
            Assert.True(FileKinds.IsImportable(kinds[i]) == expected[i], $"IsImportable({kinds[i]}) phải là {expected[i]}");
        }
    }

    [Fact]
    public void test_TC_1_1_05_viewable_kinds()
    {
        var kinds = new[]
        {
            FileKind.Jpeg, FileKind.Heic, FileKind.Raw, FileKind.OtherImage, FileKind.Video, FileKind.Unsupported,
        };
        var expected = new[] { true, true, true, true, false, false };

        for (var i = 0; i < kinds.Length; i++)
        {
            Assert.True(FileKinds.IsViewable(kinds[i]) == expected[i], $"IsViewable({kinds[i]}) phải là {expected[i]}");
        }
    }
}
