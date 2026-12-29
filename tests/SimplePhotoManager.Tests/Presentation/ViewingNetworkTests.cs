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
/// An <see cref="IPhotoFolder"/> with two local drives and one network share, that records what is read and can
/// refuse access to the share.
/// </summary>
internal sealed class NetFakePhotoFolder : PhotoFolderFake
{
    private readonly object _lock = new();
    private readonly List<string> _listed = new();
    private readonly List<string> _subfolders = new();

    /// <summary>
    /// Gets or sets a value indicating whether reading the network share throws <see cref="UnauthorizedAccessException"/>.
    /// </summary>
    public bool Deny { get; set; }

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
    /// Gets a copy of the folders passed to <see cref="ListSubfolders"/>, in order.
    /// </summary>
    public IReadOnlyList<string> SubfoldersListed
    {
        get
        {
            lock (_lock)
            {
                return _subfolders.ToList();
            }
        }
    }

    /// <inheritdoc/>
    public override Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct)
    {
        lock (_lock)
        {
            _listed.Add(directory);
        }

        if (Deny && directory.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return Task.FromException<IReadOnlyList<PhotoItem>>(new UnauthorizedAccessException(directory));
        }

        var entry = new FileEntry(directory.TrimEnd('\\') + "\\NAS01.JPG", 100, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc));
        var item = new PhotoItem(entry, FileKind.Jpeg, null, new DateTime(2026, 12, 21, 10, 0, 0));
        return Task.FromResult<IReadOnlyList<PhotoItem>>([item]);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListRoots() => [@"C:\", @"D:\"];

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListSubfolders(string directory)
    {
        lock (_lock)
        {
            _subfolders.Add(directory);
        }

        if (Deny && directory.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException(directory);
        }

        return [];
    }
}

/// <summary>
/// An <see cref="IReadOnlyFiles"/> whose answers to <see cref="CanReach"/> can be switched, and that counts the calls.
/// </summary>
internal sealed class NetFakeFiles : ReadOnlyFilesFake
{
    private int _reachCalls;

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="CanReach"/> answers <see langword="true"/>.
    /// </summary>
    public bool Reachable { get; set; } = true;

    /// <summary>
    /// Gets how many times <see cref="CanReach"/> was called.
    /// </summary>
    public int ReachCalls => Volatile.Read(ref _reachCalls);

    /// <inheritdoc/>
    public override bool FileExists(string path) => false;

    /// <inheritdoc/>
    public override bool DirectoryExists(string path) => true;

    /// <inheritdoc/>
    public override IEnumerable<FileEntry> Enumerate(string directory, bool recursive) => [];

    /// <inheritdoc/>
    public override IEnumerable<string> EnumerateDirectories(string directory) => [];

    /// <inheritdoc/>
    public override IReadOnlyList<string> GetRoots() => [@"C:\", @"D:\"];

    /// <inheritdoc/>
    public override string GetVolumeLabel(string root) => string.Empty;

    /// <inheritdoc/>
    public override bool IsNetworkPath(string path) => path.StartsWith(@"\\", StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool CanReach(string path, TimeSpan timeout)
    {
        Interlocked.Increment(ref _reachCalls);
        return Reachable;
    }

    /// <inheritdoc/>
    public override Stream OpenRead(string path) => throw new FileNotFoundException(path);
}

/// <summary>
/// An <see cref="IDialogs"/> whose input box answers with a set text and that counts the confirmations asked.
/// </summary>
internal sealed class NetFakeDialogs : DialogsFake
{
    private int _confirms;

    /// <summary>
    /// Gets or sets what the input box returns; <see langword="null"/> means the user cancelled.
    /// </summary>
    public string? Answer { get; set; }

    /// <summary>
    /// Gets how many confirmations were asked.
    /// </summary>
    public int Confirms => Volatile.Read(ref _confirms);

    /// <inheritdoc/>
    public override Task<bool> ConfirmAsync(string title, string message, string confirmLabel)
    {
        Interlocked.Increment(ref _confirms);
        return Task.FromResult(false);
    }

    /// <inheritdoc/>
    public override Task<string?> PromptAsync(string title, string message, string placeholder, string confirmLabel) =>
        Task.FromResult(Answer);
}

public class ViewingNetworkTests
{
    private const string SettingsPath = "/data/settings.json";
    private const string Nas = @"\\nas\photos";

    /// <summary>
    /// Everything a test needs: the view model and the fakes behind it.
    /// </summary>
    private sealed class Harness
    {
        public required MemoryAppDataFiles AppData { get; init; }

        public required NetFakePhotoFolder Folder { get; init; }

        public required NetFakeFiles Files { get; init; }

        public required NetFakeDialogs Dialogs { get; init; }

        public required RecordingFileExplorer Explorer { get; init; }

        public required ISettingsStore Settings { get; init; }

        public required ServiceProvider Provider { get; init; }
    }

    /// <summary>
    /// Builds the app services over the in-memory fakes.
    /// </summary>
    /// <returns>The harness.</returns>
    private static Harness Build()
    {
        var appData = new MemoryAppDataFiles();
        var folder = new NetFakePhotoFolder();
        var files = new NetFakeFiles();
        var dialogs = new NetFakeDialogs();
        var explorer = new RecordingFileExplorer();
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(appData);
        services.AddSingleton<IAppPaths>(new FixedAppPaths());
        services.AddSingleton<IReadOnlyFiles>(files);
        services.AddSingleton<IFileExplorer>(explorer);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(folder);
        services.AddSingleton<IImageDecoder>(new TreeFakeDecoder());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(dialogs);
        services.AddPresentationModule();
        var provider = services.BuildServiceProvider();
        return new Harness
        {
            AppData = appData,
            Folder = folder,
            Files = files,
            Dialogs = dialogs,
            Explorer = explorer,
            Settings = provider.GetRequiredService<ISettingsStore>(),
            Provider = provider,
        };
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

    /// <summary>
    /// Waits long enough for a wrong extra step to show up.
    /// </summary>
    private static Task SettleAsync() => Task.Delay(300, TestContext.Current.CancellationToken);

    /// <summary>
    /// Saves the network locations, creates the view model and waits until the tree holds the network share.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <returns>The view model, with the tree loaded.</returns>
    private static async Task<ViewingViewModel> LoadTreeAsync(Harness h)
    {
        h.Settings.Save(h.Settings.Current with { NetworkLocations = [Nas] });
        var vm = h.Provider.GetRequiredService<ViewingViewModel>();
        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.Roots.Any(node => node.IsNetworkLocation), "network root in the tree");
        return vm;
    }

    /// <summary>
    /// Finds the root of the tree with a path, ignoring case.
    /// </summary>
    /// <param name="vm">The view model that owns the tree.</param>
    /// <param name="path">The path of the root.</param>
    /// <returns>The node, or <see langword="null"/> when there is none.</returns>
    private static FolderNode? Root(ViewingViewModel vm, string path) =>
        TreeDispatcher.Read(() =>
            vm.Roots.ToList().FirstOrDefault(node => string.Equals(node.Path, path, StringComparison.OrdinalIgnoreCase)));

    [Fact]
    public void test_TC_2_16_01_default_and_round_trip()
    {
        var h = Build();

        Assert.Empty(new AppSettings().NetworkLocations);
        h.Settings.Save(h.Settings.Current with { NetworkLocations = [Nas] });
        var reloaded = NewStore(h.AppData);

        Assert.Single(reloaded.Current.NetworkLocations);
        Assert.Equal(Nas, reloaded.Current.NetworkLocations[0]);
        Assert.Contains("\"networkLocations\"", h.AppData.Files[SettingsPath]);
    }

    [Fact]
    public void test_TC_2_16_02_wrong_and_duplicate_entries_are_dropped()
    {
        var files = new MemoryAppDataFiles();
        files.Files[SettingsPath] =
            "{ \"version\": 1, \"networkLocations\": [\"\\\\\\\\nas\\\\photos\", \"\\\\\\\\NAS\\\\Photos\", \"C:\\\\x\", 5] }";

        var locations = NewStore(files).Current.NetworkLocations;

        Assert.Single(locations);
        Assert.Equal(Nas, locations[0]);
    }

    [Fact]
    public async Task test_TC_2_16_03_network_root_comes_after_the_drives()
    {
        var h = Build();

        var vm = await LoadTreeAsync(h);

        Assert.Equal(3, vm.Roots.Count);
        var last = vm.Roots[^1];
        Assert.Equal("photos (nas)", last.Name);
        Assert.Equal(Nas, last.Path);
        Assert.True(last.IsNetwork, "The share is not marked as a network location.");
        Assert.True(last.IsNetworkLocation, "The share is not marked as one the user added.");
        Assert.All(vm.Roots.Take(2), node => Assert.False(node.IsNetwork, "A local drive is marked as network: " + node.Path));
    }

    [Fact]
    public async Task test_TC_2_16_04_unreachable_share_is_not_read()
    {
        var h = Build();
        var vm = await LoadTreeAsync(h);
        h.Files.Reachable = false;

        vm.OpenFolder(Nas);
        await TestWait.WaitUntilAsync(() => vm.IsNetworkUnreachable, "unreachable notice");
        await SettleAsync();

        Assert.DoesNotContain(h.Folder.Listed, path => string.Equals(path, Nas, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(h.Folder.SubfoldersListed, path => string.Equals(path, Nas, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Strings.Viewing_NetworkUnreachableHint, vm.EmptyMessage);
        vm.OpenInExplorerCommand.Execute(null);
        Assert.Equal(Nas, Assert.Single(h.Explorer.Shown), ignoreCase: true);
    }

    [Fact]
    public async Task test_TC_2_16_05_retry_reads_the_share()
    {
        var h = Build();
        var vm = await LoadTreeAsync(h);
        h.Files.Reachable = false;
        vm.OpenFolder(Nas);
        await TestWait.WaitUntilAsync(() => vm.IsNetworkUnreachable, "unreachable notice");

        h.Files.Reachable = true;
        vm.OpenFolder(Nas);
        await TestWait.WaitUntilAsync(() => vm.Rows.Count > 0, "photos of the share shown");

        Assert.Contains(h.Folder.Listed, path => string.Equals(path, Nas, StringComparison.OrdinalIgnoreCase));
        Assert.False(vm.IsNetworkUnreachable);
    }

    [Fact]
    public async Task test_TC_2_16_06_no_permission_is_reported_like_unreachable()
    {
        var h = Build();
        var vm = await LoadTreeAsync(h);
        h.Folder.Deny = true;

        vm.OpenFolder(Nas);
        await TestWait.WaitUntilAsync(() => vm.IsNetworkUnreachable, "unreachable notice");
        await SettleAsync();

        Assert.Equal(Strings.Viewing_NetworkUnreachableHint, vm.EmptyMessage);
        vm.OpenInExplorerCommand.Execute(null);
        Assert.Equal(Nas, Assert.Single(h.Explorer.Shown), ignoreCase: true);
    }

    [Fact]
    public async Task test_TC_2_16_07_add_network_location()
    {
        var h = Build();
        var vm = h.Provider.GetRequiredService<ViewingViewModel>();
        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.Roots.Count == 2, "drives loaded");
        h.Dialogs.Answer = Nas;

        await vm.AddNetworkLocationCommand.ExecuteAsync(null);
        await TestWait.WaitUntilAsync(() => vm.SelectedFolder is not null, "SelectedFolder");

        Assert.Equal(Nas, Assert.Single(h.Settings.Current.NetworkLocations), ignoreCase: true);
        Assert.NotNull(Root(vm, Nas));
        Assert.Equal(Nas, vm.SelectedFolder?.Path, ignoreCase: true);
    }

    [Fact]
    public async Task test_TC_2_16_08_add_with_wrong_form_is_refused()
    {
        var h = Build();
        var vm = h.Provider.GetRequiredService<ViewingViewModel>();
        vm.EnsureRootsLoaded();
        await TestWait.WaitUntilAsync(() => vm.Roots.Count == 2, "drives loaded");
        h.Dialogs.Answer = "nas/photos";

        await vm.AddNetworkLocationCommand.ExecuteAsync(null);
        await SettleAsync();

        Assert.Empty(h.Settings.Current.NetworkLocations);
        Assert.Equal(Strings.Settings_NetworkInvalid, vm.StatusMessage);
        Assert.Equal(2, vm.Roots.Count);
    }

    [Fact]
    public async Task test_TC_2_16_09_remove_network_location()
    {
        var h = Build();
        var vm = await LoadTreeAsync(h);
        var node = Root(vm, Nas);
        Assert.NotNull(node);

        vm.RemoveNetworkLocationCommand.Execute(node);
        await SettleAsync();

        Assert.Empty(h.Settings.Current.NetworkLocations);
        Assert.Null(Root(vm, Nas));
        Assert.Equal(0, h.Dialogs.Confirms);
    }

    [Fact]
    public async Task test_TC_2_16_10_can_reach_gives_up_after_the_timeout()
    {
        var provider = new ServiceCollection().AddCommonPlatform().BuildServiceProvider();
        var files = provider.GetRequiredService<IReadOnlyFiles>();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var reached = await Task.Run(
            () => files.CanReach(@"\\spm-no-such-host-2-16\photos", TimeSpan.FromMilliseconds(200)),
            TestContext.Current.CancellationToken);
        watch.Stop();

        Assert.False(reached);
        Assert.True(watch.Elapsed <= TimeSpan.FromSeconds(1), "CanReach took " + watch.Elapsed);
    }

    [Fact]
    public void test_TC_2_16_11_is_network_path()
    {
        var provider = new ServiceCollection().AddCommonPlatform().BuildServiceProvider();
        var files = provider.GetRequiredService<IReadOnlyFiles>();

        Assert.True(files.IsNetworkPath(@"\\nas\photos\a.jpg"));
        Assert.False(files.IsNetworkPath(@"C:\x"));
        Assert.False(files.IsNetworkPath(string.Empty));
    }
}
