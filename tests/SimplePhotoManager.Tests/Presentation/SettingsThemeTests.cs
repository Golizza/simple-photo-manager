using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

public class SettingsThemeTests
{
    private const string SettingsPath = "/data/settings.json";

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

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
    public void test_TC_5_12_01_default_is_unset()
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] = "{ \"version\": 1 }";

        Assert.Null(new AppSettings().Theme);
        Assert.Null(Create(files).Current.Theme);
    }

    [Fact]
    public void test_TC_5_12_02_theme_is_saved_and_read_back()
    {
        var files = new MemoryAppDataFiles();
        var store = Create(files);

        store.Save(store.Current with { Theme = "windows11-dark" });
        var reloaded = Create(files);

        Assert.Equal("windows11-dark", reloaded.Current.Theme);
        Assert.Contains("\"theme\": \"windows11-dark\"", files.Files[SettingsPath]);
    }

    [Theory]
    [InlineData("\"blue\"")]
    [InlineData("3")]
    public void test_TC_5_12_03_wrong_value_becomes_null(string json)
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] = "{ \"version\": 1, \"theme\": " + json + " }";

        var store = Create(files);

        Assert.Null(store.Current.Theme);
    }

    [Fact]
    public void test_TC_5_12_04_box_saves_theme()
    {
        var expected = new[] { "default-light", "default-dark", "windows11-light", "windows11-dark" };
        var store = Create(new MemoryAppDataFiles());
        using var viewModel = _NewViewModel(store);

        for (var index = 0; index < expected.Length; index++)
        {
            viewModel.ThemeIndex = index;

            Assert.Equal(expected[index], store.Current.Theme);
        }
    }

    [Fact]
    public void test_TC_5_12_05_unset_theme_leaves_box_empty()
    {
        var store = Create(new MemoryAppDataFiles());
        Assert.Null(store.Current.Theme);

        using var viewModel = _NewViewModel(store);

        Assert.Equal(-1, viewModel.ThemeIndex);
    }

    [Fact]
    public void test_TC_5_12_06_box_shows_saved_theme()
    {
        var store = Create(new MemoryAppDataFiles());
        store.Save(store.Current with { Theme = "windows11-light" });

        using var viewModel = _NewViewModel(store);

        Assert.Equal(2, viewModel.ThemeIndex);
    }

    [Fact]
    public void test_TC_5_12_07_both_palettes_have_same_keys()
    {
        var stitch = _ReadPalette("StitchColors.axaml");
        var windows11 = _ReadPalette("Windows11Colors.axaml");

        foreach (var variant in new[] { "Light", "Dark" })
        {
            Assert.Equal(36, stitch[variant].Count(pair => pair.Value.IsColor));
            Assert.Equal(36, windows11[variant].Count(pair => pair.Value.IsColor));
            Assert.Equal(
                stitch[variant].Keys.OrderBy(key => key, StringComparer.Ordinal),
                windows11[variant].Keys.OrderBy(key => key, StringComparer.Ordinal));
        }

        Assert.Equal(
            stitch["Light"].Keys.OrderBy(key => key, StringComparer.Ordinal),
            stitch["Dark"].Keys.OrderBy(key => key, StringComparer.Ordinal));
        Assert.Equal(
            windows11["Light"].Keys.OrderBy(key => key, StringComparer.Ordinal),
            windows11["Dark"].Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public void test_TC_5_12_08_windows11_colors_match_table()
    {
        var palette = _ReadPalette("Windows11Colors.axaml");

        Assert.Equal("#0078D4", palette["Light"]["Spm.PrimaryContainer"].Text);
        Assert.Equal("#0078D4", palette["Dark"]["Spm.PrimaryContainer"].Text);
        Assert.Equal("#005FAA", palette["Light"]["Spm.Primary"].Text);
        Assert.Equal("#A3C9FF", palette["Dark"]["Spm.Primary"].Text);
        Assert.Equal("#F0EDED", palette["Light"]["Spm.SurfaceContainer"].Text);
        Assert.Equal("#202020", palette["Dark"]["Spm.SurfaceContainer"].Text);
    }

    /// <summary>
    /// Finds the repository root by walking up from the test output folder.
    /// </summary>
    /// <returns>The folder that contains <c>src/SimplePhotoManager.App</c>.</returns>
    /// <exception cref="InvalidOperationException">No parent folder contains the source folder.</exception>
    private static string _FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "SimplePhotoManager.App")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    /// <summary>
    /// Reads one color file of the app and lists the entries of its <c>Light</c> and <c>Dark</c> dictionaries.
    /// </summary>
    /// <param name="fileName">The file name inside <c>src/SimplePhotoManager.App/Themes</c>.</param>
    /// <returns>For each variant name, the entries by <c>x:Key</c>, with their text and whether they are a color.</returns>
    private static Dictionary<string, Dictionary<string, (string Text, bool IsColor)>> _ReadPalette(string fileName)
    {
        var path = Path.Combine(_FindRepoRoot(), "src", "SimplePhotoManager.App", "Themes", fileName);
        var document = XDocument.Load(path);
        var result = new Dictionary<string, Dictionary<string, (string Text, bool IsColor)>>();

        foreach (var variant in document.Descendants().Where(
                     element => element.Name.LocalName == "ResourceDictionary"
                                && element.Attribute(Xaml + "Key") is { Value: "Light" or "Dark" }))
        {
            var entries = new Dictionary<string, (string Text, bool IsColor)>();
            foreach (var child in variant.Elements())
            {
                var key = child.Attribute(Xaml + "Key")?.Value;
                if (key is not null)
                {
                    entries[key] = (child.Value.Trim(), child.Name.LocalName == "Color");
                }
            }

            result[variant.Attribute(Xaml + "Key")!.Value] = entries;
        }

        return result;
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
