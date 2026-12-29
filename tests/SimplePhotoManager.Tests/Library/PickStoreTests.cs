using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using SimplePhotoManager.Tests.Platform;
using Xunit;

namespace SimplePhotoManager.Tests.Library;

/// <summary>
/// A <see cref="TimeProvider"/> that always returns 2026-12-21 03:00:00 UTC.
/// </summary>
internal sealed class PickFixedTimeProvider : TimeProvider
{
    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => new(2026, 12, 21, 3, 0, 0, TimeSpan.Zero);
}

/// <summary>
/// An <see cref="IAppDataFiles"/> that wraps the real one, can fail every write, and counts the writes.
/// </summary>
internal sealed class PickWrappedAppDataFiles : AppDataFilesFake
{

    /// <summary>
    /// Creates the wrapper.
    /// </summary>
    /// <param name="inner">The real service.</param>
    public PickWrappedAppDataFiles(IAppDataFiles inner)
        : base(inner)
    {
    }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="CanWrite"/> answers <see langword="false"/>.
    /// </summary>
    public bool ReadOnly { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="WriteText"/> throws an <see cref="IOException"/>.
    /// </summary>
    public bool FailWrites { get; set; }

    /// <summary>
    /// Gets how many times <see cref="WriteText"/> was called.
    /// </summary>
    public int WriteCalls { get; private set; }

    /// <inheritdoc/>
    public override bool CanWrite(string directory) => !ReadOnly && Inner.CanWrite(directory);

    /// <inheritdoc/>
    public override void WriteText(string path, string content)
    {
        WriteCalls++;
        if (FailWrites)
        {
            throw new IOException("Simulated write failure.");
        }

        Inner.WriteText(path, content);
    }
}

/// <summary>
/// Tests of the pick store. The class shares the "AppData" collection because the data directory comes from an
/// environment variable.
/// </summary>
[Collection("AppData")]
public class PickStoreTests
{
    private const string Photo = "A.JPG";

    /// <summary>
    /// Builds the library and common platform modules with a fake card guard and a fixed clock.
    /// </summary>
    /// <param name="onCard">Maps a path to whether it is on a card; defaults to never.</param>
    /// <param name="wrap">Whether to replace <see cref="IAppDataFiles"/> with a wrapper around the real one.</param>
    /// <param name="wrapper">The wrapper, when <paramref name="wrap"/> is set.</param>
    /// <returns>The service provider.</returns>
    private static ServiceProvider Build(
        Func<string, bool>? onCard, bool wrap, out PickWrappedAppDataFiles? wrapper)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(onCard ?? (_ => false)));
        services.AddSingleton<TimeProvider>(new PickFixedTimeProvider());
        services.AddCommonPlatform().AddLibraryModule();
        wrapper = null;
        if (wrap)
        {
            using var first = services.BuildServiceProvider();
            wrapper = new PickWrappedAppDataFiles(first.GetRequiredService<IAppDataFiles>());
            services.AddSingleton<IAppDataFiles>(wrapper);
        }

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Builds the pick store on the real file service.
    /// </summary>
    /// <param name="onCard">Maps a path to whether it is on a card; defaults to never.</param>
    /// <returns>The pick store.</returns>
    private static IPickStore Store(Func<string, bool>? onCard = null) =>
        Build(onCard, false, out _).GetRequiredService<IPickStore>();

    /// <summary>
    /// Creates the folder <c>a</c> in the temporary folder.
    /// </summary>
    /// <param name="env">The temporary environment.</param>
    /// <returns>The folder path.</returns>
    private static string MakeFolder(AppDataEnv env)
    {
        var folder = Path.Combine(env.Temp, "a");
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public void test_TC_2_6_01_set_and_load()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var store = Store();

        store.Set(a, Photo, true);
        var picked = store.Load(a);

        Assert.Single(picked);
        Assert.Contains(Photo, picked);
        var json = File.ReadAllText(Path.Combine(a, ".photo", "picks.json"));
        using var document = JsonDocument.Parse(json);
        Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
    }

    [Fact]
    public void test_TC_2_6_02_unset()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var store = Store();

        store.Set(a, Photo, true);
        store.Set(a, Photo, false);

        Assert.Empty(store.Load(a));
    }

    [Fact]
    public void test_TC_2_6_03_case_insensitive()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var store = Store();
        store.Set(a, Photo, true);

        Assert.True(store.Load(a).Contains("a.jpg"));
    }

    [Fact]
    public void test_TC_2_6_04_survives_restart()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        Store().Set(a, Photo, true);

        var picked = Store().Load(a);

        Assert.Contains(Photo, picked);
    }

    [Fact]
    public void test_TC_2_6_05_survives_folder_move()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var b = Path.Combine(env.Temp, "b");
        var store = Store();
        store.Set(a, Photo, true);

        Directory.Move(a, b);

        Assert.Contains(Photo, store.Load(b));
    }

    [Fact]
    public void test_TC_2_6_06_card_cannot_be_marked()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var store = Store(_ => true);

        var canWrite = store.CanWrite(a);
        var error = Record.Exception(() => store.Set(a, Photo, true));

        Assert.False(canWrite);
        Assert.IsAssignableFrom<IOException>(error);
        Assert.False(Directory.Exists(Path.Combine(a, ".photo")));
    }

    [Fact]
    public void test_TC_2_6_07_read_only_folder()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var provider = Build(null, true, out var wrapper);
        wrapper!.ReadOnly = true;
        var store = provider.GetRequiredService<IPickStore>();

        var canWrite = store.CanWrite(a);
        var error = Record.Exception(() => store.Set(a, Photo, true));

        Assert.False(canWrite);
        Assert.IsAssignableFrom<IOException>(error);
        Assert.Equal(0, wrapper.WriteCalls);
    }

    [Fact]
    public void test_TC_2_6_08_corrupt_file()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var picks = Path.Combine(a, ".photo", "picks.json");
        Directory.CreateDirectory(Path.GetDirectoryName(picks)!);
        File.WriteAllText(picks, "{ hỏng");
        var store = Store();

        var loaded = store.Load(a);
        store.Set(a, Photo, true);

        Assert.Empty(loaded);
        var backup = picks + ".hong-20261221T030000Z";
        Assert.True(File.Exists(backup), "Missing backup " + backup);
        Assert.Equal("{ hỏng", File.ReadAllText(backup));
        Assert.Contains(Photo, store.Load(a));
    }

    [Fact]
    public void test_TC_2_6_09_newer_version()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var picks = Path.Combine(a, ".photo", "picks.json");
        Directory.CreateDirectory(Path.GetDirectoryName(picks)!);
        const string content = "{ \"version\": 2, \"picked\": [\"X.JPG\"] }";
        File.WriteAllText(picks, content);
        var store = Store();

        var canWrite = store.CanWrite(a);
        var error = Record.Exception(() => store.Set(a, Photo, true));

        Assert.False(canWrite);
        Assert.IsAssignableFrom<IOException>(error);
        Assert.Equal(content, File.ReadAllText(picks));
    }

    [Fact]
    public void test_TC_2_6_10_failure_keeps_old_picks()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var provider = Build(null, true, out var wrapper);
        var store = provider.GetRequiredService<IPickStore>();
        store.Set(a, Photo, true);
        wrapper!.FailWrites = true;

        var error = Record.Exception(() => store.Set(a, "B.JPG", true));

        Assert.IsAssignableFrom<IOException>(error);
        var picked = store.Load(a);
        Assert.Single(picked);
        Assert.Contains(Photo, picked);
    }

    [Fact]
    public void test_TC_2_6_11_photo_untouched()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var photo = Path.Combine(a, Photo);
        var content = new byte[1000];
        new Random(1).NextBytes(content);
        File.WriteAllBytes(photo, content);
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo)));
        var time = File.GetLastWriteTimeUtc(photo);
        var store = Store();

        store.Set(a, Photo, true);

        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo))));
        Assert.Equal(time, File.GetLastWriteTimeUtc(photo));
    }
}
