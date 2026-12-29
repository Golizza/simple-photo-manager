using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using SimplePhotoManager.Tests.Library;
using SimplePhotoManager.Tests.Platform;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

/// <summary>
/// Tests of the edit store. The class shares the "AppData" collection because the data directory comes from an
/// environment variable.
/// </summary>
[Collection("AppData")]
public class EditStoreTests
{
    private const string Photo = "A.JPG";

    /// <summary>
    /// Gets the edit used by the tests: default with contrast 40 and one quarter turn.
    /// </summary>
    private static PhotoEdit E { get; } = PhotoEdit.Default with
    {
        Adjustments = AdjustmentSettings.Default with { Contrast = 40 },
        Geometry = GeometrySettings.Default with { QuarterTurns = 1 },
    };

    /// <summary>
    /// Builds the editing and common platform modules with a fake card guard and a fixed clock.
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
        services.AddCommonPlatform().AddEditingModule();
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
    /// Builds the edit store on the real file service.
    /// </summary>
    /// <param name="onCard">Maps a path to whether it is on a card; defaults to never.</param>
    /// <returns>The edit store.</returns>
    private static IEditStore Store(Func<string, bool>? onCard = null) =>
        Build(onCard, false, out _).GetRequiredService<IEditStore>();

    /// <summary>
    /// Creates the folder <c>a</c> in the temporary folder with the photo <c>A.JPG</c> of 1,000 random bytes.
    /// </summary>
    /// <param name="env">The temporary environment.</param>
    /// <returns>The folder path.</returns>
    private static string MakeFolder(AppDataEnv env)
    {
        var folder = Path.Combine(env.Temp, "a");
        Directory.CreateDirectory(folder);
        var content = new byte[1000];
        new Random(35).NextBytes(content);
        File.WriteAllBytes(Path.Combine(folder, Photo), content);
        return folder;
    }

    [Fact]
    public void test_TC_3_5_01_reopen_same_edit()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        Store().Save(Path.Combine(a, Photo), E);

        var loaded = Store().Load(Path.Combine(a, Photo));

        Assert.Equal(E, loaded);
    }

    [Fact]
    public void test_TC_3_5_02_original_untouched()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var photo = Path.Combine(a, Photo);
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo)));
        var time = File.GetLastWriteTimeUtc(photo);

        Store().Save(photo, E);

        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo))));
        Assert.Equal(time, File.GetLastWriteTimeUtc(photo));
        var file = Path.Combine(a, ".photo", "edits", "A.JPG.json");
        Assert.True(File.Exists(file), "Missing " + file);
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
    }

    [Fact]
    public void test_TC_3_5_03_folder_move()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var b = Path.Combine(env.Temp, "b");
        var store = Store();
        store.Save(Path.Combine(a, Photo), E);

        Directory.Move(a, b);

        Assert.Equal(E, store.Load(Path.Combine(b, Photo)));
    }

    [Fact]
    public void test_TC_3_5_04_no_file()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);

        var loaded = Store().Load(Path.Combine(a, "khac.jpg"));

        Assert.Equal(PhotoEdit.Default, loaded);
    }

    [Fact]
    public void test_TC_3_5_05_corrupt_file()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var photo = Path.Combine(a, Photo);
        var file = Path.Combine(a, ".photo", "edits", "A.JPG.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{ hỏng");
        var store = Store();

        var loaded = store.Load(photo);
        store.Save(photo, E);

        Assert.Equal(PhotoEdit.Default, loaded);
        var backup = file + ".hong-20261221T030000Z";
        Assert.True(File.Exists(backup), "Missing backup " + backup);
        Assert.Equal("{ hỏng", File.ReadAllText(backup));
        Assert.Equal(E, store.Load(photo));
    }

    [Fact]
    public void test_TC_3_5_06_back_to_default()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var photo = Path.Combine(a, Photo);
        var store = Store();

        store.Save(photo, E);
        store.Save(photo, PhotoEdit.Default);

        Assert.True(File.Exists(Path.Combine(a, ".photo", "edits", "A.JPG.json")));
        Assert.Equal(PhotoEdit.Default, store.Load(photo));
    }

    [Fact]
    public void test_TC_3_5_07_photo_on_card()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var store = Store(_ => true);

        var canWrite = store.CanWrite(a);
        var error = Record.Exception(() => store.Save(Path.Combine(a, Photo), E));

        Assert.False(canWrite);
        Assert.IsAssignableFrom<IOException>(error);
        Assert.False(Directory.Exists(Path.Combine(a, ".photo")));
    }

    [Fact]
    public void test_TC_3_5_08_failure_keeps_old_edit()
    {
        using var env = new AppDataEnv();
        var a = MakeFolder(env);
        var photo = Path.Combine(a, Photo);
        var provider = Build(null, true, out var wrapper);
        var store = provider.GetRequiredService<IEditStore>();
        store.Save(photo, E);
        wrapper!.FailWrites = true;

        var other = E with { Adjustments = E.Adjustments with { Contrast = 41 } };
        var error = Record.Exception(() => store.Save(photo, other));

        Assert.IsAssignableFrom<IOException>(error);
        Assert.Equal(E, store.Load(photo));
    }
}
