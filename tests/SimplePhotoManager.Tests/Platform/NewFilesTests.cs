using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Platform;

public class NewFilesTests
{
    private static INewFiles Create(bool onCard) =>
        new ServiceCollection()
            .AddSingleton<ICardGuard>(new FakeCardGuard(_ => onCard))
            .AddCommonPlatform()
            .BuildServiceProvider()
            .GetRequiredService<INewFiles>();

    private static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "spm-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void test_TC_1_5_17_commit_never_overwrites()
    {
        var temp = NewTempDir();
        try
        {
            var dir = Path.Combine(temp, "x");
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir, "B.JPG");
            File.WriteAllBytes(target, RunnerEnv.Bytes(17));
            var files = Create(false);

            using (var stream = files.CreatePart(target))
            {
                stream.Write(new byte[10]);
            }

            Assert.ThrowsAny<IOException>(() => files.CommitPart(target, null));
            Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(17)), RunnerEnv.Sha(target));
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }

    [Fact]
    public void test_TC_1_5_18_create_part_twice_fails()
    {
        var temp = NewTempDir();
        try
        {
            var target = Path.Combine(temp, "x", "P.JPG");
            var files = Create(false);

            files.CreatePart(target).Dispose();

            Assert.ThrowsAny<IOException>(() => files.CreatePart(target));
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }

    [Fact]
    public void test_TC_1_5_19_discard_removes_only_the_part_file()
    {
        var temp = NewTempDir();
        try
        {
            var dir = Path.Combine(temp, "x");
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir, "C.JPG");
            File.WriteAllBytes(target, RunnerEnv.Bytes(19));
            File.WriteAllBytes(target + ".spm-part", RunnerEnv.Bytes(20));
            var files = Create(false);

            files.DiscardPart(target);
            files.DiscardPart(target);

            Assert.True(File.Exists(target));
            Assert.False(File.Exists(target + ".spm-part"));
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }

    [Fact]
    public void test_TC_1_5_20_nothing_is_written_on_a_card()
    {
        var temp = NewTempDir();
        try
        {
            var cardDir = Path.Combine(temp, "card");
            var files = Create(true);

            Assert.ThrowsAny<IOException>(() => files.CreatePart(Path.Combine(cardDir, "D.JPG")));
            Assert.False(Directory.Exists(cardDir));
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }

    [Fact]
    public void test_TC_1_6_22_free_space_of_a_missing_folder()
    {
        var temp = NewTempDir();
        try
        {
            var files = Create(false);

            var free = files.GetFreeBytes(Path.Combine(temp, "chua", "co"));

            Assert.True(free > 0, $"Free bytes was {free}.");
            Assert.False(Directory.Exists(Path.Combine(temp, "chua")));
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }
}
