using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

public class SettingsLanguageTests
{
    private const string SettingsPath = "/data/settings.json";

    /// <summary>
    /// Builds a settings store that reads and writes through <paramref name="files"/>.
    /// </summary>
    /// <param name="files">The in-memory app data files.</param>
    /// <returns>A new <see cref="ISettingsStore"/>.</returns>
    private static ISettingsStore Create(MemoryAppDataFiles files)
    {
        var services = new ServiceCollection().AddPresentationModule();
        services.AddSingleton<IAppDataFiles>(files);
        services.AddSingleton<IAppPaths>(new FixedAppPaths());
        services.AddSingleton(TimeProvider.System);
        return services.BuildServiceProvider().GetRequiredService<ISettingsStore>();
    }

    [Fact]
    public void test_TC_1_12_07_default_is_auto()
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] = "{ \"version\": 1 }";

        Assert.Equal("auto", new AppSettings().Language);
        Assert.Equal("auto", Create(files).Current.Language);
    }

    [Fact]
    public void test_TC_1_12_08_language_is_saved_and_read_back()
    {
        var files = new MemoryAppDataFiles();
        var store = Create(files);

        store.Save(store.Current with { Language = "vi" });
        var reloaded = Create(files);

        Assert.Equal("vi", reloaded.Current.Language);
        Assert.Contains("\"language\": \"vi\"", files.Files[SettingsPath]);
    }

    [Fact]
    public void test_TC_1_12_09_wrong_type_becomes_auto()
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] = "{ \"version\": 1, \"language\": 5 }";

        var store = Create(files);

        Assert.Equal("auto", store.Current.Language);
    }

    [Fact]
    public void test_TC_1_12_10_folder_name_does_not_follow_language()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var camera = new CameraNames(new Dictionary<string, string>()).Resolve(null);

            var path = FolderPathBuilder.Build(
                FolderTemplate.Default,
                new TemplateValues(camera, "", new DateTime(2026, 12, 21, 10, 0, 0), FileKind.Jpeg, ""));

            Assert.Equal("Unknown camera/2026/2026-12-21", path);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void test_TC_5_10_07_language_box_has_english()
    {
        var store = Create(new MemoryAppDataFiles());
        using var viewModel = _NewViewModel(store);

        viewModel.LanguageIndex = 2;

        Assert.Equal("en", store.Current.Language);
        using var reopened = _NewViewModel(store);
        Assert.Equal(2, reopened.LanguageIndex);
    }

    [Fact]
    public void test_TC_5_10_08_folder_name_does_not_change_in_english()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
            var camera = new CameraNames(new Dictionary<string, string>()).Resolve(null);

            var path = FolderPathBuilder.Build(
                FolderTemplate.Default,
                new TemplateValues(camera, "", new DateTime(2026, 12, 21, 10, 0, 0), FileKind.Jpeg, ""));

            Assert.Equal("Unknown camera/2026/2026-12-21", path);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    /// <summary>
    /// Builds a settings view model over <paramref name="store"/> with do-nothing helpers.
    /// </summary>
    /// <param name="store">The settings the view model shows and saves.</param>
    /// <returns>A new <see cref="SettingsViewModel"/>.</returns>
    private static SettingsViewModel _NewViewModel(ISettingsStore store) =>
        new(store, new DialogsFake(), new _NoDefaultApps(), new InlineDispatcher(), TimeProvider.System);


    /// <summary>
    /// Default app settings that open nothing.
    /// </summary>
    private sealed class _NoDefaultApps : IDefaultAppSettings
    {
        /// <inheritdoc/>
        public void OpenSettingsPage()
        {
        }
    }
}
