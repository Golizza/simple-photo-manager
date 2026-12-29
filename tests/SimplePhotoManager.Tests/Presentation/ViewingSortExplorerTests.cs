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
using SimplePhotoManager.Tests.Import;
using SimplePhotoManager.Tests.Platform;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

/// <summary>
/// An <see cref="IPhotoFolder"/> over a few in-memory folders whose photos are listed in the order that was asked for.
/// </summary>
internal sealed class SortFakePhotoFolder : PhotoFolderFake
{
    private readonly Dictionary<string, List<(string Name, DateTime TakenAt)>> _folders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes the fake with the folder that plays the only drive.
    /// </summary>
    /// <param name="root">The full path of the drive folder.</param>
    public SortFakePhotoFolder(string root) => Root = root;

    /// <summary>
    /// Gets the folder that plays the only drive.
    /// </summary>
    public string Root { get; }

    /// <summary>
    /// Adds a folder with photos.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <param name="photos">The photos of the folder, as file name and taken time.</param>
    public void AddFolder(string path, params (string Name, DateTime TakenAt)[] photos) =>
        _folders[path.TrimEnd('/', '\\')] = photos.ToList();

    /// <inheritdoc/>
    public override Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct)
    {
        if (!_folders.TryGetValue(directory.TrimEnd('/', '\\'), out var photos))
        {
            return Task.FromException<IReadOnlyList<PhotoItem>>(new DirectoryNotFoundException(directory));
        }

        var ordered = sort == PhotoSort.TakenAt
            ? photos.OrderBy(p => p.TakenAt)
            : photos.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var items = ordered
            .Select(p => new PhotoItem(
                new FileEntry(Path.Combine(directory, p.Name), 100, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc)),
                FileKind.Jpeg,
                null,
                p.TakenAt))
            .ToList();
        return Task.FromResult<IReadOnlyList<PhotoItem>>(items);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListRoots() => [Root];

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListSubfolders(string directory) =>
        string.Equals(directory.TrimEnd('/', '\\'), Root.TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase)
            ? _folders.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList()
            : [];
}

[Collection("AppData")]
public sealed class ViewingSortExplorerTests : IDisposable
{
    private const string SettingsPath = "/data/settings.json";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-2-10-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Creates the temporary folders that play the drive and the folders below it.
    /// </summary>
    public ViewingSortExplorerTests()
    {
        foreach (var name in new[] { "Pictures", "Trips", "Sorted", "Names" })
        {
            Directory.CreateDirectory(Path.Combine(_root, name));
        }
    }

    private string Pictures => Path.Combine(_root, "Pictures");

    private string Trips => Path.Combine(_root, "Trips");

    private string Sorted => Path.Combine(_root, "Sorted");

    private string Names => Path.Combine(_root, "Names");

    /// <summary>
    /// Deletes the temporary folders.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>
    /// Everything a test needs: the view model and the fakes behind it.
    /// </summary>
    private sealed class Harness
    {
        public required MemoryAppDataFiles Files { get; init; }

        public required SortFakePhotoFolder Folder { get; init; }

        public required RecordingFileExplorer Explorer { get; init; }

        public required FixedAppPaths Paths { get; init; }

        public required ISettingsStore Settings { get; init; }

        public required ServiceProvider Provider { get; init; }

        public ViewingViewModel Create() => Provider.GetRequiredService<ViewingViewModel>();
    }

    /// <summary>
    /// Builds the app services over the in-memory fakes; the view model is not created yet.
    /// </summary>
    /// <param name="pictures">The Pictures folder that the fake paths report.</param>
    /// <returns>The harness.</returns>
    private Harness Build(string? pictures = null)
    {
        var files = new MemoryAppDataFiles();
        var folder = new SortFakePhotoFolder(_root);
        var explorer = new RecordingFileExplorer();
        var paths = new FixedAppPaths { PicturesDirectory = pictures ?? Pictures };
        folder.AddFolder(Pictures, ("P1.JPG", new DateTime(2026, 12, 21, 9, 0, 0)));
        folder.AddFolder(Trips, ("T1.JPG", new DateTime(2026, 12, 21, 9, 0, 0)));
        folder.AddFolder(
            Sorted,
            ("A.JPG", new DateTime(2026, 12, 21, 10, 0, 0)),
            ("B.JPG", new DateTime(2026, 12, 21, 11, 0, 0)),
            ("C.JPG", new DateTime(2026, 12, 21, 12, 0, 0)));
        folder.AddFolder(
            Names,
            ("IMG_2.JPG", new DateTime(2026, 12, 21, 10, 0, 0)),
            ("IMG_10.JPG", new DateTime(2026, 12, 21, 11, 0, 0)),
            ("IMG_1.JPG", new DateTime(2026, 12, 21, 12, 0, 0)));
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(files);
        services.AddSingleton<IAppPaths>(paths);
        services.AddSingleton<IFileExplorer>(explorer);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(folder);
        services.AddSingleton<IImageDecoder>(new TreeFakeDecoder());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddPresentationModule();
        var provider = services.BuildServiceProvider();
        return new Harness
        {
            Files = files,
            Folder = folder,
            Explorer = explorer,
            Paths = paths,
            Settings = provider.GetRequiredService<ISettingsStore>(),
            Provider = provider,
        };
    }

    /// <summary>
    /// Waits long enough for a wrong extra step to show up.
    /// </summary>
    private static Task SettleAsync() => Task.Delay(300, TestContext.Current.CancellationToken);

    /// <summary>
    /// Lists the file names of the cells of the grid in the order they are shown.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <returns>The names without the extension.</returns>
    private static List<string> CellNames(ViewingViewModel vm) =>
        vm.Rows.SelectMany(r => r.Cells).Select(c => Path.GetFileNameWithoutExtension(c.FileName)).ToList();

    /// <summary>
    /// Opens a folder and waits until the grid shows the expected number of cells.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <param name="path">The folder to open.</param>
    /// <param name="count">How many cells the grid should have.</param>
    private static async Task OpenAsync(ViewingViewModel vm, string path, int count)
    {
        vm.OpenFolder(path);
        await TestWait.WaitUntilAsync(() => CellNames(vm).Count == count, "grid shows " + count + " cells");
    }

    /// <summary>
    /// Builds a settings store that reads the same fake data files as <paramref name="files"/>.
    /// </summary>
    /// <param name="files">The in-memory app data files.</param>
    /// <returns>A new <see cref="ISettingsStore"/>.</returns>
    private static ISettingsStore NewStore(MemoryAppDataFiles files)
    {
        var services = new ServiceCollection().AddPresentationModule();
        services.AddSingleton<IAppDataFiles>(files);
        services.AddSingleton<IAppPaths>(new FixedAppPaths());
        services.AddSingleton(TimeProvider.System);
        return services.BuildServiceProvider().GetRequiredService<ISettingsStore>();
    }

    [Fact]
    public async Task test_TC_2_10_01_first_run_opens_pictures()
    {
        var h = Build();
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");

        Assert.Equal(Pictures, vm.SelectedFolder?.Path);
        var drive = vm.Roots.First(r => r.IsDrive);
        Assert.True(drive.IsExpanded, "The drive is not expanded.");
    }

    [Fact]
    public async Task test_TC_2_10_02_last_folder_wins_over_pictures()
    {
        var h = Build();
        h.Settings.Save(h.Settings.Current with { LastViewedFolder = Trips });
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");
        await SettleAsync();

        Assert.Equal(Trips, vm.SelectedFolder?.Path);
    }

    [Fact]
    public async Task test_TC_2_10_03_missing_last_folder_opens_pictures()
    {
        var gone = Path.Combine(_root, "Gone");
        var h = Build();
        h.Settings.Save(h.Settings.Current with { LastViewedFolder = gone });
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");
        await SettleAsync();

        Assert.Equal(Pictures, vm.SelectedFolder?.Path);
        Assert.NotEqual(gone, h.Settings.Current.LastViewedFolder);
    }

    [Fact]
    public async Task test_TC_2_10_04_no_pictures_opens_nothing()
    {
        foreach (var pictures in new[] { string.Empty, Path.Combine(_root, "NoSuchPictures") })
        {
            var h = Build(pictures);
            var vm = h.Create();

            vm.EnsureRootsLoaded();
            await TestWait.WaitUntilAsync(() => vm.Roots.Count > 0, "drives loaded");
            await SettleAsync();

            Assert.Null(vm.SelectedFolder);
            Assert.Empty(vm.Rows);
        }
    }

    [Fact]
    public async Task test_TC_2_10_05_descending_by_taken_time()
    {
        var h = Build();
        var vm = h.Create();

        vm.IsSortDescending = true;
        await OpenAsync(vm, Sorted, 3);

        Assert.Equal(new[] { "C", "B", "A" }, CellNames(vm));
    }

    [Fact]
    public async Task test_TC_2_10_06_descending_by_name()
    {
        var h = Build();
        var vm = h.Create();

        vm.SortIndex = 1;
        vm.IsSortDescending = true;
        await OpenAsync(vm, Names, 3);

        Assert.Equal(new[] { "IMG_2", "IMG_10", "IMG_1" }.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Reverse(), CellNames(vm));
    }

    [Fact]
    public void test_TC_2_10_07_sort_kind_and_direction_are_remembered()
    {
        var h = Build();
        var vm = h.Create();

        vm.SortIndex = 1;
        vm.IsSortDescending = true;
        var reloaded = NewStore(h.Files);
        var again = h.Provider.GetRequiredService<ViewingViewModel>();

        Assert.Equal(PhotoSort.Name, reloaded.Current.ViewSort);
        Assert.True(reloaded.Current.ViewSortDescending);
        Assert.Contains("\"viewSort\"", h.Files.Files[SettingsPath]);
        Assert.Equal(1, again.SortIndex);
        Assert.True(again.IsSortDescending);
    }

    [Fact]
    public void test_TC_2_10_08_sort_settings_default_and_wrong_type()
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] = "{ \"version\": 1, \"viewSort\": 5, \"viewSortDescending\": \"x\" }";

        var defaults = new AppSettings();
        var wrong = NewStore(files).Current;

        Assert.Equal(PhotoSort.TakenAt, defaults.ViewSort);
        Assert.False(defaults.ViewSortDescending);
        Assert.Equal(PhotoSort.TakenAt, wrong.ViewSort);
        Assert.False(wrong.ViewSortDescending);
    }

    [Fact]
    public async Task test_TC_2_10_09_toggle_direction_keeps_the_photo_on_screen()
    {
        var h = Build();
        var vm = h.Create();
        await OpenAsync(vm, Sorted, 3);
        var first = vm.Rows.SelectMany(r => r.Cells).First();
        vm.OpenPhoto(first);
        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "photo shown");
        Assert.Contains("1 / 3", vm.PositionText);

        vm.ToggleSortDirectionCommand.Execute(null);
        await TestWait.WaitUntilAsync(() => vm.PositionText.Contains("3 / 3"), "position 3 / 3");

        Assert.Equal(first.Path, vm.CurrentCell?.Path);
        Assert.True(vm.PreviousCommand.CanExecute(null));
        vm.PreviousCommand.Execute(null);
        await TestWait.WaitUntilAsync(() => vm.PositionText.Contains("2 / 3"), "position 2 / 3");
        Assert.Equal(Path.Combine(Sorted, "B.JPG"), vm.CurrentCell?.Path);
    }

    [Fact]
    public async Task test_TC_2_10_10_open_folder_in_explorer()
    {
        var h = Build();
        var vm = h.Create();
        await OpenAsync(vm, Sorted, 3);

        vm.OpenInExplorerCommand.Execute(null);

        Assert.Equal(new[] { Sorted }, h.Explorer.Shown.Select(p => p.TrimEnd('/', '\\')));
    }

    [Fact]
    public async Task test_TC_2_10_11_open_photo_in_explorer_selects_it()
    {
        var h = Build();
        var vm = h.Create();
        await OpenAsync(vm, Sorted, 3);
        var cell = vm.Rows.SelectMany(r => r.Cells).First();
        vm.OpenPhoto(cell);
        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "photo shown");

        vm.OpenInExplorerCommand.Execute(null);

        Assert.Equal(new[] { cell.Path }, h.Explorer.Shown);
    }

    [Fact]
    public void test_TC_2_10_12_no_folder_disables_the_button()
    {
        var h = Build();
        var vm = h.Create();

        Assert.False(vm.OpenInExplorerCommand.CanExecute(null));
    }

    [Fact]
    public async Task test_TC_2_10_13_explorer_failure_shows_a_message()
    {
        var h = Build();
        h.Explorer.Result = false;
        var vm = h.Create();
        await OpenAsync(vm, Sorted, 3);

        vm.OpenInExplorerCommand.Execute(null);

        Assert.Equal(Strings.Viewing_OpenInExplorerFailed, vm.StatusMessage);
    }

    [Fact]
    public void test_TC_2_10_14_common_platform_defaults()
    {
        using var env = new AppDataEnv();
        var provider = AppDataEnv.Build(_ => false);

        var explorer = provider.GetRequiredService<IFileExplorer>();
        var paths = provider.GetRequiredService<IAppPaths>();

        Assert.False(explorer.Show("x"));
        Assert.NotNull(paths.PicturesDirectory);
    }
}
