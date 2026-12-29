using System.Globalization;
using System.Collections.Concurrent;
using System.Reflection;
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
/// An <see cref="IImageDecoder"/> that answers with a 80 x 80 image whose pixels depend on the file name only, and
/// records every request.
/// </summary>
internal sealed class EditedFakeDecoder : ImageDecoderFake
{
    private readonly ConcurrentQueue<(string Path, int? Edge)> _requests = new();

    /// <summary>
    /// Gets the requests in the order they came.
    /// </summary>
    public IReadOnlyList<(string Path, int? Edge)> Requests => _requests.ToArray();

    /// <summary>
    /// Builds the image this decoder returns for a path.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <returns>A new 80 x 80 image.</returns>
    public static PixelImage Make(string path)
    {
        var seed = Path.GetFileName(path).Sum(c => c);
        var bgra = new byte[80 * 80 * 4];
        for (var y = 0; y < 80; y++)
        {
            for (var x = 0; x < 80; x++)
            {
                var i = ((y * 80) + x) * 4;
                bgra[i] = (byte)((x * 3) + seed);
                bgra[i + 1] = (byte)((y * 3) + (seed * 2));
                bgra[i + 2] = (byte)(x + y + seed);
                bgra[i + 3] = 255;
            }
        }

        return new PixelImage(80, 80, bgra);
    }

    /// <inheritdoc/>
    public override Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct)
    {
        _requests.Enqueue((path, maxLongEdge));
        return Task.FromResult(new DecodeResult(Make(path), DecodeError.None));
    }
}

/// <summary>
/// An <see cref="IPhotoRenderer"/> that counts the calls and hands them to the real renderer.
/// </summary>
internal sealed class EditedCountingRenderer : IPhotoRenderer
{
    private readonly IPhotoRenderer _inner;
    private int _count;

    /// <summary>
    /// Initializes the counter around the real renderer.
    /// </summary>
    /// <param name="inner">The real renderer.</param>
    public EditedCountingRenderer(IPhotoRenderer inner) => _inner = inner;

    /// <summary>
    /// Gets the number of calls so far.
    /// </summary>
    public int Count => Volatile.Read(ref _count);

    /// <inheritdoc/>
    public PixelImage Render(PixelImage source, PhotoEdit edit, uint grainSeed)
    {
        Interlocked.Increment(ref _count);
        return _inner.Render(source, edit, grainSeed);
    }
}

/// <summary>
/// An <see cref="IEditStore"/> that records the paths of every <see cref="Load"/> and hands the calls to the real store.
/// </summary>
internal sealed class EditedRecordingStore : EditStoreFake
{
    private readonly ConcurrentQueue<string> _loads = new();

    /// <summary>
    /// Initializes the recorder around the real store.
    /// </summary>
    /// <param name="inner">The real store.</param>
    public EditedRecordingStore(IEditStore inner)
        : base(inner)
    {
    }

    /// <summary>
    /// Gets the paths passed to <see cref="Load"/>, in order.
    /// </summary>
    public IReadOnlyList<string> Loads => _loads.ToArray();

    /// <inheritdoc/>
    public override PhotoEdit Load(string photoPath)
    {
        _loads.Enqueue(photoPath);
        return Inner.Load(photoPath);
    }

}

/// <summary>
/// An <see cref="IPhotoFolder"/> over one in-memory folder whose photos have the kinds that were asked for.
/// </summary>
internal sealed class EditedFakePhotoFolder : PhotoFolderFake
{
    private readonly string _directory;
    private readonly List<(string Name, FileKind Kind)> _photos;

    /// <summary>
    /// Initializes the fake.
    /// </summary>
    /// <param name="directory">The full path of the only folder.</param>
    /// <param name="photos">The photos of the folder in the order of their taken time.</param>
    public EditedFakePhotoFolder(string directory, List<(string Name, FileKind Kind)> photos)
    {
        _directory = directory;
        _photos = photos;
    }

    /// <inheritdoc/>
    public override Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct)
    {
        var items = _photos
            .Select((p, i) => new PhotoItem(
                new FileEntry(Path.Combine(_directory, p.Name), 100, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc)),
                p.Kind,
                null,
                new DateTime(2026, 12, 21, 9, i, 0)))
            .ToList();
        return Task.FromResult<IReadOnlyList<PhotoItem>>(items);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListRoots() => [_directory];

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListSubfolders(string directory) => [];
}

[Collection("AppData")]
public sealed class ViewingEditedTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-3-9-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photos.
    /// </summary>
    public ViewingEditedTests() => Directory.CreateDirectory(Folder);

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

        public required MemoryAppDataFiles Files { get; init; }

        public required EditedFakeDecoder Decoder { get; init; }

        public required EditedCountingRenderer Counting { get; init; }

        public required IPhotoRenderer Real { get; init; }

        public required EditedRecordingStore Store { get; init; }

        public ViewingViewModel Viewing => Shell.Viewing;

        public EditingViewModel Editing => Shell.Editing;
    }

    /// <summary>
    /// Builds the app services over the in-memory fakes and writes a small file for each photo.
    /// </summary>
    /// <param name="photos">The photos of the folder, in the order of their taken time.</param>
    /// <returns>The harness.</returns>
    private Harness Build(params (string Name, FileKind Kind)[] photos)
    {
        foreach (var photo in photos)
        {
            File.WriteAllBytes(Path.Combine(Folder, photo.Name), Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray());
        }

        var files = new MemoryAppDataFiles();
        var decoder = new EditedFakeDecoder();
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(files);
        services.AddSingleton<IAppPaths>(new FixedAppPaths { PicturesDirectory = Folder });
        services.AddSingleton<IFileExplorer>(new RecordingFileExplorer());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(new EditedFakePhotoFolder(Folder, photos.ToList()));
        services.AddSingleton<IImageDecoder>(decoder);
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddPresentationModule();

        // The real store and renderer are taken first, then wrapped, so the wrappers see every call of the screens.
        using var first = services.BuildServiceProvider();
        var realStore = first.GetRequiredService<IEditStore>();
        var real = first.GetRequiredService<IPhotoRenderer>();
        var store = new EditedRecordingStore(realStore);
        var counting = new EditedCountingRenderer(real);
        services.AddSingleton<IEditStore>(store);
        services.AddSingleton<IPhotoRenderer>(counting);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return new Harness
        {
            Shell = provider.GetRequiredService<ShellViewModel>(),
            Files = files,
            Decoder = decoder,
            Counting = counting,
            Real = real,
            Store = store,
        };
    }

    /// <summary>
    /// Tells whether an image has exactly the given size and pixels.
    /// </summary>
    /// <param name="actual">The image to check; may be <see langword="null"/>.</param>
    /// <param name="expected">The image it must equal.</param>
    /// <returns><see langword="true"/> when the sizes and every byte are equal.</returns>
    private static bool Same(PixelImage? actual, PixelImage expected) =>
        actual is not null
        && actual.Width == expected.Width
        && actual.Height == expected.Height
        && actual.Bgra.AsSpan().SequenceEqual(expected.Bgra);

    /// <summary>
    /// Fails with the position of the first different byte when two images differ.
    /// </summary>
    /// <param name="what">Names the image in the failure message.</param>
    /// <param name="actual">The image shown; may be <see langword="null"/>.</param>
    /// <param name="expected">The image it must equal.</param>
    private static void AssertSame(string what, PixelImage? actual, PixelImage expected)
    {
        Assert.NotNull(actual);
        Assert.True(
            actual.Width == expected.Width && actual.Height == expected.Height,
            what + " is " + actual.Width + "x" + actual.Height + ", expected " + expected.Width + "x" + expected.Height);
        var index = actual.Bgra.AsSpan().CommonPrefixLength(expected.Bgra);
        Assert.True(index == expected.Bgra.Length, what + " differs from byte " + index);
    }

    /// <summary>
    /// Builds an edit with the exposure set.
    /// </summary>
    /// <param name="exposure">The exposure.</param>
    /// <returns>The edit.</returns>
    private static PhotoEdit Bright(double exposure) =>
        PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Exposure = exposure } };

    /// <summary>
    /// Renders the image that the decoder returns for a photo, the way the editing screen does.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="edit">The edit to apply.</param>
    /// <returns>The edited image.</returns>
    private static PixelImage Expected(Harness h, string path, PhotoEdit edit) =>
        h.Real.Render(EditedFakeDecoder.Make(path), edit, ColorPipeline.GrainSeed(Path.GetFileName(path)));

    /// <summary>
    /// Opens the folder on the viewing screen and waits until it lists the photos.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="count">The number of photos the folder has.</param>
    /// <returns>The cells in the order of the grid.</returns>
    private async Task<List<ViewingPhotoCell>> OpenAsync(Harness h, int count)
    {
        h.Shell.OpenViewing(Folder);
        await TestWait.WaitUntilAsync(() => Cells(h.Viewing).Count == count, "the grid lists " + count + " photos");
        return Cells(h.Viewing);
    }

    /// <summary>
    /// Lists the cells of the grid in the order they are shown.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <returns>The cells.</returns>
    private static List<ViewingPhotoCell> Cells(ViewingViewModel vm) => vm.Rows.SelectMany(r => r.Cells).ToList();

    /// <summary>
    /// Puts every row of the grid on the screen, which asks for the thumbnails.
    /// </summary>
    /// <param name="vm">The view model.</param>
    private static void ShowAllRows(ViewingViewModel vm)
    {
        vm.SizeIndex = 1;
        vm.SetGridWidth(1000);
        foreach (var row in vm.Rows.ToList())
        {
            vm.ShowRow(row);
        }
    }

    /// <summary>
    /// Shows one photo alone with a viewport as large as the window of the app.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <param name="cell">The cell of the photo.</param>
    private static void ShowSingle(ViewingViewModel vm, ViewingPhotoCell cell)
    {
        vm.OpenPhoto(cell);
        vm.SetViewport(1000, false);
    }

    /// <summary>
    /// Opens the editing screen on a photo and waits until it can be edited.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="path">The full path of the photo.</param>
    private static async Task OpenEditingAsync(Harness h, string path)
    {
        h.Shell.OpenEditing(path);
        await TestWait.WaitUntilAsync(() => h.Editing.IsEditable && h.Editing.DisplayImage is not null, "the editing screen is ready");
    }

    /// <summary>
    /// Sets the contrast slider and waits until the edit is on disk.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="path">The full path of the photo being edited.</param>
    /// <returns>The edit that was saved.</returns>
    private static async Task<PhotoEdit> ChangeContrastAsync(Harness h, string path)
    {
        h.Editing.Sliders[1].Value = 40;
        await TestWait.WaitUntilAsync(() => h.Store.Load(path) != PhotoEdit.Default, "the edit is saved");
        return h.Store.Load(path);
    }

    /// <summary>
    /// Reads <c>PendingSaves</c> of the editing screen.
    /// </summary>
    /// <param name="editing">The editing screen.</param>
    /// <returns>The task that completes when the last save is done.</returns>
    private static Task PendingSaves(EditingViewModel editing) =>
        (Task)typeof(EditingViewModel).GetProperty("PendingSaves", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(editing)!;

    /// <summary>
    /// Calls <c>TakeChangedPhotos</c> of the editing screen.
    /// </summary>
    /// <param name="editing">The editing screen.</param>
    /// <returns>The paths it returned.</returns>
    private static IReadOnlyCollection<string> TakeChangedPhotos(EditingViewModel editing) =>
        (IReadOnlyCollection<string>)typeof(EditingViewModel)
            .GetMethod("TakeChangedPhotos", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(editing, null)!;

    [Fact]
    public async Task test_TC_3_9_01_unedited_not_applied()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var cells = await OpenAsync(h, 2);
        var a = cells[0].Path;

        ShowSingle(h.Viewing, cells[0]);

        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, EditedFakeDecoder.Make(a)), "the original is shown");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(0, h.Counting.Count);
    }

    [Fact]
    public async Task test_TC_3_9_02_edited_shows_edit()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        var edit = Bright(1.0);
        h.Store.Save(a, edit);
        var cells = await OpenAsync(h, 2);

        ShowSingle(h.Viewing, cells[0]);

        var expected = Expected(h, a, edit);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, expected), "the edit is shown");
        AssertSame("CurrentImage", h.Viewing.CurrentImage, expected);
        Assert.False(Same(h.Viewing.CurrentImage, EditedFakeDecoder.Make(a)), "The shown image is the original");
    }

    [Fact]
    public async Task test_TC_3_9_03_grid_thumbnail_applied()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        var b = Path.Combine(Folder, "B.jpg");
        var edit = Bright(1.0);
        h.Store.Save(a, edit);
        var cells = await OpenAsync(h, 2);

        ShowAllRows(h.Viewing);

        var expectedA = Expected(h, a, edit);
        await TestWait.WaitUntilAsync(
            () => Same(cells[0].Thumbnail, expectedA) && Same(cells[1].Thumbnail, EditedFakeDecoder.Make(b)),
            "both thumbnails are shown");
        AssertSame("Thumbnail of A", cells[0].Thumbnail, expectedA);
        AssertSame("Thumbnail of B", cells[1].Thumbnail, EditedFakeDecoder.Make(b));
    }

    [Fact]
    public async Task test_TC_3_9_04_crop_and_rotate()
    {
        var h = Build(("A.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        var edit = PhotoEdit.Default with
        {
            Geometry = GeometrySettings.Default with
            {
                QuarterTurns = 1,
                Aspect = CropAspect.Square,
                Crop = new NormalizedRect(0.1, 0.1, 0.8, 0.8),
            },
        };
        h.Store.Save(a, edit);
        var cells = await OpenAsync(h, 1);

        ShowSingle(h.Viewing, cells[0]);

        var expected = Expected(h, a, edit);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, expected), "the cropped photo is shown");
        var shown = h.Viewing.CurrentImage!;
        Assert.True(shown.Width == shown.Height, "The shown image is " + shown.Width + "x" + shown.Height);
        Assert.True(shown.Width == expected.Width && shown.Height == expected.Height, "The size differs from Render");
    }

    [Fact]
    public async Task test_TC_3_9_05_back_from_editing_updates()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        var cells = await OpenAsync(h, 2);
        ShowAllRows(h.Viewing);
        ShowSingle(h.Viewing, cells[0]);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, EditedFakeDecoder.Make(a)), "the original is shown");

        await OpenEditingAsync(h, a);
        var saved = await ChangeContrastAsync(h, a);
        h.Shell.Back();

        Assert.Equal(40, saved.Adjustments.Contrast);
        var expected = Expected(h, a, saved);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, expected), "the new edit is shown");
        await TestWait.WaitUntilAsync(() => Same(cells[0].Thumbnail, expected), "the thumbnail of A shows the new edit");
        AssertSame("CurrentImage", h.Viewing.CurrentImage, expected);
        AssertSame("Thumbnail of A", cells[0].Thumbnail, expected);
    }

    [Fact]
    public async Task test_TC_3_9_06_back_before_autosave()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        var cells = await OpenAsync(h, 2);
        ShowSingle(h.Viewing, cells[0]);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, EditedFakeDecoder.Make(a)), "the original is shown");
        await OpenEditingAsync(h, a);

        h.Editing.Sliders[1].Value = 40;
        h.Shell.Back();

        await PendingSaves(h.Editing);
        var saved = h.Store.Load(a);
        Assert.Equal(40, saved.Adjustments.Contrast);
        var expected = Expected(h, a, saved);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, expected), "the last edit is shown");
        AssertSame("CurrentImage", h.Viewing.CurrentImage, expected);
    }

    [Fact]
    public async Task test_TC_3_9_07_only_changed_redrawn()
    {
        // First part: the list of changed photos, asked for straight from the editing screen.
        var first = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        await OpenAsync(first, 2);
        await OpenEditingAsync(first, a);
        await ChangeContrastAsync(first, a);
        await PendingSaves(first.Editing);

        var taken = TakeChangedPhotos(first.Editing);
        var again = TakeChangedPhotos(first.Editing);

        Assert.Equal(new[] { a }, taken.ToArray());
        Assert.Empty(again);

        // Second part: going back redraws A only, B is not asked for again.
        var second = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var cells = await OpenAsync(second, 2);
        var b = cells[1].Path;
        ShowAllRows(second.Viewing);
        await TestWait.WaitUntilAsync(
            () => second.Decoder.Requests.Any(r => r.Path == a && r.Edge == 320)
                  && second.Decoder.Requests.Any(r => r.Path == b && r.Edge == 320),
            "both thumbnails are asked for");
        await OpenEditingAsync(second, a);
        var saved = await ChangeContrastAsync(second, a);
        var before = second.Decoder.Requests.Count;

        second.Shell.Back();

        var expected = Expected(second, a, saved);
        await TestWait.WaitUntilAsync(() => Same(cells[0].Thumbnail, expected), "the thumbnail of A shows the new edit");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var after = second.Decoder.Requests.Skip(before).ToList();
        Assert.DoesNotContain(after, r => r.Path == b && r.Edge == 320);
    }

    [Fact]
    public async Task test_TC_3_9_08_batch_preset()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg), ("C.jpg", FileKind.Jpeg));
        var cells = await OpenAsync(h, 3);
        ShowAllRows(h.Viewing);
        await TestWait.WaitUntilAsync(() => cells.All(c => c.Thumbnail is not null), "the thumbnails are shown");
        h.Viewing.SelectCell(cells[0], false, false);
        h.Viewing.SelectCell(cells[1], true, false);

        h.Viewing.OpenBatchCommand.Execute(null);
        h.Viewing.SelectedBatchPreset = h.Viewing.BatchPresets.First(p => p.Name == "Đen trắng");
        h.Viewing.BatchStrength = 100;
        await h.Viewing.ApplyBatchCommand.ExecuteAsync(null);

        await TestWait.WaitUntilAsync(() => IsGray(cells[0].Thumbnail) && IsGray(cells[1].Thumbnail), "A and B are black and white");
        Assert.True(IsGray(cells[0].Thumbnail), "Thumbnail of A is not black and white");
        Assert.True(IsGray(cells[1].Thumbnail), "Thumbnail of B is not black and white");

        await h.Viewing.UndoBatchCommand.ExecuteAsync(null);

        await TestWait.WaitUntilAsync(
            () => Same(cells[0].Thumbnail, EditedFakeDecoder.Make(cells[0].Path))
                  && Same(cells[1].Thumbnail, EditedFakeDecoder.Make(cells[1].Path)),
            "A and B are as before");
    }

    [Theory]
    [InlineData("vi", "Trong", "Chiều ấm", "Phai", "Đen trắng")]
    [InlineData("en", "Clear", "Warm", "Faded", "B&W")]
    public async Task test_built_in_preset_names_follow_language(string language, params string[] names)
    {
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
            var cells = await OpenAsync(h, 2);
            h.Viewing.SelectCell(cells[0], false, false);
            h.Viewing.SelectCell(cells[1], true, false);

            h.Viewing.OpenBatchCommand.Execute(null);

            Assert.Equal(names, h.Viewing.BatchPresets.Select(p => p.Name));
            h.Viewing.SelectedBatchPreset = h.Viewing.BatchPresets[1];
            await h.Viewing.ApplyBatchCommand.ExecuteAsync(null);
            Assert.Contains(names[1], h.Viewing.BatchMessage, StringComparison.Ordinal);
            await OpenEditingAsync(h, cells[0].Path);
            Assert.Equal(names, h.Shell.Editing.Presets.Select(p => p.Name));
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    [Fact]
    public async Task test_new_preset_cannot_take_a_translated_built_in_name()
    {
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
            var h = Build(("A.jpg", FileKind.Jpeg));
            var cells = await OpenAsync(h, 1);
            await OpenEditingAsync(h, cells[0].Path);
            await ChangeContrastAsync(h, cells[0].Path);
            var editing = h.Shell.Editing;
            editing.SavePresetCommand.Execute(null);
            editing.PresetName = " clear ";

            editing.ConfirmPresetNameCommand.Execute(null);

            await TestWait.WaitUntilAsync(() => editing.HasPresetNameError, "the name is refused");
            Assert.True(editing.IsNamingPreset);
            Assert.Equal(4, editing.Presets.Count);
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    /// <summary>
    /// Tells whether every pixel of an image has equal red, green and blue.
    /// </summary>
    /// <param name="image">The image; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the image is not <see langword="null"/> and has no colour.</returns>
    private static bool IsGray(PixelImage? image)
    {
        if (image is null)
        {
            return false;
        }

        for (var i = 0; i + 3 < image.Bgra.Length; i += 4)
        {
            if (image.Bgra[i] != image.Bgra[i + 1] || image.Bgra[i + 1] != image.Bgra[i + 2])
            {
                return false;
            }
        }

        return true;
    }

    [Fact]
    public async Task test_TC_3_9_09_back_to_original()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        h.Store.Save(a, Bright(1.0));
        var cells = await OpenAsync(h, 2);
        ShowSingle(h.Viewing, cells[0]);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, Expected(h, a, Bright(1.0))), "the edit is shown");
        await OpenEditingAsync(h, a);

        h.Editing.ResetCommand.Execute(null);
        await TestWait.WaitUntilAsync(() => h.Store.Load(a) == PhotoEdit.Default, "the reset is saved");
        h.Shell.Back();

        var original = EditedFakeDecoder.Make(a);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, original), "the original is shown");
        AssertSame("CurrentImage", h.Viewing.CurrentImage, original);
    }

    [Fact]
    public async Task test_TC_3_9_10_source_file_unchanged()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        var before = SHA256.HashData(File.ReadAllBytes(a));
        var cells = await OpenAsync(h, 2);
        ShowAllRows(h.Viewing);
        ShowSingle(h.Viewing, cells[0]);
        await OpenEditingAsync(h, a);
        var saved = await ChangeContrastAsync(h, a);
        h.Shell.Back();
        var expected = Expected(h, a, saved);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, expected), "the new edit is shown");

        var after = SHA256.HashData(File.ReadAllBytes(a));

        Assert.Equal(Convert.ToHexString(before), Convert.ToHexString(after));
    }

    [Fact]
    public async Task test_TC_3_9_11_broken_edit_file()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg));
        var a = Path.Combine(Folder, "A.jpg");
        var editFile = Path.Combine(Folder, ".photo", "edits", "A.jpg.json").Replace('\\', '/');
        h.Files.Files[editFile] = "\u0001 not json {{{ ÿ";
        var cells = await OpenAsync(h, 2);

        ShowSingle(h.Viewing, cells[0]);

        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, EditedFakeDecoder.Make(a)), "the original is shown");
        Assert.Equal(string.Empty, h.Viewing.CurrentMessage);
        Assert.Equal(string.Empty, h.Viewing.StatusMessage);
    }

    [Fact]
    public async Task test_TC_3_9_12_not_jpeg()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("P.png", FileKind.OtherImage));
        var p = Path.Combine(Folder, "P.png");
        var cells = await OpenAsync(h, 2);
        var png = cells.First(c => c.Path == p);

        ShowSingle(h.Viewing, png);

        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, EditedFakeDecoder.Make(p)), "the picture is shown as before");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(h.Store.Loads, path => path == p);
        Assert.Equal(0, h.Counting.Count);
    }

    [Fact]
    public async Task test_TC_3_9_13_stepping_back_does_not_render_again()
    {
        var h = Build(("A.jpg", FileKind.Jpeg), ("B.jpg", FileKind.Jpeg), ("C.jpg", FileKind.Jpeg));
        var edit = Bright(1.0);
        foreach (var name in new[] { "A.jpg", "B.jpg", "C.jpg" })
        {
            h.Store.Save(Path.Combine(Folder, name), edit);
        }

        var cells = await OpenAsync(h, 3);
        var second = Expected(h, cells[1].Path, edit);
        var third = Expected(h, cells[2].Path, edit);
        ShowSingle(h.Viewing, cells[1]);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, second), "photo 2 is shown");

        h.Viewing.NextCommand.Execute(null);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, third), "photo 3 is shown");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var rendered = h.Counting.Count;

        h.Viewing.PreviousCommand.Execute(null);
        await TestWait.WaitUntilAsync(() => Same(h.Viewing.CurrentImage, second), "photo 2 is shown again");
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.Equal(rendered, h.Counting.Count);
    }
}
