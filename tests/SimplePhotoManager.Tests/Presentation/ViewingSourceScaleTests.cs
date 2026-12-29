using System.ComponentModel;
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
/// An <see cref="IImageDecoder"/> that knows the size of each photo by file name and answers with an image whose long
/// edge is the long edge asked for, or the whole photo when that is not smaller.
/// </summary>
internal sealed class SourceScaleDecoder : ImageDecoderFake
{
    private readonly Dictionary<string, (int Width, int Height)> _sizes;

    /// <summary>
    /// Initializes the fake.
    /// </summary>
    /// <param name="sizes">The size of the whole photo, in the orientation shown, for each file name.</param>
    public SourceScaleDecoder(Dictionary<string, (int Width, int Height)> sizes) => _sizes = sizes;

    /// <inheritdoc/>
    public override Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct)
    {
        var (width, height) = _sizes[Path.GetFileName(path)];
        var edge = maxLongEdge ?? int.MaxValue;
        var longEdge = Math.Max(width, height);
        if (edge < longEdge)
        {
            var factor = (double)edge / longEdge;
            width = Math.Max(1, (int)Math.Round(width * factor));
            height = Math.Max(1, (int)Math.Round(height * factor));
        }

        return Task.FromResult(new DecodeResult(new PixelImage(width, height, new byte[width * height * 4]), DecodeError.None));
    }
}

/// <summary>
/// An <see cref="IMetadataReader"/> that answers by file name.
/// </summary>
internal sealed class SourceScaleMetadataReader : IMetadataReader
{
    private readonly Dictionary<string, PhotoMetadata> _answers;

    /// <summary>
    /// Initializes the fake.
    /// </summary>
    /// <param name="answers">The information of each file name.</param>
    public SourceScaleMetadataReader(Dictionary<string, PhotoMetadata> answers) => _answers = answers;

    /// <inheritdoc/>
    public PhotoMetadata Read(Stream stream, string fileName) =>
        _answers.TryGetValue(fileName, out var metadata) ? metadata : new PhotoMetadata();
}

[Collection("AppData")]
public sealed class ViewingSourceScaleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-2-13-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photos.
    /// </summary>
    public ViewingSourceScaleTests() => Directory.CreateDirectory(Folder);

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
    /// Builds the app services over the fakes for one photo named <c>A.jpg</c>.
    /// </summary>
    /// <param name="decoded">The size of the whole photo in the orientation shown.</param>
    /// <param name="metadata">The information the reader gives for the photo.</param>
    /// <returns>The provider.</returns>
    private ServiceProvider Build((int Width, int Height) decoded, PhotoMetadata metadata)
    {
        File.WriteAllBytes(Path.Combine(Folder, "A.jpg"), Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray());
        var decoder = new SourceScaleDecoder(new() { ["A.jpg"] = decoded });
        var reader = new SourceScaleMetadataReader(new() { ["A.jpg"] = metadata });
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
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(new EditedFakePhotoFolder(Folder, [("A.jpg", FileKind.Jpeg)]));
        services.AddSingleton<IImageDecoder>(decoder);
        services.AddSingleton<IMetadataReader>(reader);
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddPresentationModule();
        var built = services.BuildServiceProvider();
        _providers.Add(built);
        return built;
    }

    /// <summary>
    /// Opens the folder, waits for the grid and returns the only cell.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <param name="shell">The shell that opens the folder.</param>
    /// <returns>The cell of <c>A.jpg</c>.</returns>
    private async Task<ViewingPhotoCell> OpenCellAsync(ViewingViewModel vm, ShellViewModel shell)
    {
        shell.OpenViewing(Folder);
        await TestWait.WaitUntilAsync(() => vm.Rows.SelectMany(r => r.Cells).Any(), "the grid lists the photo");
        return vm.Rows.SelectMany(r => r.Cells).First();
    }

    [Fact]
    public async Task test_TC_2_13_01_large_photo_small_version()
    {
        var provider = Build((6000, 4000), new PhotoMetadata { Width = 6000, Height = 4000 });
        var shell = provider.GetRequiredService<ShellViewModel>();
        var vm = shell.Viewing;
        var cell = await OpenCellAsync(vm, shell);

        vm.SetViewport(1500, false);
        vm.OpenPhoto(cell);

        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "the photo is shown");
        var shown = vm.CurrentImage!;
        Assert.Equal(1500, Math.Max(shown.Width, shown.Height));
        await TestWait.WaitUntilAsync(() => vm.CurrentSourceScale == 4, "CurrentSourceScale is 4");
        Assert.Equal(4, vm.CurrentSourceScale);
    }

    [Fact]
    public async Task test_TC_2_13_02_rotated_photo()
    {
        var provider = Build((4000, 6000), new PhotoMetadata { Width = 6000, Height = 4000, Orientation = 6 });
        var shell = provider.GetRequiredService<ShellViewModel>();
        var vm = shell.Viewing;
        var cell = await OpenCellAsync(vm, shell);

        vm.SetViewport(1500, false);
        vm.OpenPhoto(cell);

        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "the photo is shown");
        Assert.Equal(1000, vm.CurrentImage!.Width);
        Assert.Equal(1500, vm.CurrentImage.Height);
        await TestWait.WaitUntilAsync(() => vm.CurrentSourceScale == 4, "CurrentSourceScale is 4");
        Assert.Equal(4, vm.CurrentSourceScale);
    }

    [Fact]
    public async Task test_TC_2_13_03_full_resolution()
    {
        var provider = Build((3000, 2000), new PhotoMetadata { Width = 3000, Height = 2000 });
        var shell = provider.GetRequiredService<ShellViewModel>();
        var vm = shell.Viewing;
        var cell = await OpenCellAsync(vm, shell);
        vm.SetViewport(1000, false);
        vm.OpenPhoto(cell);
        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "the small version is shown");

        vm.SetViewport(1000, true);

        await TestWait.WaitUntilAsync(() => vm.IsFullResolution, "the photo is in full resolution");
        Assert.Equal(1, vm.CurrentSourceScale);
    }

    [Fact]
    public async Task test_TC_2_13_04_photo_smaller_than_viewport()
    {
        var provider = Build((800, 600), new PhotoMetadata { Width = 800, Height = 600 });
        var shell = provider.GetRequiredService<ShellViewModel>();
        var vm = shell.Viewing;
        var cell = await OpenCellAsync(vm, shell);

        vm.SetViewport(1500, false);
        vm.OpenPhoto(cell);

        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "the photo is shown");
        Assert.True(vm.IsFullResolution);
        Assert.Equal(1, vm.CurrentSourceScale);
    }

    [Fact]
    public async Task test_TC_2_13_05_no_size_in_info()
    {
        var provider = Build((1500, 1000), new PhotoMetadata());
        var shell = provider.GetRequiredService<ShellViewModel>();
        var vm = shell.Viewing;
        var cell = await OpenCellAsync(vm, shell);

        vm.SetViewport(500, false);
        vm.OpenPhoto(cell);

        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "the photo is shown");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(1, vm.CurrentSourceScale);
    }

    [Fact]
    public async Task test_TC_2_13_06_edited_photo_with_crop()
    {
        var provider = Build((6000, 4000), new PhotoMetadata { Width = 6000, Height = 4000 });
        var photo = Path.Combine(Folder, "A.jpg");
        provider.GetRequiredService<IEditStore>().Save(
            photo,
            PhotoEdit.Default with
            {
                Geometry = GeometrySettings.Default with
                {
                    Aspect = CropAspect.Square,
                    Crop = new NormalizedRect(1.0 / 6, 0, 2.0 / 3, 1),
                },
            });
        var shell = provider.GetRequiredService<ShellViewModel>();
        var vm = shell.Viewing;
        var cell = await OpenCellAsync(vm, shell);

        vm.SetViewport(1500, false);
        vm.OpenPhoto(cell);

        await TestWait.WaitUntilAsync(
            () => vm.CurrentImage is { } image && image.Width == image.Height,
            "the cropped photo is shown");
        await TestWait.WaitUntilAsync(() => vm.CurrentSourceScale == 4, "CurrentSourceScale is 4");
        Assert.Equal(4, vm.CurrentSourceScale);
    }

    [Fact]
    public async Task test_TC_2_13_07_scale_reported_before_image()
    {
        var provider = Build((6000, 4000), new PhotoMetadata { Width = 6000, Height = 4000 });
        var shell = provider.GetRequiredService<ShellViewModel>();
        var vm = shell.Viewing;
        var cell = await OpenCellAsync(vm, shell);
        var events = new List<string>();
        var gate = new object();
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            lock (gate)
            {
                events.Add(e.PropertyName ?? string.Empty);
            }
        }

        vm.PropertyChanged += OnChanged;
        vm.SetViewport(1500, false);
        vm.OpenPhoto(cell);

        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null, "the photo is shown");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        vm.PropertyChanged -= OnChanged;
        string[] seen;
        lock (gate)
        {
            seen = events.ToArray();
        }

        var scaleAt = Array.IndexOf(seen, nameof(ViewingViewModel.CurrentSourceScale));
        var imageAt = Array.IndexOf(seen, nameof(ViewingViewModel.CurrentImage));
        Assert.True(imageAt >= 0, "CurrentImage was not reported: " + string.Join(", ", seen));
        Assert.True(scaleAt >= 0, "CurrentSourceScale was not reported: " + string.Join(", ", seen));
        Assert.True(scaleAt < imageAt, "CurrentImage was reported first: " + string.Join(", ", seen));
    }
}
