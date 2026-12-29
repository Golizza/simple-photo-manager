using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Platform;

public class ReadOnlyFilesTests
{
    [Fact]
    public void test_TC_1_5_21_enumerate_lists_files_with_size_and_time()
    {
        var temp = Path.Combine(Path.GetTempPath(), "spm-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(temp, "r");
            Directory.CreateDirectory(Path.Combine(dir, "sub"));
            var a = Path.Combine(dir, "a.jpg");
            var written = new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);
            File.WriteAllBytes(a, new byte[5]);
            File.SetLastWriteTimeUtc(a, written);
            File.WriteAllBytes(Path.Combine(dir, "sub", "b.raf"), new byte[7]);
            var files = new ServiceCollection()
                .AddSingleton<ICardGuard>(new FakeCardGuard(_ => false))
                .AddCommonPlatform()
                .BuildServiceProvider()
                .GetRequiredService<IReadOnlyFiles>();

            var recursive = files.Enumerate(dir, true).OrderBy(e => e.Length).ToList();
            var flat = files.Enumerate(dir, false).ToList();

            Assert.Equal(2, recursive.Count);
            Assert.Equal(5, recursive[0].Length);
            Assert.Equal(7, recursive[1].Length);
            Assert.Equal("a.jpg", Path.GetFileName(recursive[0].Path));
            Assert.Equal(written, recursive[0].LastWriteTimeUtc);
            var only = Assert.Single(flat);
            Assert.Equal("a.jpg", Path.GetFileName(only.Path));
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }
}
