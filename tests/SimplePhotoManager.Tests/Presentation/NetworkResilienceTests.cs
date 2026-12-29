using System.Reflection;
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
/// A <see cref="TimeProvider"/> whose clock only moves when <see cref="Advance"/> is called; timers fire then.
/// </summary>
internal sealed class ResilTimeProvider : TimeProvider
{
    private readonly object _lock = new();
    private readonly List<_Timer> _timers = new();
    private DateTimeOffset _now = new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets the number of timers that are waiting to fire.
    /// </summary>
    public int Pending
    {
        get
        {
            lock (_lock)
            {
                return _timers.Count(t => t.Due is not null);
            }
        }
    }

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _now;
        }
    }

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new _Timer(this, callback, state);
        lock (_lock)
        {
            _timers.Add(timer);
        }

        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>
    /// Moves the clock forward and fires every timer that became due, earliest first.
    /// </summary>
    /// <param name="span">How far to move the clock.</param>
    public void Advance(TimeSpan span)
    {
        List<_Timer> due;
        lock (_lock)
        {
            _now += span;
            due = _timers.Where(t => t.Due is { } at && at <= _now).OrderBy(t => t.Due).ToList();
            foreach (var timer in due)
            {
                timer.Due = null;
            }
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    private sealed class _Timer : ITimer
    {
        private readonly ResilTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;

        public _Timer(ResilTimeProvider owner, TimerCallback callback, object? state)
        {
            _owner = owner;
            _callback = callback;
            _state = state;
        }

        public DateTimeOffset? Due { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_owner._lock)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : _owner._now + dueTime;
            }

            return true;
        }

        public void Fire() => _callback(_state);

        public void Dispose()
        {
            lock (_owner._lock)
            {
                Due = null;
                _owner._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>
/// An <see cref="IEditStore"/> around the real one that throws <see cref="IOException"/> for the first saves.
/// </summary>
internal sealed class ResilStore : EditStoreFake
{
    private int _saves;

    /// <summary>
    /// Initializes the fake around the real store.
    /// </summary>
    /// <param name="inner">The real store.</param>
    public ResilStore(IEditStore inner)
        : base(inner)
    {
    }

    /// <summary>
    /// Gets or sets how many of the first calls to <see cref="Save"/> throw.
    /// </summary>
    public int FailTimes { get; set; }

    /// <summary>
    /// Gets the number of calls to <see cref="Save"/>.
    /// </summary>
    public int SaveCalls => Volatile.Read(ref _saves);

    /// <summary>
    /// Gets the real store, which holds what was really written.
    /// </summary>
    public IEditStore Real => Inner;

    /// <inheritdoc/>
    public override void Save(string photoPath, PhotoEdit edit)
    {
        var call = Interlocked.Increment(ref _saves);
        if (call <= FailTimes)
        {
            throw new IOException("network lost");
        }

        Inner.Save(photoPath, edit);
    }
}

/// <summary>
/// An <see cref="IReadOnlyFiles"/> around the real one that decides which paths are on the network.
/// </summary>
internal sealed class ResilFiles : ReadOnlyFilesFake
{

    /// <summary>
    /// Initializes the fake around the real implementation.
    /// </summary>
    /// <param name="inner">The real implementation.</param>
    public ResilFiles(IReadOnlyFiles inner)
        : base(inner)
    {
    }

    /// <summary>
    /// Gets or sets the folder that counts as a network folder, or <see langword="null"/> for none.
    /// </summary>
    public string? NetworkFolder { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="CanReach"/> answers <see langword="true"/>.
    /// </summary>
    public bool Reachable { get; set; } = true;

    /// <inheritdoc/>
    public override bool IsNetworkPath(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal)
        || (NetworkFolder is not null && path.StartsWith(NetworkFolder, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc/>
    public override bool CanReach(string path, TimeSpan timeout) => Reachable;

}

/// <summary>
/// An <see cref="IDialogs"/> that gives set answers and records the last confirmation.
/// </summary>
internal sealed class ResilDialogs : DialogsFake
{
    private int _asked;

    /// <summary>
    /// Gets or sets what every confirmation answers.
    /// </summary>
    public bool Answer { get; set; }

    /// <summary>
    /// Gets or sets what the folder picker returns.
    /// </summary>
    public string? Folder { get; set; }

    /// <summary>
    /// Gets the number of confirmations asked.
    /// </summary>
    public int Asked => Volatile.Read(ref _asked);

    /// <summary>
    /// Gets the title of the last confirmation.
    /// </summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the message of the last confirmation.
    /// </summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the confirm label of the last confirmation.
    /// </summary>
    public string Label { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public override Task<bool> ConfirmAsync(string title, string message, string confirmLabel)
    {
        Title = title;
        Message = message;
        Label = confirmLabel;
        Interlocked.Increment(ref _asked);
        return Task.FromResult(Answer);
    }

    /// <inheritdoc/>
    public override Task<string?> PickFolderAsync(string? start) => Task.FromResult(Folder);

}

/// <summary>
/// An <see cref="IImageDecoder"/> that answers with a fixed image, or with a corrupt-file error.
/// </summary>
internal sealed class ResilDecoder : ImageDecoderFake
{
    /// <summary>
    /// Gets or sets a value indicating whether every decoding answers <see cref="DecodeError.Corrupt"/>.
    /// </summary>
    public bool Corrupt { get; set; }

    /// <inheritdoc/>
    public override Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct) =>
        Task.FromResult(
            Corrupt
                ? new DecodeResult(null, DecodeError.Corrupt)
                : new DecodeResult(EditedFakeDecoder.Make(path), DecodeError.None));
}

/// <summary>
/// An <see cref="IExportRunner"/> that returns results set beforehand, in the order of the photos.
/// </summary>
internal sealed class ResilRunner : IExportRunner
{
    private readonly ExportOutcome[] _outcomes;

    /// <summary>
    /// Initializes the fake.
    /// </summary>
    /// <param name="outcomes">The outcome of each photo, in order.</param>
    public ResilRunner(params ExportOutcome[] outcomes) => _outcomes = outcomes;

    /// <inheritdoc/>
    public Task<IReadOnlyList<ExportItemResult>> RunAsync(
        IReadOnlyList<string> photoPaths, ExportOptions options, IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        IReadOnlyList<ExportItemResult> results = photoPaths
            .Select((path, i) => new ExportItemResult(
                path,
                _outcomes[i],
                _outcomes[i] == ExportOutcome.Exported ? path + ".out" : null,
                _outcomes[i] == ExportOutcome.Failed ? "network lost" : null))
            .ToList();
        return Task.FromResult(results);
    }
}

[Collection("AppData")]
public sealed class NetworkResilienceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-2-17-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photos.
    /// </summary>
    public NetworkResilienceTests() => Directory.CreateDirectory(Folder);

    private string Folder => Path.Combine(_root, "Photos");

    /// <summary>
    /// Deletes the temporary folder and the services.
    /// </summary>
    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>
    /// Everything a test needs: the screens and the fakes behind them.
    /// </summary>
    private sealed class Harness
    {
        public required ShellViewModel Shell { get; init; }

        public required ResilTimeProvider Time { get; init; }

        public required ResilStore Store { get; init; }

        public required ResilFiles Files { get; init; }

        public required ResilDialogs Dialogs { get; init; }

        public required ResilDecoder Decoder { get; init; }

        public EditingViewModel Editing => Shell.Editing;

        public ViewingViewModel Viewing => Shell.Viewing;
    }

    /// <summary>
    /// Builds the app services over fakes, with photos <c>A.jpg</c> and <c>B.jpg</c> in the folder.
    /// </summary>
    /// <param name="network">Whether the folder counts as a network folder.</param>
    /// <param name="failTimes">How many of the first saves of an edit throw.</param>
    /// <param name="corrupt">Whether every decoding answers a corrupt file.</param>
    /// <returns>The harness.</returns>
    private Harness Build(bool network, int failTimes = 0, bool corrupt = false)
    {
        foreach (var name in new[] { "A.jpg", "B.jpg" })
        {
            File.WriteAllBytes(Path.Combine(Folder, name), Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray());
        }

        var time = new ResilTimeProvider();
        var dialogs = new ResilDialogs();
        var decoder = new ResilDecoder { Corrupt = corrupt };
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(new MemoryAppDataFiles());
        services.AddSingleton<IAppPaths>(new FixedAppPaths { PicturesDirectory = Folder });
        services.AddSingleton<IFileExplorer>(new RecordingFileExplorer());
        services.AddSingleton<TimeProvider>(time);
        services.AddSingleton<IPhotoFolder>(
            new EditedFakePhotoFolder(Folder, [("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg)]));
        services.AddSingleton<IImageDecoder>(decoder);
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(dialogs);
        services.AddPresentationModule();

        // The real services are taken first, then wrapped, so the screens only see the wrappers.
        var first = services.BuildServiceProvider();
        _providers.Add(first);
        var files = new ResilFiles(first.GetRequiredService<IReadOnlyFiles>()) { NetworkFolder = network ? Folder : null };
        var store = new ResilStore(first.GetRequiredService<IEditStore>()) { FailTimes = failTimes };
        services.AddSingleton<IReadOnlyFiles>(files);
        services.AddSingleton<IEditStore>(store);
        var built = services.BuildServiceProvider();
        _providers.Add(built);
        return new Harness
        {
            Shell = built.GetRequiredService<ShellViewModel>(),
            Time = time,
            Store = store,
            Files = files,
            Dialogs = dialogs,
            Decoder = decoder,
        };
    }

    /// <summary>
    /// Waits until a timer is waiting on the fake clock, then moves the clock.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="span">How far to move the clock.</param>
    private static async Task AdvanceAsync(Harness h, TimeSpan span)
    {
        await TestWait.WaitUntilAsync(() => h.Time.Pending > 0, "a timer waits on the clock");
        h.Time.Advance(span);
    }

    /// <summary>
    /// Opens the editing screen on a photo and waits until it can be edited.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="path">The full path of the photo.</param>
    private static async Task OpenEditingAsync(Harness h, string path)
    {
        h.Shell.OpenEditing(path);
        await TestWait.WaitUntilAsync(
            () => h.Editing.PhotoPath == path && h.Editing.IsEditable && h.Editing.DisplayImage is not null,
            "the editing screen is ready for " + Path.GetFileName(path));
    }

    /// <summary>
    /// Opens a photo, sets the exposure to +0.5 and lets the autosave run once.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="path">The full path of the photo.</param>
    private static async Task EditAndAutosaveAsync(Harness h, string path)
    {
        await OpenEditingAsync(h, path);
        h.Editing.Sliders[0].Value = 0.5;
        await AdvanceAsync(h, TimeSpan.FromMilliseconds(300));
        await TestWait.WaitUntilAsync(() => h.Store.SaveCalls >= 1, "the first save was tried");
    }

    /// <summary>
    /// Builds the export box with a fake runner and the real settings store over memory.
    /// </summary>
    /// <param name="runner">The fake runner.</param>
    /// <param name="files">Tells which paths are on the network.</param>
    /// <param name="dialogs">Gives the folder the user picks.</param>
    /// <returns>The view model.</returns>
    private ExportViewModel BuildExport(IExportRunner runner, IReadOnlyFiles files, IDialogs dialogs)
    {
        var services = new ServiceCollection().AddPresentationModule();
        services.AddSingleton<IAppDataFiles>(new MemoryAppDataFiles());
        services.AddSingleton<IAppPaths>(new FixedAppPaths());
        services.AddSingleton(TimeProvider.System);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return new ExportViewModel(
            runner,
            provider.GetRequiredService<ISettingsStore>(),
            new FakeCardGuard(_ => false),
            dialogs,
            new TreeDispatcher(),
            files);
    }

    /// <summary>
    /// Opens the export box on photos, runs the export and waits until it ended.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <param name="paths">The photos to export.</param>
    /// <param name="pickFolder">Whether the user picks a folder first.</param>
    private static async Task ExportAsync(ExportViewModel vm, string[] paths, bool pickFolder)
    {
        typeof(ExportViewModel)
            .GetMethod("Open", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, [paths]);
        if (pickFolder)
        {
            await vm.PickFolderCommand.ExecuteAsync(null);
            await TestWait.WaitUntilAsync(() => !vm.IsCheckingFolder, "the folder is checked");
        }

        await vm.StartCommand.ExecuteAsync(null);
        await TestWait.WaitUntilAsync(() => !vm.IsRunning && vm.IsStatusVisible, "the export ended");
    }

    [Fact]
    public async Task test_TC_2_17_01_autosave_error_then_retry()
    {
        var h = Build(network: true, failTimes: 2);
        var a = Path.Combine(Folder, "A.jpg");
        await OpenEditingAsync(h, a);

        h.Editing.Sliders[0].Value = 0.5;
        await AdvanceAsync(h, TimeSpan.FromMilliseconds(300));
        await TestWait.WaitUntilAsync(
            () => h.Editing.UnsavedCount == 1 && h.Editing.StatusMessage == Strings.Editing_SaveRetrying,
            "the first failure is shown as retrying");
        Assert.Equal(Strings.Editing_SaveRetrying, h.Editing.StatusMessage);
        Assert.Equal(1, h.Editing.UnsavedCount);

        await TestWait.WaitUntilAsync(() => h.Store.SaveCalls == 1, "one save was tried");
        await AdvanceAsync(h, TimeSpan.FromSeconds(5));
        await TestWait.WaitUntilAsync(() => h.Store.SaveCalls == 2, "the second save was tried");
        await AdvanceAsync(h, TimeSpan.FromSeconds(15));
        await TestWait.WaitUntilAsync(
            () => h.Store.SaveCalls == 3 && h.Editing.UnsavedCount == 0 && h.Editing.StatusMessage == string.Empty,
            "the third save worked");

        Assert.Equal(3, h.Store.SaveCalls);
        Assert.Equal(string.Empty, h.Editing.StatusMessage);
        Assert.Equal(0, h.Editing.UnsavedCount);
        var saved = h.Store.Real.Load(a);
        Assert.NotEqual(PhotoEdit.Default, saved);
        Assert.Equal(0.5, saved.Adjustments.Exposure);
    }

    [Fact]
    public async Task test_TC_2_17_02_edit_kept_in_memory()
    {
        var h = Build(network: true, failTimes: int.MaxValue);
        var a = Path.Combine(Folder, "A.jpg");
        var b = Path.Combine(Folder, "B.jpg");
        await EditAndAutosaveAsync(h, a);
        await TestWait.WaitUntilAsync(() => h.Editing.UnsavedCount == 1, "A is kept as unsaved");

        await OpenEditingAsync(h, b);
        await OpenEditingAsync(h, a);

        await TestWait.WaitUntilAsync(() => h.Editing.Sliders[0].Value == 0.5, "the exposure of A is +0.5 again");
        Assert.Equal(0.5, h.Editing.Sliders[0].Value);
        Assert.Equal(1, h.Editing.UnsavedCount);
    }

    [Fact]
    public async Task test_TC_2_17_03_quit_with_unsaved_edit()
    {
        var h = Build(network: true, failTimes: int.MaxValue);
        var a = Path.Combine(Folder, "A.jpg");
        var b = Path.Combine(Folder, "B.jpg");
        await EditAndAutosaveAsync(h, a);
        await TestWait.WaitUntilAsync(() => h.Editing.UnsavedCount == 1, "A is kept as unsaved");
        await OpenEditingAsync(h, b);
        await OpenEditingAsync(h, a);
        await TestWait.WaitUntilAsync(() => h.Editing.Sliders[0].Value == 0.5, "the exposure of A is +0.5 again");
        h.Dialogs.Answer = false;

        var quit = await h.Shell.ConfirmExitAsync();

        Assert.False(quit);
        Assert.Equal(Strings.Editing_UnsavedOnExitTitle, h.Dialogs.Title);
        Assert.Contains("1", h.Dialogs.Message);
        Assert.Equal(Strings.Editing_UnsavedOnExitConfirm, h.Dialogs.Label);
    }

    [Fact]
    public async Task test_TC_2_17_04_nothing_unsaved_no_question()
    {
        var h = Build(network: true);

        var quit = await h.Shell.ConfirmExitAsync();

        Assert.True(quit);
        Assert.Equal(0, h.Dialogs.Asked);
    }

    [Fact]
    public async Task test_TC_2_17_05_local_photo_is_not_retried()
    {
        var h = Build(network: false, failTimes: int.MaxValue);
        var a = Path.Combine(Folder, "A.jpg");
        await OpenEditingAsync(h, a);

        h.Editing.Sliders[0].Value = 0.5;
        await AdvanceAsync(h, TimeSpan.FromMilliseconds(300));
        await TestWait.WaitUntilAsync(
            () => h.Editing.StatusMessage == Strings.Editing_SaveFailed, "the save failure is shown");
        h.Time.Advance(TimeSpan.FromSeconds(120));
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.Equal(Strings.Editing_SaveFailed, h.Editing.StatusMessage);
        Assert.Equal(0, h.Editing.UnsavedCount);
        Assert.Equal(1, h.Store.SaveCalls);
    }

    [Fact]
    public async Task test_TC_2_17_08_export_hint_for_network_target()
    {
        var files = new ResilFiles(new FakeReadOnlyFiles());
        var dialogs = new ResilDialogs { Folder = @"\\nas\export" };
        var vm = BuildExport(
            new ResilRunner(ExportOutcome.Exported, ExportOutcome.Failed, ExportOutcome.Exported), files, dialogs);

        await ExportAsync(vm, [@"C:\p\a.jpg", @"C:\p\b.jpg", @"C:\p\c.jpg"], pickFolder: true);

        Assert.True(vm.HasFailures);
        Assert.EndsWith(Strings.Export_NetworkHint, vm.StatusText);
    }

    [Fact]
    public async Task test_TC_2_17_09_export_no_hint_on_local_drive()
    {
        var files = new ResilFiles(new FakeReadOnlyFiles());
        var dialogs = new ResilDialogs();
        var vm = BuildExport(
            new ResilRunner(ExportOutcome.Exported, ExportOutcome.Failed, ExportOutcome.Exported), files, dialogs);

        await ExportAsync(vm, [@"C:\p\a.jpg", @"C:\p\b.jpg", @"C:\p\c.jpg"], pickFolder: false);

        Assert.True(vm.HasFailures);
        Assert.DoesNotContain(Strings.Export_NetworkHint, vm.StatusText);
    }

    [Fact]
    public async Task test_TC_2_17_10_view_error_when_network_is_lost()
    {
        var h = Build(network: true, corrupt: true);

        var message = await LoadCellMessageAsync(h, reachable: false);

        Assert.Equal(Strings.Viewing_NetworkReadFailed, message);
    }

    [Fact]
    public async Task test_TC_2_17_11_view_really_corrupt_file_on_nas()
    {
        var h = Build(network: true, corrupt: true);

        var message = await LoadCellMessageAsync(h, reachable: true);

        Assert.Equal(Strings.Viewing_Corrupt, message);
    }

    /// <summary>
    /// Opens the folder on the viewing screen, asks for the thumbnails and waits for the message of the first cell.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="reachable">What <see cref="IReadOnlyFiles.CanReach"/> answers once the grid is listed.</param>
    /// <returns>The message of the first cell.</returns>
    private async Task<string> LoadCellMessageAsync(Harness h, bool reachable)
    {
        h.Shell.OpenViewing(Folder);
        await TestWait.WaitUntilAsync(() => h.Viewing.Rows.SelectMany(r => r.Cells).Any(), "the grid lists the photos");
        h.Files.Reachable = reachable;
        var vm = h.Viewing;
        vm.SizeIndex = 1;
        vm.SetGridWidth(1000);
        foreach (var row in vm.Rows.ToList())
        {
            vm.ShowRow(row);
        }

        var cell = TreeDispatcher.Read(() => vm.Rows.SelectMany(r => r.Cells).First());
        await TestWait.WaitUntilAsync(() => cell.Message.Length > 0, "the cell shows a message");
        return TreeDispatcher.Read(() => cell.Message);
    }
}
