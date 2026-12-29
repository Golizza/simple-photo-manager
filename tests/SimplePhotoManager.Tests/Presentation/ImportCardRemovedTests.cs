using System.Security.Cryptography;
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
using SimplePhotoManager.Tests.Platform;
using SkiaSharp;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

/// <summary>
/// An <see cref="IDialogs"/> fake whose folder picker answers with a prepared folder.
/// </summary>
internal sealed class CardRemovedDialogs : DialogsFake
{
    private readonly string _folder;

    /// <summary>
    /// Creates the fake.
    /// </summary>
    /// <param name="folder">The folder the picker answers with.</param>
    public CardRemovedDialogs(string folder) => _folder = folder;

    /// <inheritdoc/>
    public override Task<string?> PickFolderAsync(string? start) => Task.FromResult<string?>(_folder);
}

/// <summary>
/// An <see cref="IImportRunner"/> fake that keeps the plan it was given and waits until the test supplies the result.
/// </summary>
internal class CardRemovedRunner : IImportRunner
{
    private ImportPlan? _plan;

    /// <summary>
    /// Gets the result source the test completes to end the run.
    /// </summary>
    public TaskCompletionSource<ImportResult> Result { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Gets the plan of the run, or <see langword="null"/> before the run started.
    /// </summary>
    public ImportPlan? Plan => Volatile.Read(ref _plan);

    /// <inheritdoc/>
    public virtual Task<ImportResult> RunAsync(
        ImportPlan plan, IReadOnlySet<string> selectedPaths, IProgress<ImportProgress>? progress, CancellationToken ct)
    {
        Volatile.Write(ref _plan, plan);
        return Result.Task;
    }
}

/// <summary>
/// An <see cref="ISourceScanner"/> fake that waits until the test supplies the files.
/// </summary>
internal class CardRemovedScanner : ISourceScanner
{
    private int _started;
    private int _returned;

    /// <summary>
    /// Gets the files source the test completes to end the scan.
    /// </summary>
    public TaskCompletionSource<IReadOnlyList<SourceFile>> Files { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Gets a value indicating whether a scan has started.
    /// </summary>
    public bool Started => Volatile.Read(ref _started) == 1;

    /// <summary>
    /// Gets a value indicating whether the scan has handed its files back.
    /// </summary>
    public bool Returned => Volatile.Read(ref _returned) == 1;

    /// <inheritdoc/>
    /// <remarks>Ignores the cancellation, so the view model must drop a stale answer by itself.</remarks>
    public virtual async Task<IReadOnlyList<SourceFile>> ScanAsync(string root, CancellationToken ct)
    {
        Volatile.Write(ref _started, 1);
        var files = await Files.Task;
        Volatile.Write(ref _returned, 1);
        return files;
    }
}

/// <summary>
/// Tests of the import screen when the memory card it reads is taken out (PHOTO-5.17).
/// </summary>
public sealed class ImportCardRemovedTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-5-17-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder with the two cards.
    /// </summary>
    public ImportCardRemovedTests()
    {
        _WriteJpeg(Path.Combine(CardA, "DCIM", "100TEST", "A1.JPG"));
        _WriteJpeg(Path.Combine(CardA, "DCIM", "100TEST", "A2.JPG"));
        _WriteJpeg(Path.Combine(CardB, "DCIM", "100TEST", "B1.JPG"));
        Directory.CreateDirectory(Destination);
    }

    private string CardA => Path.Combine(_root, "cardA");

    private string CardB => Path.Combine(_root, "cardB");

    private string Destination => Path.Combine(_root, "dst");

    /// <summary>
    /// Deletes the temporary folders and the services.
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
    /// Writes a valid 8×8 JPEG of one colour.
    /// </summary>
    /// <param name="path">The file to write; its folder is created.</param>
    private static void _WriteJpeg(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(new SKColor(200, 100, 50));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        File.WriteAllBytes(path, data.ToArray());
    }

    /// <summary>
    /// Builds the import screen over the real import module, a fake volume watcher and an inline dispatcher.
    /// </summary>
    /// <param name="watcher">The fake watcher the test drives.</param>
    /// <param name="runner">A fake runner, or <see langword="null"/> for the real one.</param>
    /// <param name="scanner">A fake scanner, or <see langword="null"/> for the real one.</param>
    /// <param name="dialogs">A fake for the dialogs, or <see langword="null"/> for one that never opens.</param>
    /// <returns>The import view model.</returns>
    private ImportViewModel Build(
        VolumeWatcherFake watcher, IImportRunner? runner = null, ISourceScanner? scanner = null, IDialogs? dialogs = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IVolumeWatcher>(watcher);
        services
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(new MemoryAppDataFiles());
        services.AddSingleton<IAppPaths>(new FixedAppPaths { PicturesDirectory = _root });
        services.AddSingleton<IFileExplorer>(new RecordingFileExplorer());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new InlineDispatcher());
        services.AddSingleton(dialogs ?? new DialogsFake());
        if (runner is not null)
        {
            services.AddSingleton(runner);
        }

        if (scanner is not null)
        {
            services.AddSingleton(scanner);
        }

        services.AddPresentationModule();
        var built = services.BuildServiceProvider();
        _providers.Add(built);
        return built.GetRequiredService<ImportViewModel>();
    }

    /// <summary>
    /// Makes a card volume.
    /// </summary>
    /// <param name="root">The root folder of the card.</param>
    /// <returns>The volume.</returns>
    private static RemovableVolume _Card(string root) => new(root, "CARD");

    /// <summary>
    /// Counts the photos in the grid.
    /// </summary>
    /// <param name="vm">The import view model.</param>
    /// <returns>The number of photos in every day group.</returns>
    private static int _PhotoCount(ImportViewModel vm) => vm.Days.Sum(day => day.Items.Count);

    /// <summary>
    /// Opens the first card in the list and waits until listing ends.
    /// </summary>
    /// <param name="vm">The import view model.</param>
    /// <returns>A task that completes when the grid is filled.</returns>
    private static async Task _OpenFirstCardAsync(ImportViewModel vm)
    {
        vm.Cards[0].SelectCommand.Execute(null);
        await _WaitForGridAsync(vm);
    }

    /// <summary>
    /// Waits until listing ended and the grid has its photos; the flag drops a moment before the cells are built.
    /// </summary>
    /// <param name="vm">The import view model.</param>
    /// <returns>A task that completes when the grid is filled.</returns>
    private static Task _WaitForGridAsync(ImportViewModel vm) =>
        TestWait.WaitUntilAsync(() => !vm.IsScanning && _PhotoCount(vm) > 0, "the source is listed");

    /// <summary>
    /// Lists every file under a folder with the SHA-256 of its content.
    /// </summary>
    /// <param name="folder">The folder to list.</param>
    /// <returns>Relative path and hash of each file, in path order.</returns>
    private static List<string> _Snapshot(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => Path.GetRelativePath(folder, path) + "|" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))
            .ToList();

    /// <summary>
    /// Makes the files a fake scanner answers with.
    /// </summary>
    /// <returns>The two photos of card A.</returns>
    private IReadOnlyList<SourceFile> _CardAFiles() =>
        new[] { "A1.JPG", "A2.JPG" }
            .Select(name => Path.Combine(CardA, "DCIM", "100TEST", name))
            .Select(path => new SourceFile(
                new FileEntry(path, new FileInfo(path).Length, DateTime.UtcNow), FileKind.Jpeg, new PhotoMetadata()))
            .ToList();

    /// <summary>
    /// Opens card A, picks a target and starts an import that the fake runner holds.
    /// </summary>
    /// <param name="watcher">The fake watcher.</param>
    /// <param name="runner">The fake runner.</param>
    /// <returns>The view model while the import runs.</returns>
    private async Task<ImportViewModel> _StartHeldImportAsync(VolumeWatcherFake watcher, CardRemovedRunner runner)
    {
        watcher.Current = [_Card(CardA)];
        var vm = Build(watcher, runner, dialogs: new CardRemovedDialogs(Destination));
        await _OpenFirstCardAsync(vm);
        await vm.PickTargetCommand.ExecuteAsync(null);
        Assert.True(vm.ImportCommand.CanExecute(null), "the import button can be used");
        vm.ImportCommand.Execute(null);
        Assert.True(vm.IsImporting, "the import is running");
        await TestWait.WaitUntilAsync(() => runner.Plan is not null, "the runner has started");
        return vm;
    }

    [Fact]
    public async Task test_TC_5_17_01_removed_source_card_clears()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var vm = Build(watcher);
        await _OpenFirstCardAsync(vm);
        Assert.Equal(2, _PhotoCount(vm));

        watcher.Current = [];
        watcher.RaiseChanged();

        Assert.Equal(0, _PhotoCount(vm));
        Assert.Equal(Strings.Import_NoSourceLabel, vm.SourceLabel);
        Assert.Equal(Strings.Import_CardRemoved, vm.StatusMessage);
        Assert.False(vm.ImportCommand.CanExecute(null));
        Assert.Empty(vm.Cards);
    }

    [Fact]
    public async Task test_TC_5_17_02_other_card_removed_keeps()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA), _Card(CardB)] };
        var vm = Build(watcher);
        await _OpenFirstCardAsync(vm);
        var label = vm.SourceLabel;

        watcher.Current = [_Card(CardA)];
        watcher.RaiseChanged();

        Assert.Equal(2, _PhotoCount(vm));
        Assert.Equal(label, vm.SourceLabel);
        Assert.NotEqual(Strings.Import_CardRemoved, vm.StatusMessage);
    }

    [Fact]
    public async Task test_TC_5_17_03_plain_folder_source_keeps()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var vm = Build(watcher);
        vm.OpenSource(CardB);
        await _WaitForGridAsync(vm);
        Assert.Equal(1, _PhotoCount(vm));
        var label = vm.SourceLabel;

        watcher.Current = [];
        watcher.RaiseChanged();

        Assert.Equal(1, _PhotoCount(vm));
        Assert.Equal(label, vm.SourceLabel);
    }

    [Fact]
    public async Task test_TC_5_17_04_path_compare_ignores_case_and_separators()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var vm = Build(watcher);
        await _OpenFirstCardAsync(vm);

        watcher.Current = [_Card(CardA.ToUpperInvariant().Replace('/', '\\') + "\\")];
        watcher.RaiseChanged();

        Assert.Equal(2, _PhotoCount(vm));
    }

    [Fact]
    public async Task test_TC_5_17_05_import_running_keeps_grid()
    {
        var watcher = new VolumeWatcherFake();
        var runner = new CardRemovedRunner();
        var vm = await _StartHeldImportAsync(watcher, runner);

        watcher.Current = [];
        watcher.RaiseChanged();

        Assert.Equal(2, _PhotoCount(vm));
        Assert.True(vm.IsImporting);
        runner.Result.TrySetCanceled(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task test_TC_5_17_06_import_done_after_removal_clears_grid_keeps_result()
    {
        var watcher = new VolumeWatcherFake();
        var runner = new CardRemovedRunner();
        var vm = await _StartHeldImportAsync(watcher, runner);
        watcher.Current = [];
        watcher.RaiseChanged();

        var items = runner.Plan!.Items
            .Select(item => new ImportItemResult(item, ImportOutcome.Failed, null, "error"))
            .ToList();
        runner.Result.SetResult(new ImportResult(items, 0));
        await TestWait.WaitUntilAsync(() => !vm.IsImporting, "the import ends");
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(0, _PhotoCount(vm));
        Assert.Equal(Strings.Import_NoSourceLabel, vm.SourceLabel);
        Assert.True(vm.IsResultVisible);
        Assert.NotEqual(string.Empty, vm.ResultTitle);
    }

    [Fact]
    public async Task test_TC_5_17_07_release_card_that_is_source()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var vm = Build(watcher);
        await _OpenFirstCardAsync(vm);
        Assert.Equal(2, _PhotoCount(vm));

        vm.ReleaseCard(CardA);

        Assert.Equal(0, _PhotoCount(vm));
        Assert.Equal(Strings.Import_NoSourceLabel, vm.SourceLabel);
        Assert.Equal(Strings.Import_CardRemoved, vm.StatusMessage);
    }

    [Fact]
    public async Task test_TC_5_17_08_release_other_card_keeps()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var vm = Build(watcher);
        await _OpenFirstCardAsync(vm);

        vm.ReleaseCard(CardB);

        Assert.Equal(2, _PhotoCount(vm));
    }

    [Fact]
    public async Task test_TC_5_17_09_removed_while_scanning()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var scanner = new CardRemovedScanner();
        var vm = Build(watcher, scanner: scanner);
        vm.Cards[0].SelectCommand.Execute(null);
        Assert.True(vm.IsScanning, "the card is being listed");
        await TestWait.WaitUntilAsync(() => scanner.Started, "the scan has started");

        watcher.Current = [];
        watcher.RaiseChanged();
        scanner.Files.SetResult(_CardAFiles());
        await TestWait.WaitUntilAsync(() => scanner.Returned, "the scan has answered");
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(0, _PhotoCount(vm));
        Assert.Equal(Strings.Import_NoSourceLabel, vm.SourceLabel);
    }

    [Fact]
    public async Task test_TC_5_17_10_card_files_unchanged()
    {
        var before = _Snapshot(CardA);
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var vm = Build(watcher);
        await _OpenFirstCardAsync(vm);

        watcher.Current = [];
        watcher.RaiseChanged();

        Assert.Equal(before, _Snapshot(CardA));
    }
}
