using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

public class FolderTemplateEnglishTests
{
    private const string SettingsPath = "/data/settings.json";
    private const string AllEnglish = "{camera}/{make}/{year}-{month}-{day}/{type}/{event}";
    private const string AllLegacy = "{máy}/{hãng}/{năm}-{tháng}-{ngày}/{loại}/{sự kiện}";

    /// <summary>
    /// Gets the sample values used by the path checks.
    /// </summary>
    private static TemplateValues Sample() =>
        new("Sony A7C", "Sony", new DateTime(2026, 12, 21, 10, 0, 0), FileKind.Raw, "Da Lat");

    [Fact]
    public void test_TC_5_19_01_default_writes_english_codes()
    {
        Assert.Equal("{camera}/{year}/{year}-{month}-{day}", FolderTemplate.Default.Format());
    }

    [Fact]
    public void test_TC_5_19_02_all_seven_english_codes()
    {
        Assert.True(FolderTemplate.TryParse(AllEnglish, out var t));

        Assert.Equal("Sony A7C/Sony/2026-12-21/RAW/Da Lat", FolderPathBuilder.Build(t!, Sample()));
    }

    [Fact]
    public void test_TC_5_19_03_legacy_codes_give_same_path()
    {
        Assert.True(FolderTemplate.TryParse(AllEnglish, out var english));
        Assert.True(FolderTemplate.TryParse(AllLegacy, out var legacy));

        Assert.Equal("Sony A7C/Sony/2026-12-21/RAW/Da Lat", FolderPathBuilder.Build(legacy!, Sample()));
        Assert.Equal(english!.Levels.Count, legacy!.Levels.Count);
        for (var i = 0; i < english.Levels.Count; i++)
        {
            Assert.True(
                english.Levels[i].SequenceEqual(legacy.Levels[i]),
                $"Level {i} of the legacy template differs from the English one.");
        }
    }

    [Fact]
    public void test_TC_5_19_04_legacy_read_english_written()
    {
        Assert.True(FolderTemplate.TryParse("{máy}/{năm}/{năm}-{tháng}-{ngày}", out var t));

        Assert.Equal("{camera}/{year}/{year}-{month}-{day}", t!.Format());
    }

    [Fact]
    public void test_TC_5_19_05_mixed_legacy_and_english()
    {
        Assert.True(FolderTemplate.TryParse("{camera} {năm}", out var t));

        Assert.Equal("{camera} {year}", t!.Format());
    }

    [Fact]
    public void test_TC_5_19_06_wrong_case_is_not_a_code()
    {
        Assert.True(FolderTemplate.TryParse("{Camera}/{YEAR}", out var t));

        var first = Assert.Single(t!.Levels[0]);
        Assert.Equal(TemplateTokenKind.Text, first.Kind);
        Assert.Equal("{Camera}", first.Text);
        Assert.Equal("{Camera}/{YEAR}", FolderPathBuilder.Build(t, Sample()));
    }

    [Fact]
    public void test_TC_5_19_07_missing_camera_is_unknown_camera()
    {
        Assert.Equal("Unknown camera", new CameraNames(new Dictionary<string, string>()).Resolve(null));
    }

    [Fact]
    public void test_TC_5_19_08_old_settings_read_and_saved_with_english_codes()
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] = "{ \"version\": 1, \"templates\": [\"{máy}/{sự kiện}\"] }";
        var services = new ServiceCollection().AddPresentationModule();
        services.AddSingleton<IAppDataFiles>(files);
        services.AddSingleton<IAppPaths>(new FixedAppPaths());
        services.AddSingleton(TimeProvider.System);
        var store = services.BuildServiceProvider().GetRequiredService<ISettingsStore>();

        Assert.Equal("{camera}/{event}", store.Current.Templates[0].Format());
        store.Save(store.Current);

        var saved = files.Files[SettingsPath];
        Assert.Contains("{camera}/{event}", saved);
        Assert.DoesNotContain("máy", saved);
    }

    [Fact]
    public void test_TC_5_19_09_template_editor_shows_english_labels()
    {
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(new MemoryAppDataFiles());
        services.AddSingleton<IAppPaths>(new FixedAppPaths());
        services.AddSingleton<IFileExplorer>(new RecordingFileExplorer());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(new PhotoFolderFake());
        services.AddSingleton<IImageDecoder>(new ImageDecoderFake());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new InlineDispatcher());
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddPresentationModule();
        using var provider = services.BuildServiceProvider();
        var viewModel = provider.GetRequiredService<ImportViewModel>();

        viewModel.EditTemplateCommand.Execute(null);

        Assert.NotNull(viewModel.TemplateEditor);
        Assert.Equal("{camera}", viewModel.TemplateEditor!.Levels[0].Tokens[0].Label);
        Assert.Equal("{camera}/{year}/{year}-{month}-{day}", viewModel.Templates[0]);
    }
}
