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
/// Tests of the preset catalog. The class shares the "AppData" collection because the data directory comes from an
/// environment variable.
/// </summary>
[Collection("AppData")]
public class PresetCatalogTests
{
    /// <summary>
    /// Gets the settings used by the tests: default with contrast 40.
    /// </summary>
    private static AdjustmentSettings S40 { get; } = AdjustmentSettings.Default with { Contrast = 40 };

    /// <summary>
    /// Builds the editing, presets and common platform modules with a fake card guard and a fixed clock.
    /// </summary>
    /// <param name="wrap">Whether to replace <see cref="IAppDataFiles"/> with a wrapper around the real one.</param>
    /// <param name="wrapper">The wrapper, when <paramref name="wrap"/> is set.</param>
    /// <returns>The service provider.</returns>
    private static ServiceProvider Build(bool wrap, out PickWrappedAppDataFiles? wrapper)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(_ => false));
        services.AddSingleton<TimeProvider>(new PickFixedTimeProvider());
        services.AddCommonPlatform().AddEditingModule().AddPresetsModule();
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
    /// Builds a fresh catalog on the real file service, as after reopening the app.
    /// </summary>
    /// <returns>The catalog.</returns>
    private static IPresetCatalog Catalog() => Build(false, out _).GetRequiredService<IPresetCatalog>();

    /// <summary>
    /// Builds the settings from the ten values in the order of the requirement table.
    /// </summary>
    /// <param name="v">Exposure, contrast, highlights, shadows, warmth, tint, saturation, fade, vignette, grain.</param>
    /// <returns>The settings.</returns>
    private static AdjustmentSettings Ten(double[] v) => new()
    {
        Exposure = v[0],
        Contrast = (int)v[1],
        Highlights = (int)v[2],
        Shadows = (int)v[3],
        Warmth = (int)v[4],
        Tint = (int)v[5],
        Saturation = (int)v[6],
        Fade = (int)v[7],
        Vignette = (int)v[8],
        Grain = (int)v[9],
    };

    /// <summary>
    /// Finds a preset by name.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <param name="name">The exact name.</param>
    /// <returns>The preset, or <see langword="null"/> when none has the name.</returns>
    private static Preset? Find(IPresetCatalog catalog, string name) =>
        catalog.All.FirstOrDefault(p => p.Name == name);

    /// <summary>
    /// Creates a preset and returns it.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <param name="name">The name.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The new preset.</returns>
    private static Preset CreateAndFind(IPresetCatalog catalog, string name, AdjustmentSettings settings)
    {
        Assert.Equal(PresetError.None, catalog.Create(name, settings));
        var found = Find(catalog, name.Trim());
        Assert.NotNull(found);
        return found;
    }

    [Fact]
    public void test_TC_4_1_06_four_builtin_presets()
    {
        using var env = new AppDataEnv();

        var all = Catalog().All;

        Assert.Equal(4, all.Count);
        Assert.All(all, p => Assert.True(p.BuiltIn, p.Name + " is not built in"));
        Assert.Equal(new[] { "Trong", "Chiều ấm", "Phai", "Đen trắng" }, all.Select(p => p.Name).ToArray());
        Assert.Equal(
            Ten([0.20, 10, -15, 20, 0, 0, 10, 0, 0, 0]),
            all.Single(p => p.Name == "Trong").Settings);
    }

    [Fact]
    public void test_TC_4_1_07_other_builtin_values()
    {
        using var env = new AppDataEnv();
        var catalog = Catalog();

        Assert.Equal(
            Ten([0.10, 5, -20, 10, 25, 5, 5, 10, 10, 0]),
            Find(catalog, "Chiều ấm")?.Settings);
        Assert.Equal(
            Ten([0, -15, -10, 15, 5, 0, -15, 35, 0, 15]),
            Find(catalog, "Phai")?.Settings);
        Assert.Equal(
            Ten([0, 20, -10, 5, 0, 0, -100, 0, 15, 20]),
            Find(catalog, "Đen trắng")?.Settings);
    }

    [Fact]
    public void test_TC_4_1_08_create_survives_reopen()
    {
        using var env = new AppDataEnv();

        var result = Catalog().Create(" Đà Lạt ", S40);
        var reopened = Catalog();

        Assert.Equal(PresetError.None, result);
        var preset = Find(reopened, "Đà Lạt");
        Assert.NotNull(preset);
        Assert.Equal(40, preset.Settings.Contrast);
    }

    [Fact]
    public void test_TC_4_1_09_duplicate_name()
    {
        using var env = new AppDataEnv();
        var catalog = Catalog();

        var first = catalog.Create("Đà Lạt", S40);
        var sameLower = catalog.Create("đà lạt", S40);
        var builtIn = catalog.Create("TRONG", S40);

        Assert.Equal(PresetError.None, first);
        Assert.Equal(PresetError.DuplicateName, sameLower);
        Assert.Equal(PresetError.DuplicateName, builtIn);
    }

    [Fact]
    public void test_TC_4_1_10_name_length()
    {
        using var env = new AppDataEnv();
        var catalog = Catalog();

        var empty = catalog.Create("   ", S40);
        var ok = catalog.Create(new string('a', 40), S40);
        var tooLong = catalog.Create(new string('b', 41), S40);

        Assert.Equal(PresetError.EmptyName, empty);
        Assert.Equal(PresetError.None, ok);
        Assert.Equal(PresetError.NameTooLong, tooLong);
    }

    [Fact]
    public void test_TC_4_1_11_rename_update()
    {
        using var env = new AppDataEnv();
        var catalog = Catalog();
        var id = CreateAndFind(catalog, "A", AdjustmentSettings.Default).Id;

        var renamed = catalog.Rename(id, "B");
        var updated = catalog.Update(id, S40);

        Assert.Equal(PresetError.None, renamed);
        Assert.Equal(PresetError.None, updated);
        Assert.Null(Find(catalog, "A"));
        var preset = catalog.All.Single(p => p.Id == id);
        Assert.Equal("B", preset.Name);
        Assert.Equal(S40, preset.Settings);
        Assert.False(preset.BuiltIn);
    }

    [Fact]
    public void test_TC_4_1_12_unknown_or_builtin_id()
    {
        using var env = new AppDataEnv();
        var catalog = Catalog();
        var trongId = Find(catalog, "Trong")!.Id;

        var unknown = catalog.Delete(Guid.NewGuid());
        var builtIn = catalog.Delete(trongId);

        Assert.Equal(PresetError.NotFound, unknown);
        Assert.Equal(PresetError.NotFound, builtIn);
    }

    [Fact]
    public void test_TC_4_1_13_geometry_untouched()
    {
        using var env = new AppDataEnv();
        var preset = Find(Catalog(), "Trong")!;
        var edit = PhotoEdit.Default with { Geometry = GeometrySettings.Default with { QuarterTurns = 1 } };

        var applied = edit with { Adjustments = PresetScaling.Scale(preset.Settings, 100) };

        Assert.Equal(edit.Geometry, applied.Geometry);
    }

    [Fact]
    public void test_TC_4_1_14_delete_keeps_applied_photo()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "a");
        Directory.CreateDirectory(folder);
        var photo = Path.Combine(folder, "A.JPG");
        File.WriteAllBytes(photo, new byte[100]);
        var provider = Build(false, out _);
        var catalog = provider.GetRequiredService<IPresetCatalog>();
        var store = provider.GetRequiredService<IEditStore>();
        var preset = CreateAndFind(catalog, "Đà Lạt", S40);
        store.Save(photo, PhotoEdit.Default with { Adjustments = PresetScaling.Scale(preset.Settings, 100) });

        var deleted = catalog.Delete(preset.Id);
        var loaded = store.Load(photo);

        Assert.Equal(PresetError.None, deleted);
        Assert.Equal(40, loaded.Adjustments.Contrast);
    }

    [Fact]
    public void test_TC_4_1_15_export_then_import()
    {
        using var env = new AppDataEnv();
        var catalog = Catalog();
        var original = CreateAndFind(catalog, "Đà Lạt", S40);

        var json = catalog.ExportJson([original.Id]);
        var result = catalog.ImportJson(json);

        Assert.Equal(PresetError.None, result);
        var copy = Find(catalog, "Đà Lạt (2)");
        Assert.NotNull(copy);
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Equal(original.Settings, copy.Settings);
    }

    [Fact]
    public void test_TC_4_1_16_broken_import_file()
    {
        using var env = new AppDataEnv();
        var catalog = Catalog();
        CreateAndFind(catalog, "Đà Lạt", S40);
        var before = catalog.All.ToArray();

        var result = catalog.ImportJson("{ hỏng");

        Assert.Equal(PresetError.InvalidFile, result);
        Assert.Equal(before, catalog.All.ToArray());
    }

    [Fact]
    public void test_TC_4_1_17_write_failure()
    {
        using var env = new AppDataEnv();
        var provider = Build(true, out var wrapper);
        var catalog = provider.GetRequiredService<IPresetCatalog>();
        Assert.Equal(PresetError.None, catalog.Create("Cũ", S40));
        wrapper!.FailWrites = true;

        var error = Record.Exception(() => catalog.Create("Mới", S40));

        Assert.IsAssignableFrom<IOException>(error);
        var reopened = Catalog();
        Assert.NotNull(Find(reopened, "Cũ"));
        Assert.Null(Find(reopened, "Mới"));
    }
}
