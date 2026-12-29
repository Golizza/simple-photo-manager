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
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

/// <summary>
/// An <see cref="IPhotoFolder"/> over a small in-memory tree of drives and folders.
/// </summary>
internal sealed class TreeFakePhotoFolder : PhotoFolderFake
{
    private readonly Dictionary<string, string[]> _subfolders = new();
    private readonly Dictionary<string, string[]> _photos = new();
    private readonly HashSet<string> _known = new();
    private readonly object _lock = new();
    private readonly List<string> _listed = new();
    private int _rootsCalls;

    /// <summary>
    /// Initializes the tree: drives <c>C:\</c> and <c>D:\</c>, and a sibling next to every level down to
    /// <c>C:\Photos\Sony A7C\2026\2026-12-21</c>; <c>C:\Photos\.hidden\x</c> exists but is never listed as a sub-folder.
    /// </summary>
    public TreeFakePhotoFolder()
    {
        _Add(@"C:\", [@"C:\Photos", @"C:\Misc"]);
        _Add(@"D:\", []);
        _Add(@"C:\Misc", []);
        _Add(@"C:\Photos", [@"C:\Photos\Sony A7C", @"C:\Photos\Canon"]);
        _Add(@"C:\Photos\Canon", []);
        _Add(@"C:\Photos\Sony A7C", [@"C:\Photos\Sony A7C\2026", @"C:\Photos\Sony A7C\2025"]);
        _Add(@"C:\Photos\Sony A7C\2025", []);
        _Add(@"C:\Photos\Sony A7C\2026", [@"C:\Photos\Sony A7C\2026\2026-12-21", @"C:\Photos\Sony A7C\2026\2026-12-20"]);
        _Add(@"C:\Photos\Sony A7C\2026\2026-12-20", []);
        _Add(@"C:\Photos\Sony A7C\2026\2026-12-21", []);
        _known.Add(_Key(@"C:\Photos\.hidden"));
        _known.Add(_Key(@"C:\Photos\.hidden\x"));
        _photos[_Key(@"C:\Photos\Sony A7C\2026\2026-12-21")] = ["DSC01.JPG"];
        _photos[_Key(@"C:\Photos\.hidden\x")] = ["X1.JPG"];
    }

    /// <summary>
    /// Gets or sets a gate that <see cref="ListSubfolders"/> waits on before it answers; <see langword="null"/> means no wait.
    /// </summary>
    public ManualResetEventSlim? Gate { get; set; }

    /// <summary>
    /// Gets or sets the view model to look at when the drives are read.
    /// </summary>
    public ViewingViewModel? Watched { get; set; }

    /// <summary>
    /// Gets a value indicating whether a photo was on screen at the moment the drives were first read.
    /// </summary>
    public bool? ImageShownWhenRootsRead { get; private set; }

    /// <summary>
    /// Gets how many times the drives were read.
    /// </summary>
    public int RootsCalls => Volatile.Read(ref _rootsCalls);

    /// <summary>
    /// Gets a copy of the folders passed to <see cref="ListAsync"/>, in order.
    /// </summary>
    public IReadOnlyList<string> Listed
    {
        get
        {
            lock (_lock)
            {
                return _listed.ToList();
            }
        }
    }

    /// <summary>
    /// Compares two paths the way the tree does: case-insensitive, without a trailing backslash.
    /// </summary>
    /// <param name="path">The path to normalize.</param>
    /// <returns>The comparison key.</returns>
    public static string Key(string path) => _Key(path);

    /// <inheritdoc/>
    public override Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct)
    {
        var key = _Key(directory);
        lock (_lock)
        {
            _listed.Add(directory);
        }

        if (!_known.Contains(key))
        {
            return Task.FromException<IReadOnlyList<PhotoItem>>(new DirectoryNotFoundException(directory));
        }

        var items = new List<PhotoItem>();
        if (_photos.TryGetValue(key, out var names))
        {
            foreach (var name in names)
            {
                var entry = new FileEntry(directory.TrimEnd('\\') + "\\" + name, 100, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc));
                items.Add(new PhotoItem(entry, FileKind.Jpeg, null, new DateTime(2026, 12, 21, 10, 0, 0)));
            }
        }

        return Task.FromResult<IReadOnlyList<PhotoItem>>(items);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListRoots()
    {
        if (Interlocked.Increment(ref _rootsCalls) == 1)
        {
            ImageShownWhenRootsRead = Watched?.CurrentImage is not null;
        }

        return [@"C:\", @"D:\"];
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListSubfolders(string directory)
    {
        Gate?.Wait(TimeSpan.FromSeconds(10));
        return _subfolders.TryGetValue(_Key(directory), out var list) ? list : [];
    }

    private static string _Key(string path) => path.TrimEnd('\\').ToUpperInvariant();

    private void _Add(string path, string[] children)
    {
        _subfolders[_Key(path)] = children;
        _known.Add(_Key(path));
        foreach (var child in children)
        {
            _known.Add(_Key(child));
        }
    }
}

/// <summary>
/// An <see cref="IImageDecoder"/> that always answers with a one-pixel image.
/// </summary>
internal sealed class TreeFakeDecoder : ImageDecoderFake
{
    /// <inheritdoc/>
    public override Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct) =>
        Task.FromResult(new DecodeResult(new PixelImage(1, 1, new byte[4]), DecodeError.None));
}

public class ViewingTreeExpandTests
{
    private const string SettingsPath = "/data/settings.json";
    private const string Target = @"C:\Photos\Sony A7C\2026\2026-12-21";
    private const string Photo = @"C:\Photos\Sony A7C\2026\2026-12-21\DSC01.JPG";

    /// <summary>
    /// Everything a test needs: the view model and the fakes behind it.
    /// </summary>
    private sealed class Harness
    {
        public required MemoryAppDataFiles Files { get; init; }

        public required TreeFakePhotoFolder Folder { get; init; }

        public required TreeDispatcher Dispatcher { get; init; }

        public required ISettingsStore Settings { get; init; }

        public required ServiceProvider Provider { get; init; }

        public ViewingViewModel Create()
        {
            var vm = Provider.GetRequiredService<ViewingViewModel>();
            Folder.Watched = vm;
            return vm;
        }
    }

    /// <summary>
    /// Builds the app services over the in-memory fakes; the view model is not created yet.
    /// </summary>
    /// <returns>The harness.</returns>
    private static Harness Build(string pictures = "")
    {
        var files = new MemoryAppDataFiles();
        var folder = new TreeFakePhotoFolder();
        var dispatcher = new TreeDispatcher();
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(files);
        services.AddSingleton<IAppPaths>(new FixedAppPaths { PicturesDirectory = pictures });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(folder);
        services.AddSingleton<IImageDecoder>(new TreeFakeDecoder());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(dispatcher);
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddPresentationModule();
        var provider = services.BuildServiceProvider();
        return new Harness
        {
            Files = files,
            Folder = folder,
            Dispatcher = dispatcher,
            Settings = provider.GetRequiredService<ISettingsStore>(),
            Provider = provider,
        };
    }

    /// <summary>
    /// Waits long enough for a wrong extra step to show up.
    /// </summary>
    private static Task SettleAsync() => Task.Delay(300, TestContext.Current.CancellationToken);

    /// <summary>
    /// Finds the node of a folder in the tree by walking from the drives down the loaded children.
    /// </summary>
    /// <param name="vm">The view model that owns the tree.</param>
    /// <param name="path">The full path of the folder.</param>
    /// <returns>The node, or <see langword="null"/> when it is not in the loaded tree.</returns>
    private static FolderNode? Find(ViewingViewModel vm, string path)
    {
        var key = TreeFakePhotoFolder.Key(path);
        FolderNode? Walk(IEnumerable<FolderNode> nodes)
        {
            foreach (var node in nodes.ToList())
            {
                if (!node.IsDrive && !node.IsFolder)
                {
                    continue;
                }

                if (TreeFakePhotoFolder.Key(node.Path) == key)
                {
                    return node;
                }

                if (key.StartsWith(TreeFakePhotoFolder.Key(node.Path) + "\\", StringComparison.Ordinal))
                {
                    return Walk(node.Children);
                }
            }

            return null;
        }

        return TreeDispatcher.Read(() => Walk(vm.Roots));
    }

    /// <summary>
    /// Lists every real node of the tree (without placeholders).
    /// </summary>
    /// <param name="nodes">The nodes to start from.</param>
    /// <returns>All the nodes below and including <paramref name="nodes"/>.</returns>
    private static List<FolderNode> All(IEnumerable<FolderNode> nodes)
    {
        return TreeDispatcher.Read(() =>
        {
            var result = new List<FolderNode>();
            foreach (var node in nodes.ToList())
            {
                if (!node.IsDrive && !node.IsFolder)
                {
                    continue;
                }

                result.Add(node);
                result.AddRange(All(node.Children));
            }

            return result;
        });
    }

    /// <summary>
    /// Checks that the tree is expanded from the drive down to <see cref="Target"/> and nothing else is expanded.
    /// </summary>
    /// <param name="vm">The view model that owns the tree.</param>
    private static void AssertExpandedToTarget(ViewingViewModel vm)
    {
        var expanded = new[] { @"C:\", @"C:\Photos", @"C:\Photos\Sony A7C", @"C:\Photos\Sony A7C\2026" };
        foreach (var path in expanded)
        {
            var node = Find(vm, path);
            Assert.True(node is not null, "Node missing: " + path);
            Assert.True(node.IsExpanded, "Node not expanded: " + path);
        }

        var keys = expanded.Select(TreeFakePhotoFolder.Key).ToHashSet();
        keys.Add(TreeFakePhotoFolder.Key(Target));
        foreach (var node in All(vm.Roots))
        {
            if (!keys.Contains(TreeFakePhotoFolder.Key(node.Path)))
            {
                Assert.False(node.IsExpanded, "Sibling expanded: " + node.Path);
            }
        }

        Assert.NotNull(vm.SelectedFolder);
        Assert.Equal(Target, vm.SelectedFolder?.Path);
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
    public async Task test_TC_2_9_01_open_folder_expands_tree_to_it()
    {
        var h = Build();
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        vm.OpenFolder(Target);
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");
        await SettleAsync();

        AssertExpandedToTarget(vm);
    }

    [Fact]
    public async Task test_TC_2_9_02_open_photo_expands_tree_to_its_folder()
    {
        var h = Build();
        var vm = h.Create();

        vm.OpenFolder(Photo);
        await TestWait.WaitUntilAsync(() => !vm.IsFirstPhotoPending && vm.CurrentImage is not null, "first photo shown");
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");

        Assert.Equal(Target, vm.SelectedFolder?.Path);
    }

    [Fact]
    public async Task test_TC_2_9_03_drives_are_read_after_first_photo()
    {
        var h = Build();
        var vm = h.Create();

        // The screen asks for the drives one turn before the photo is asked for; hold that turn like the real app does.
        h.Dispatcher.Hold = true;
        vm.EnsureRootsLoaded();
        vm.OpenFolder(Photo);
        h.Dispatcher.Release();
        await TestWait.WaitUntilAsync(() => h.Folder.RootsCalls > 0, "ListRoots called");
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");

        Assert.True(h.Folder.ImageShownWhenRootsRead, "The photo was not on screen when the drives were read.");
        Assert.Equal(Target, vm.SelectedFolder?.Path);
        AssertExpandedToTarget(vm);
    }

    [Fact]
    public async Task test_TC_2_9_04_path_ignores_case_and_trailing_backslash()
    {
        var h = Build();
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        vm.OpenFolder(@"c:\photos\SONY A7C\2026\2026-12-21\");
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");

        Assert.Equal(Target, vm.SelectedFolder?.Path);
    }

    [Fact]
    public async Task test_TC_2_9_05_expanding_does_not_list_photos_again()
    {
        var h = Build();
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        vm.OpenFolder(Target);
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");
        await SettleAsync();

        Assert.Single(h.Folder.Listed);
    }

    [Fact]
    public async Task test_TC_2_9_06_level_missing_from_tree_stops_at_deepest()
    {
        var h = Build();
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        vm.OpenFolder(@"C:\Photos\.hidden\x");
        await TestWait.WaitUntilAsync(() => Find(vm, @"C:\Photos")?.IsExpanded == true, "Photos expanded");
        await TestWait.WaitUntilAsync(() => vm.Rows.Count > 0, "grid shows the photos of x");
        await SettleAsync();

        Assert.True(Find(vm, @"C:\")!.IsExpanded);
        Assert.True(Find(vm, @"C:\Photos")!.IsExpanded);
        Assert.Null(vm.SelectedFolder);
        Assert.NotEmpty(vm.Rows);
    }

    [Fact]
    public async Task test_TC_2_9_07_drive_missing_from_tree_changes_nothing()
    {
        var h = Build();
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.Roots.Count == 2, "drives loaded");
        vm.OpenFolder(@"E:\Anh");
        await SettleAsync();

        Assert.Null(vm.SelectedFolder);
        foreach (var node in All(vm.Roots))
        {
            Assert.False(node.IsExpanded, "Node expanded: " + node.Path);
        }
    }

    [Fact]
    public async Task test_TC_2_9_08_opening_another_folder_cancels_the_first()
    {
        var h = Build();
        var vm = h.Create();
        const string other = @"C:\Photos\Canon";

        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.Roots.Count == 2, "drives loaded");
        h.Folder.Gate = new ManualResetEventSlim(false);
        vm.OpenFolder(Target);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        vm.OpenFolder(other);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        h.Folder.Gate.Set();
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");
        await SettleAsync();

        Assert.Equal(other, vm.SelectedFolder?.Path);
    }

    [Fact]
    public async Task test_TC_2_9_09_last_viewed_folder_is_remembered()
    {
        var h = Build();
        var vm = h.Create();

        vm.OpenFolder(Target);
        await TestWait.WaitUntilAsync(() => h.Folder.Listed.Count > 0, "photos listed");
        await TestWait.WaitUntilAsync(() => h.Settings.Current.LastViewedFolder is not null, "folder saved");
        var reloaded = NewStore(h.Files);

        Assert.Equal(Target, reloaded.Current.LastViewedFolder);
        Assert.Contains("\"lastViewedFolder\"", h.Files.Files[SettingsPath]);
    }

    [Fact]
    public async Task test_TC_2_9_10_reopening_the_app_opens_last_folder()
    {
        var h = Build();
        h.Settings.Save(h.Settings.Current with { LastViewedFolder = Target });
        var vm = h.Create();

        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");
        await TestWait.WaitUntilAsync(() => vm.Rows.Count > 0, "grid shows the photos");
        await SettleAsync();

        AssertExpandedToTarget(vm);
    }

    [Fact]
    public async Task test_TC_2_9_11_missing_last_folder_opens_pictures()
    {
        var pictures = Path.Combine(Path.GetTempPath(), "spm-2-9-11-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pictures);
        try
        {
            var h = Build(pictures);
            h.Settings.Save(h.Settings.Current with { LastViewedFolder = @"C:\Photos\Gone" });
            var vm = h.Create();

            vm.EnsureRootsLoaded();
            await TestWait.WaitUntilAsync(() => h.Folder.Listed.Contains(pictures), "Pictures listed");
            await SettleAsync();

            Assert.NotEqual(@"C:\Photos\Gone", h.Settings.Current.LastViewedFolder);
        }
        finally
        {
            Directory.Delete(pictures, true);
        }
    }

    [Fact]
    public void test_TC_2_9_12_default_and_wrong_type_are_null()
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] = "{ \"version\": 1, \"lastViewedFolder\": 5 }";

        Assert.Null(new AppSettings().LastViewedFolder);
        Assert.Null(NewStore(files).Current.LastViewedFolder);
    }

    [Fact]
    public async Task test_TC_2_9_13_open_folder_wins_over_last_viewed()
    {
        var h = Build();
        var vm = h.Create();
        const string other = @"C:\Photos\Canon";

        vm.OpenFolder(Target);
        await TestWait.WaitUntilAsync(() => h.Folder.Listed.Count > 0, "photos listed");
        h.Settings.Save(h.Settings.Current with { LastViewedFolder = other });
        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");
        await SettleAsync();

        Assert.Equal(Target, vm.SelectedFolder?.Path);
        Assert.All(h.Folder.Listed, listed => Assert.Equal(Target, listed));
    }
}
