using System.Collections.Concurrent;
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
using SimplePhotoManager.Tests.Import;
using SimplePhotoManager.Tests.Platform;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

/// <summary>
/// An <see cref="IImageDecoder"/> that answers like <see cref="EditedFakeDecoder"/>, except that it reports a corrupt
/// file for one file name.
/// </summary>
internal sealed class ContextMenuFailingDecoder : ImageDecoderFake
{
    private readonly string _failing;
    private readonly ConcurrentQueue<(string Path, int? Edge)> _requests = new();

    /// <summary>
    /// Initializes the decoder.
    /// </summary>
    /// <param name="failing">The file name that cannot be decoded.</param>
    public ContextMenuFailingDecoder(string failing) => _failing = failing;

    /// <summary>
    /// Gets the requests in the order they came.
    /// </summary>
    public IReadOnlyList<(string Path, int? Edge)> Requests => _requests.ToArray();

    /// <inheritdoc/>
    public override Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct)
    {
        _requests.Enqueue((path, maxLongEdge));
        return Task.FromResult(
            Path.GetFileName(path) == _failing
                ? new DecodeResult(null, DecodeError.Corrupt)
                : new DecodeResult(EditedFakeDecoder.Make(path), DecodeError.None));
    }
}

/// <summary>
/// An <see cref="IPhotoFolder"/> over one in-memory folder with the photos A.jpg, B.jpg and the pair C.ARW + C.JPG.
/// </summary>
internal sealed class ContextMenuPhotoFolder : PhotoFolderFake
{
    private readonly string _directory;

    /// <summary>
    /// Initializes the fake.
    /// </summary>
    /// <param name="directory">The full path of the only folder.</param>
    public ContextMenuPhotoFolder(string directory) => _directory = directory;

    /// <inheritdoc/>
    public override Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct)
    {
        FileEntry Entry(string name) =>
            new(Path.Combine(_directory, name), 100, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc));

        IReadOnlyList<PhotoItem> items =
        [
            new PhotoItem(Entry("A.jpg"), FileKind.Jpeg, null, new DateTime(2026, 12, 21, 9, 0, 0)),
            new PhotoItem(Entry("B.jpg"), FileKind.Jpeg, null, new DateTime(2026, 12, 21, 9, 1, 0)),
            new PhotoItem(Entry("C.JPG"), FileKind.Jpeg, Entry("C.ARW"), new DateTime(2026, 12, 21, 9, 2, 0)),
        ];
        return Task.FromResult(items);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListRoots() => [_directory];

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListSubfolders(string directory) => [];
}

[Collection("AppData")]
public sealed class ViewingContextMenuTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-5-22-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photos.
    /// </summary>
    public ViewingContextMenuTests() => Directory.CreateDirectory(Folder);

    private string Folder => Path.Combine(_root, "Photos");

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
    /// Everything a test needs: the screens and the fakes behind them.
    /// </summary>
    private sealed class Harness
    {
        public required ShellViewModel Shell { get; init; }

        public required ImageDecoderFake Decoder { get; init; }

        public required RecordingFileExplorer Explorer { get; init; }

        public required ImageClipboardFake Clipboard { get; init; }

        public required IEditStore Store { get; init; }

        public required IPhotoRenderer Renderer { get; init; }

        public ViewingViewModel Viewing => Shell.Viewing;
    }

    /// <summary>
    /// Builds the app services over the fakes and writes a small file for each photo of the folder.
    /// </summary>
    /// <param name="decoder">The decoder to use.</param>
    /// <returns>The harness.</returns>
    private Harness Build(ImageDecoderFake decoder)
    {
        foreach (var name in new[] { "A.jpg", "B.jpg", "C.ARW", "C.JPG" })
        {
            File.WriteAllBytes(Path.Combine(Folder, name), Enumerable.Range(0, 1000).Select(i => (byte)((i * 7) + name.Length)).ToArray());
        }

        var explorer = new RecordingFileExplorer();
        var clipboard = new ImageClipboardFake();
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
        services.AddSingleton<IFileExplorer>(explorer);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(new ContextMenuPhotoFolder(Folder));
        services.AddSingleton<IImageDecoder>(decoder);
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddSingleton<IImageClipboard>(clipboard);
        services.AddPresentationModule();
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return new Harness
        {
            Shell = provider.GetRequiredService<ShellViewModel>(),
            Decoder = decoder,
            Explorer = explorer,
            Clipboard = clipboard,
            Store = provider.GetRequiredService<IEditStore>(),
            Renderer = provider.GetRequiredService<IPhotoRenderer>(),
        };
    }

    /// <summary>
    /// Lists the cells of the grid in the order they are shown.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <returns>The cells.</returns>
    private static List<ViewingPhotoCell> Cells(ViewingViewModel vm) => vm.Rows.SelectMany(r => r.Cells).ToList();

    /// <summary>
    /// Opens the folder on the viewing screen and waits until the grid has the three cells.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <returns>The cells A, B and C in the order of the grid.</returns>
    private async Task<List<ViewingPhotoCell>> OpenAsync(Harness h)
    {
        h.Shell.OpenViewing(Folder);
        await TestWait.WaitUntilAsync(() => Cells(h.Viewing).Count == 3, "the grid lists 3 photos");
        return Cells(h.Viewing);
    }

    /// <summary>
    /// Builds an edit with the exposure set.
    /// </summary>
    /// <param name="exposure">The exposure.</param>
    /// <returns>The edit.</returns>
    private static PhotoEdit Bright(double exposure) =>
        PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Exposure = exposure } };

    /// <summary>
    /// Tells whether an image has exactly the given size and pixels.
    /// </summary>
    /// <param name="actual">The image to check.</param>
    /// <param name="expected">The image it must equal.</param>
    /// <returns><see langword="true"/> when the sizes and every byte are equal.</returns>
    private static bool Same(PixelImage actual, PixelImage expected) =>
        actual.Width == expected.Width
        && actual.Height == expected.Height
        && actual.Bgra.AsSpan().SequenceEqual(expected.Bgra);

    /// <summary>
    /// Fails with the position of the first different byte when two images differ.
    /// </summary>
    /// <param name="what">Names the image in the failure message.</param>
    /// <param name="actual">The image received.</param>
    /// <param name="expected">The image it must equal.</param>
    private static void AssertSame(string what, PixelImage actual, PixelImage expected)
    {
        Assert.True(
            actual.Width == expected.Width && actual.Height == expected.Height,
            what + " is " + actual.Width + "x" + actual.Height + ", expected " + expected.Width + "x" + expected.Height);
        var index = actual.Bgra.AsSpan().CommonPrefixLength(expected.Bgra);
        Assert.True(index == expected.Bgra.Length, what + " differs from byte " + index);
    }

    /// <summary>
    /// Lists every file under the temporary root with the SHA-256 of its content.
    /// </summary>
    /// <returns>Lines of the form <c>path hash</c>, sorted.</returns>
    private List<string> Snapshot() =>
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(f => f + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))))
            .ToList();

    [Fact]
    public async Task test_TC_5_22_01_open_with_right_file()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);

        await h.Viewing.OpenWithCommand.ExecuteAsync(cells[0]);

        Assert.Equal(new[] { Path.Combine(Folder, "A.jpg") }, h.Explorer.OpenedWith.ToArray());
        Assert.Equal(string.Empty, h.Viewing.StatusMessage);
    }

    [Fact]
    public async Task test_TC_5_22_02_pair_opens_jpeg()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);

        await h.Viewing.OpenWithCommand.ExecuteAsync(cells[2]);

        Assert.Equal(new[] { Path.Combine(Folder, "C.JPG") }, h.Explorer.OpenedWith.ToArray());
    }

    [Fact]
    public async Task test_TC_5_22_03_box_cannot_open()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);
        h.Explorer.OpenWithResult = false;

        await h.Viewing.OpenWithCommand.ExecuteAsync(cells[0]);

        Assert.Equal(Strings.Viewing_OpenWithFailed, h.Viewing.StatusMessage);
    }

    [Fact]
    public async Task test_TC_5_22_04_big_photo_uses_shown_photo()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);
        h.Viewing.OpenPhoto(cells[1]);

        await h.Viewing.OpenWithCommand.ExecuteAsync(null);

        Assert.Equal(new[] { Path.Combine(Folder, "B.jpg") }, h.Explorer.OpenedWith.ToArray());
    }

    [Fact]
    public async Task test_TC_5_22_05_copy_unedited_full_size()
    {
        var decoder = new EditedFakeDecoder();
        var h = Build(decoder);
        var cells = await OpenAsync(h);
        var a = Path.Combine(Folder, "A.jpg");

        await h.Viewing.CopyImageCommand.ExecuteAsync(cells[0]);

        var image = Assert.Single(h.Clipboard.Images);
        AssertSame("The copied image", image, EditedFakeDecoder.Make(a));
        Assert.Contains((a, (int?)null), decoder.Requests);
        Assert.Equal(Strings.Viewing_CopyImageDone, h.Viewing.StatusMessage);
    }

    [Fact]
    public async Task test_TC_5_22_06_copy_edited()
    {
        var h = Build(new EditedFakeDecoder());
        var a = Path.Combine(Folder, "A.jpg");
        var edit = Bright(1.0);
        h.Store.Save(a, edit);
        var cells = await OpenAsync(h);

        await h.Viewing.CopyImageCommand.ExecuteAsync(cells[0]);

        var image = Assert.Single(h.Clipboard.Images);
        var expected = h.Renderer.Render(EditedFakeDecoder.Make(a), edit, ColorPipeline.GrainSeed("A.jpg"));
        AssertSame("The copied image", image, expected);
        Assert.False(Same(image, EditedFakeDecoder.Make(a)), "The copied image is the original");
    }

    [Fact]
    public async Task test_TC_5_22_07_decode_fails()
    {
        var h = Build(new ContextMenuFailingDecoder("B.jpg"));
        var cells = await OpenAsync(h);

        await h.Viewing.CopyImageCommand.ExecuteAsync(cells[1]);

        Assert.Empty(h.Clipboard.Images);
        Assert.Equal(Strings.Viewing_CopyImageFailed, h.Viewing.StatusMessage);
    }

    [Fact]
    public async Task test_TC_5_22_08_clipboard_refuses()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);
        h.Clipboard.Result = false;

        await h.Viewing.CopyImageCommand.ExecuteAsync(cells[0]);

        Assert.Equal(Strings.Viewing_CopyImageFailed, h.Viewing.StatusMessage);
    }

    [Fact]
    public async Task test_TC_5_22_09_info_from_grid_opens_photo()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);
        Assert.False(h.Viewing.IsSingle);

        h.Viewing.ShowInfoCommand.Execute(cells[1]);

        await TestWait.WaitUntilAsync(() => h.Viewing.InfoRows.Count > 0, "the information rows are shown");
        Assert.True(h.Viewing.IsSingle);
        Assert.Same(cells[1], h.Viewing.CurrentCell);
        Assert.True(h.Viewing.IsInfoVisible);
    }

    [Fact]
    public async Task test_TC_5_22_10_info_already_visible_stays()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);
        h.Viewing.OpenPhoto(cells[0]);
        h.Viewing.IsInfoVisible = true;

        h.Viewing.ShowInfoCommand.Execute(null);

        Assert.True(h.Viewing.IsInfoVisible);
        Assert.Same(cells[0], h.Viewing.CurrentCell);
    }

    [Fact]
    public async Task test_TC_5_22_11_right_click_unselected()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);
        h.Viewing.SelectCell(cells[0], false, false);

        h.Viewing.SelectForContextMenu(cells[1]);

        var selected = cells.Where(c => c.IsSelected).ToList();
        Assert.Equal(new[] { cells[1] }, selected);
    }

    [Fact]
    public async Task test_TC_5_22_12_right_click_inside_selection()
    {
        var h = Build(new EditedFakeDecoder());
        var cells = await OpenAsync(h);
        h.Viewing.SelectCell(cells[0], false, false);
        h.Viewing.SelectCell(cells[1], true, false);

        h.Viewing.SelectForContextMenu(cells[0]);

        Assert.True(cells[0].IsSelected, "A lost its choice");
        Assert.True(cells[1].IsSelected, "B lost its choice");
        Assert.False(cells[2].IsSelected, "C is chosen");
    }

    [Fact]
    public async Task test_TC_5_22_13_copy_writes_nothing()
    {
        var h = Build(new EditedFakeDecoder());
        h.Store.Save(Path.Combine(Folder, "B.jpg"), Bright(1.0));
        var cells = await OpenAsync(h);
        var before = Snapshot();

        await h.Viewing.CopyImageCommand.ExecuteAsync(cells[0]);
        await h.Viewing.CopyImageCommand.ExecuteAsync(cells[1]);

        Assert.Equal(2, h.Clipboard.Images.Count);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task test_TC_5_22_14_common_platform_stand_in()
    {
        var explorer = new ServiceCollection()
            .AddCommonPlatform()
            .BuildServiceProvider()
            .GetRequiredService<IFileExplorer>();

        var opened = await explorer.OpenWithAsync(Path.Combine(Folder, "A.jpg"));

        Assert.False(opened);
    }
}
