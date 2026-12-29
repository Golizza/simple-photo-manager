using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using SimplePhotoManager.Tests.Library;
using SimplePhotoManager.Tests.Platform;
using Xunit;

namespace SimplePhotoManager.Tests.Presets;

/// <summary>
/// An <see cref="IEditStore"/> that forwards to another store but fails to save the photos with a given file name.
/// </summary>
internal sealed class FailingEditStore : EditStoreFake
{
    private readonly string _failName;

    /// <summary>
    /// Creates the wrapper.
    /// </summary>
    /// <param name="inner">The store that does the real work.</param>
    /// <param name="failName">The file name whose save throws.</param>
    public FailingEditStore(IEditStore inner, string failName)
        : base(inner)
    {
        _failName = failName;
    }

    /// <inheritdoc/>
    public override void Save(string photoPath, PhotoEdit edit)
    {
        if (Path.GetFileName(photoPath) == _failName)
        {
            throw new IOException("Simulated failure for " + _failName);
        }

        Inner.Save(photoPath, edit);
    }
}

/// <summary>
/// Tests of applying a preset to many photos. The class shares the "AppData" collection because the data directory
/// comes from an environment variable.
/// </summary>
[Collection("AppData")]
public class PresetBatchTests
{
    /// <summary>
    /// Gets the preset <c>P</c>: default settings with contrast 40.
    /// </summary>
    private static Preset P { get; } = new(
        Guid.Parse("00000000-0000-0000-0000-000000000040"),
        "P",
        AdjustmentSettings.Default with { Contrast = 40 },
        false);

    /// <summary>
    /// Builds the editing, presets and common platform modules with a fake card guard and a fixed clock.
    /// </summary>
    /// <param name="onCard">Maps a path to whether it is on a card; defaults to never.</param>
    /// <param name="failName">A file name whose edit save throws <see cref="IOException"/>, or <see langword="null"/>.</param>
    /// <returns>The service provider.</returns>
    private static ServiceProvider Build(Func<string, bool>? onCard = null, string? failName = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(onCard ?? (_ => false)));
        services.AddSingleton<TimeProvider>(new PickFixedTimeProvider());
        services.AddCommonPlatform().AddEditingModule().AddPresetsModule();
        if (failName is not null)
        {
            using var first = services.BuildServiceProvider();
            services.AddSingleton<IEditStore>(new FailingEditStore(first.GetRequiredService<IEditStore>(), failName));
        }

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Creates a file of 1,000 random bytes, creating its folder when needed.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="name">The file name.</param>
    /// <returns>The file path.</returns>
    private static string MakeFile(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var content = new byte[1000];
        new Random(43).NextBytes(content);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>
    /// Computes the SHA-256 of a file as hexadecimal text.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <returns>The hash text.</returns>
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public void test_TC_4_3_01_non_jpeg_skipped()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "a");
        var paths = new[] { "a.jpg", "b.jpeg", "c.raf", "d.heic", "e.png" }
            .Select(n => MakeFile(folder, n)).ToList();
        using var provider = Build();

        var result = provider.GetRequiredService<IPresetBatch>().Apply(paths, P, 100);

        Assert.Equal(new BatchResult(2, 3, 0), result);
    }

    [Fact]
    public void test_TC_4_3_02_strength()
    {
        using var env = new AppDataEnv();
        var a = MakeFile(Path.Combine(env.Temp, "a"), "a.jpg");
        using var provider = Build();

        provider.GetRequiredService<IPresetBatch>().Apply([a], P, 50);

        Assert.Equal(20, provider.GetRequiredService<IEditStore>().Load(a).Adjustments.Contrast);
    }

    [Fact]
    public void test_TC_4_3_03_keeps_geometry()
    {
        using var env = new AppDataEnv();
        var a = MakeFile(Path.Combine(env.Temp, "a"), "a.jpg");
        using var provider = Build();
        var store = provider.GetRequiredService<IEditStore>();
        store.Save(a, PhotoEdit.Default with
        {
            Adjustments = AdjustmentSettings.Default with { Exposure = 1 },
            Geometry = GeometrySettings.Default with { QuarterTurns = 1 },
        });

        provider.GetRequiredService<IPresetBatch>().Apply([a], P, 100);

        var edit = store.Load(a);
        Assert.Equal(1, edit.Geometry.QuarterTurns);
        Assert.Equal(0, edit.Adjustments.Exposure);
        Assert.Equal(40, edit.Adjustments.Contrast);
    }

    [Fact]
    public void test_TC_4_3_04_undo_whole_batch()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "a");
        var a = MakeFile(folder, "a.jpg");
        var b = MakeFile(folder, "b.jpg");
        using var provider = Build();
        var store = provider.GetRequiredService<IEditStore>();
        store.Save(a, PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Contrast = 5 } });
        var batch = provider.GetRequiredService<IPresetBatch>();

        batch.Apply([a, b], P, 100);
        batch.UndoLast();

        Assert.Equal(5, store.Load(a).Adjustments.Contrast);
        Assert.Equal(PhotoEdit.Default, store.Load(b));
        Assert.False(batch.CanUndo);
    }

    [Fact]
    public void test_TC_4_3_05_new_batch_replaces_old()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "a");
        var a = MakeFile(folder, "a.jpg");
        var b = MakeFile(folder, "b.jpg");
        using var provider = Build();
        var store = provider.GetRequiredService<IEditStore>();
        var batch = provider.GetRequiredService<IPresetBatch>();

        batch.Apply([a], P, 100);
        batch.Apply([b], P, 100);
        batch.UndoLast();

        Assert.Equal(PhotoEdit.Default, store.Load(b));
        Assert.Equal(40, store.Load(a).Adjustments.Contrast);
    }

    [Fact]
    public void test_TC_4_3_06_one_photo_fails()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "a");
        var a = MakeFile(folder, "a.jpg");
        var b = MakeFile(folder, "b.jpg");
        var c = MakeFile(folder, "c.jpg");
        using var provider = Build(failName: "b.jpg");

        var result = provider.GetRequiredService<IPresetBatch>().Apply([a, b, c], P, 100);

        Assert.Equal(new BatchResult(2, 0, 1), result);
        var store = provider.GetRequiredService<IEditStore>();
        Assert.Equal(40, store.Load(a).Adjustments.Contrast);
        Assert.Equal(40, store.Load(c).Adjustments.Contrast);
    }

    [Fact]
    public void test_TC_4_3_07_photo_on_card()
    {
        using var env = new AppDataEnv();
        var card = Path.Combine(env.Temp, "card");
        var a = MakeFile(card, "a.jpg");
        using var provider = Build(path => path.StartsWith(card, StringComparison.Ordinal));

        var result = provider.GetRequiredService<IPresetBatch>().Apply([a], P, 100);

        Assert.Equal(new BatchResult(0, 0, 1), result);
        Assert.False(Directory.Exists(Path.Combine(card, ".photo")), "A .photo folder was created on the card.");
    }

    [Fact]
    public void test_TC_4_3_08_originals_untouched()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "a");
        var paths = new[] { "a.jpg", "b.jpg", "c.png" }.Select(n => MakeFile(folder, n)).ToList();
        var hashes = paths.Select(Hash).ToList();
        var times = paths.Select(File.GetLastWriteTimeUtc).ToList();
        using var provider = Build();
        var batch = provider.GetRequiredService<IPresetBatch>();

        batch.Apply(paths, P, 100);
        batch.UndoLast();

        for (var i = 0; i < paths.Count; i++)
        {
            Assert.True(hashes[i] == Hash(paths[i]), "Content changed: " + paths[i]);
            Assert.True(times[i] == File.GetLastWriteTimeUtc(paths[i]), "Time changed: " + paths[i]);
        }
    }

    [Fact]
    public void test_TC_4_3_09_no_batch_yet()
    {
        using var env = new AppDataEnv();
        using var provider = Build();
        var batch = provider.GetRequiredService<IPresetBatch>();

        Assert.False(batch.CanUndo);
        var exception = Record.Exception(batch.UndoLast);

        Assert.Null(exception);
    }
}
