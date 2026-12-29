using System.Globalization;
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
/// Tests of the "Tháo thẻ" button of the memory card notice (PHOTO-5.18).
/// </summary>
public sealed class ShellEjectCardTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-5-18-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder with the card.
    /// </summary>
    public ShellEjectCardTests()
    {
        _WriteJpeg(Path.Combine(CardA, "DCIM", "100TEST", "A1.JPG"));
        _WriteJpeg(Path.Combine(CardA, "DCIM", "100TEST", "A2.JPG"));
        Directory.CreateDirectory(Destination);
    }

    private string CardA => Path.Combine(_root, "cardA");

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
    /// Builds the shell over the real modules, a fake volume watcher and an inline dispatcher.
    /// </summary>
    /// <param name="watcher">The fake watcher the test drives.</param>
    /// <param name="runner">A fake runner, or <see langword="null"/> for the real one.</param>
    /// <param name="dialogs">A fake for the dialogs, or <see langword="null"/> for one that never opens.</param>
    /// <returns>The shell view model.</returns>
    private ShellViewModel Build(VolumeWatcherFake watcher, IImportRunner? runner = null, IDialogs? dialogs = null)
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

        services.AddPresentationModule();
        var built = services.BuildServiceProvider();
        _providers.Add(built);
        return built.GetRequiredService<ShellViewModel>();
    }

    /// <summary>
    /// Makes a card volume.
    /// </summary>
    /// <param name="root">The root folder of the card.</param>
    /// <param name="label">The label of the card.</param>
    /// <returns>The volume.</returns>
    private static RemovableVolume _Card(string root, string label = "CARD") => new(root, label);

    /// <summary>
    /// Counts the photos in the grid of the import screen.
    /// </summary>
    /// <param name="shell">The shell view model.</param>
    /// <returns>The number of photos in every day group.</returns>
    private static int _PhotoCount(ShellViewModel shell) => shell.Import.Days.Sum(day => day.Items.Count);

    /// <summary>
    /// Opens the first card of the import screen and waits until its photos are shown.
    /// </summary>
    /// <param name="shell">The shell view model.</param>
    /// <returns>A task that completes when the grid is filled.</returns>
    private static async Task _OpenFirstCardAsync(ShellViewModel shell)
    {
        shell.Import.Cards[0].SelectCommand.Execute(null);
        await TestWait.WaitUntilAsync(
            () => !shell.Import.IsScanning && _PhotoCount(shell) > 0, "the source is listed");
    }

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

    [Fact]
    public void test_TC_5_18_01_card_inserted_can_eject()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var shell = Build(watcher);

        watcher.RaiseChanged();

        Assert.True(shell.IsCardNoticeVisible);
        Assert.True(shell.EjectCardCommand.CanExecute(null));
        Assert.Equal(Strings.Shell_EjectCardHint, shell.EjectCardHint);
    }

    [Fact]
    public void test_TC_5_18_02_no_card_disabled()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var shell = Build(watcher);

        watcher.Current = [];
        watcher.RaiseChanged();

        Assert.False(shell.EjectCardCommand.CanExecute(null));
    }

    [Fact]
    public async Task test_TC_5_18_03_importing_disabled()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var runner = new CardRemovedRunner();
        var shell = Build(watcher, runner, new CardRemovedDialogs(Destination));
        watcher.RaiseChanged();
        await _OpenFirstCardAsync(shell);
        await shell.Import.PickTargetCommand.ExecuteAsync(null);
        Assert.True(shell.Import.ImportCommand.CanExecute(null), "the import button can be used");

        shell.Import.ImportCommand.Execute(null);

        Assert.True(shell.Import.IsImporting, "the import is running");
        Assert.False(shell.EjectCardCommand.CanExecute(null));
        Assert.Equal(Strings.Shell_ImportCardBusy, shell.EjectCardHint);
        runner.Result.TrySetCanceled(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task test_TC_5_18_04_eject_releases_import_first()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var shell = Build(watcher);
        watcher.RaiseChanged();
        await _OpenFirstCardAsync(shell);
        Assert.Equal(2, _PhotoCount(shell));
        var photosAtCall = -1;
        watcher.OnEject = _ => photosAtCall = _PhotoCount(shell);

        await shell.EjectCardCommand.ExecuteAsync(null);

        var ejected = Assert.Single(watcher.Ejected);
        Assert.Equal(CardA, ejected);
        Assert.Equal(0, photosAtCall);
        Assert.False(shell.IsEjecting);
    }

    [Fact]
    public async Task test_TC_5_18_05_ejected_card_gone_hides_notice()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var shell = Build(watcher);
        watcher.RaiseChanged();
        await _OpenFirstCardAsync(shell);
        await shell.EjectCardCommand.ExecuteAsync(null);

        watcher.Current = [];
        watcher.RaiseChanged();

        Assert.False(shell.IsCardNoticeVisible);
        Assert.Null(shell.CardRoot);
    }

    [Fact]
    public async Task test_TC_5_18_06_windows_refuses()
    {
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA, "SD")], EjectResult = false };
        var shell = Build(watcher);
        watcher.RaiseChanged();

        await shell.EjectCardCommand.ExecuteAsync(null);

        var name = $"SD ({CardA.TrimEnd('\\', '/')})";
        Assert.True(shell.IsCardNoticeVisible);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, Strings.Shell_EjectFailed, name), shell.CardNotice);
        Assert.Equal(CardA, shell.CardRoot);
        Assert.True(shell.EjectCardCommand.CanExecute(null));
    }

    [Fact]
    public async Task test_TC_5_18_07_ejecting_blocks_second_press()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)], EjectGate = gate };
        var shell = Build(watcher);
        watcher.RaiseChanged();

        var running = shell.EjectCardCommand.ExecuteAsync(null);

        Assert.True(shell.IsEjecting);
        Assert.False(shell.EjectCardCommand.CanExecute(null));
        Assert.False(shell.ImportCardCommand.CanExecute(null));
        gate.SetResult(true);
        await running;
        Assert.False(shell.IsEjecting);
    }

    [Fact]
    public async Task test_TC_5_18_08_empty_watcher_ejects_nothing()
    {
        using var provider = new ServiceCollection().AddCommonPlatform().BuildServiceProvider();
        var watcher = provider.GetRequiredService<IVolumeWatcher>();

        var ok = await watcher.EjectAsync(CardA, TestContext.Current.CancellationToken);

        Assert.False(ok);
    }

    [Fact]
    public async Task test_TC_5_18_09_card_files_unchanged()
    {
        var before = _Snapshot(CardA);
        var watcher = new VolumeWatcherFake { Current = [_Card(CardA)] };
        var shell = Build(watcher);
        watcher.RaiseChanged();
        await _OpenFirstCardAsync(shell);
        await shell.EjectCardCommand.ExecuteAsync(null);

        Assert.Equal(before, _Snapshot(CardA));
    }
}
