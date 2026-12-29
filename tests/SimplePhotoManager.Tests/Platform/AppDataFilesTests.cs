using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Platform;

/// <summary>
/// A temporary folder plus the <c>SPM_DATA_DIR</c> variable pointing at its <c>data</c> subfolder. The variable is
/// put back when the object is disposed.
/// </summary>
internal sealed class AppDataEnv : IDisposable
{
    /// <summary>The name of the environment variable that moves the data directory.</summary>
    public const string VariableName = "SPM_DATA_DIR";

    private readonly string? _oldValue;

    /// <summary>
    /// Creates the temporary folder and sets the environment variable.
    /// </summary>
    /// <param name="value">The value to set; <see langword="null"/> to remove the variable. Defaults to the <c>data</c> subfolder.</param>
    /// <param name="useDefault">Whether to use the <c>data</c> subfolder instead of <paramref name="value"/>.</param>
    public AppDataEnv(string? value = null, bool useDefault = true)
    {
        Temp = Path.Combine(Path.GetTempPath(), "spm-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Temp);
        _oldValue = Environment.GetEnvironmentVariable(VariableName);
        Environment.SetEnvironmentVariable(VariableName, useDefault ? Path.Combine(Temp, "data") : value);
    }

    /// <summary>Gets the temporary folder.</summary>
    public string Temp { get; }

    /// <summary>
    /// Builds a service provider with a fake card guard. The variable is read when the provider creates the services.
    /// </summary>
    /// <param name="onCard">Maps a path to whether it is on a card.</param>
    /// <returns>The provider.</returns>
    public static ServiceProvider Build(Func<string, bool> onCard) =>
        new ServiceCollection()
            .AddSingleton<ICardGuard>(new FakeCardGuard(onCard))
            .AddCommonPlatform()
            .BuildServiceProvider();

    /// <summary>
    /// Restores the variable and deletes the temporary folder.
    /// </summary>
    public void Dispose()
    {
        Environment.SetEnvironmentVariable(VariableName, _oldValue);
        if (Directory.Exists(Temp))
        {
            foreach (var file in Directory.EnumerateFiles(Temp, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Temp, true);
        }
    }
}

/// <summary>
/// Tests of the app data file service. The class shares a collection with <see cref="AppPathsTests"/> because both
/// change an environment variable.
/// </summary>
[Collection("AppData")]
public class AppDataFilesTests
{
    /// <summary>
    /// Gets the data file service built with a fake card guard.
    /// </summary>
    /// <param name="onCard">Maps a path to whether it is on a card; defaults to never.</param>
    /// <returns>The service.</returns>
    private static IAppDataFiles Files(Func<string, bool>? onCard = null) =>
        AppDataEnv.Build(onCard ?? (_ => false)).GetRequiredService<IAppDataFiles>();

    [Fact]
    public void test_TC_1_11_01_write_then_read()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, "data", "a.json");
        var files = Files();

        files.WriteText(path, "xin chào");

        Assert.Equal("xin chào", files.ReadText(path));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal((byte)'x', bytes[0]);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void test_TC_2_17_06_leftover_tmp_does_not_block_write()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, ".photo", "a.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path + ".tmp", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        var files = Files();

        files.WriteText(path, "abc");

        Assert.Equal("abc", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"), "The .tmp file is still there.");
    }

    [Fact]
    public void test_TC_1_11_02_replaces_old_file()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, "data", "a.json");
        var files = Files();

        files.WriteText(path, "1");
        files.WriteText(path, "2");

        Assert.Equal("2", files.ReadText(path));
    }

    [Fact]
    public void test_TC_1_11_03_failure_keeps_old_file()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, "data", "a.json");
        var files = Files();
        files.WriteText(path, "cũ");
        Directory.CreateDirectory(path + ".tmp");

        var error = Record.Exception(() => files.WriteText(path, "mới"));

        Assert.True(
            error is IOException or UnauthorizedAccessException,
            "Expected IOException or UnauthorizedAccessException but got " + (error?.GetType().Name ?? "no error"));
        Assert.Equal("cũ", files.ReadText(path));
    }

    [Fact]
    public void test_TC_1_11_04_missing_file_reads_null()
    {
        using var env = new AppDataEnv();
        var files = Files();

        Assert.Null(files.ReadText(Path.Combine(env.Temp, "data", "khong-co.json")));
    }

    [Fact]
    public void test_TC_1_11_05_outside_data_directory_rejected()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, "khac", "x.json");
        var files = Files();

        Assert.Throws<ArgumentException>(() => files.WriteText(path, "1"));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void test_TC_1_11_06_dot_dot_does_not_escape()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, "data", "..", "khac", "x.json");
        var files = Files();

        Assert.Throws<ArgumentException>(() => files.WriteText(path, "1"));
    }

    [Fact]
    public void test_TC_1_11_07_photo_folder_allowed()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, "anh", ".photo", "picks.json");
        var files = Files();

        files.WriteText(path, "1");

        Assert.True(File.Exists(path));
        Assert.Equal("1", File.ReadAllText(path));
        if (OperatingSystem.IsWindows())
        {
            var attributes = new DirectoryInfo(Path.GetDirectoryName(path)!).Attributes;
            Assert.True((attributes & FileAttributes.Hidden) != 0, "The .photo folder should be hidden.");
        }
    }

    [Fact]
    public void test_TC_1_11_08_no_write_on_card()
    {
        using var env = new AppDataEnv();
        var path = Path.Combine(env.Temp, "card", ".photo", "x.json");
        var files = Files(_ => true);

        Assert.ThrowsAny<IOException>(() => files.WriteText(path, "1"));
        Assert.False(Directory.Exists(Path.Combine(env.Temp, "card")));
    }

    [Fact]
    public void test_TC_1_11_09_can_write()
    {
        using var env = new AppDataEnv();
        var directory = Path.Combine(env.Temp, "anh");
        Directory.CreateDirectory(directory);
        var onCard = false;
        var files = Files(_ => onCard);

        var whenFree = files.CanWrite(directory);
        onCard = true;
        var whenOnCard = files.CanWrite(directory);

        Assert.True(whenFree);
        Assert.False(whenOnCard);
        Assert.Empty(Directory.GetFileSystemEntries(directory));
    }

    [Fact]
    public void test_TC_1_11_10_photo_untouched()
    {
        using var env = new AppDataEnv();
        var directory = Path.Combine(env.Temp, "anh");
        Directory.CreateDirectory(directory);
        var photo = Path.Combine(directory, "A.JPG");
        var content = new byte[1000];
        new Random(1).NextBytes(content);
        File.WriteAllBytes(photo, content);
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo)));
        var time = File.GetLastWriteTimeUtc(photo);
        var files = Files();

        files.WriteText(Path.Combine(directory, ".photo", "picks.json"), "{}");

        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo))));
        Assert.Equal(time, File.GetLastWriteTimeUtc(photo));
    }
}
