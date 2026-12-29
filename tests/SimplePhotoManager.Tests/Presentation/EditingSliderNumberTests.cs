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
using SkiaSharp;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

[Collection("AppData")]
public sealed class EditingSliderNumberTests : IDisposable
{
    private const double Tolerance = 1e-9;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-5-20-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photo.
    /// </summary>
    public EditingSliderNumberTests() => Directory.CreateDirectory(Folder);

    private string Folder => Path.Combine(_root, "Photos");

    private string PhotoPath => Path.Combine(Folder, "A.jpg");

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
    /// Builds the app services over in-memory fakes, writes the photo and opens the editing screen on it.
    /// </summary>
    /// <returns>The editing view model, ready, and the edit store.</returns>
    private async Task<(EditingViewModel Editing, IEditStore Store)> OpenAsync()
    {
        using (var bitmap = new SKBitmap(16, 16))
        {
            bitmap.Erase(new SKColor(128, 128, 128));
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
            File.WriteAllBytes(PhotoPath, data.ToArray());
        }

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
        services.AddSingleton<IImageDecoder>(new EditedFakeDecoder());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(new SaveOriginalDialogs(true));
        services.AddSingleton<IOriginalSaver>(
            provider => new SaveOriginalFakeSaver(provider.GetRequiredService<IEditStore>()));
        services.AddPresentationModule();
        var built = services.BuildServiceProvider();
        _providers.Add(built);
        var shell = built.GetRequiredService<ShellViewModel>();
        shell.OpenEditing(PhotoPath);
        await TestWait.WaitUntilAsync(() => shell.Editing.IsEditable, "the editing screen is ready");
        return (shell.Editing, built.GetRequiredService<IEditStore>());
    }

    [Fact]
    public async Task test_TC_5_20_01_round_up()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[0].Value = 0.33;
        Assert.Equal(0.35, editing.Sliders[0].Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_02_round_down()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[0].Value = 0.32;
        Assert.Equal(0.30, editing.Sliders[0].Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_03_out_of_range_to_limit()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[0].Value = 2.7;
        Assert.Equal(2.0, editing.Sliders[0].Value, Tolerance);
        editing.Sliders[0].Value = -3;
        Assert.Equal(-2.0, editing.Sliders[0].Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_04_midpoint_away_from_zero()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[1].Value = 12.5;
        Assert.Equal(13, editing.Sliders[1].Value, Tolerance);
        editing.Sliders[1].Value = -12.5;
        Assert.Equal(-13, editing.Sliders[1].Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_05_out_of_range_unsigned()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[1].Value = 150;
        editing.Sliders[7].Value = -5;
        Assert.Equal(100, editing.Sliders[1].Value, Tolerance);
        Assert.Equal(0, editing.Sliders[7].Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_06_straighten()
    {
        var (editing, _) = await OpenAsync();
        editing.StartCropCommand.Execute(null);
        await TestWait.WaitUntilAsync(() => editing.IsCropping, "the crop mode is on");
        editing.StraightenSlider.Value = 3.14;
        Assert.Equal(3.1, editing.StraightenSlider.Value, Tolerance);
        editing.StraightenSlider.Value = 20;
        Assert.Equal(15, editing.StraightenSlider.Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_07_nan_keeps_old_value()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[1].Value = 20;
        editing.Sliders[1].Value = double.NaN;
        Assert.Equal(20, editing.Sliders[1].Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_08_preset_strength()
    {
        var (editing, _) = await OpenAsync();
        editing.PresetStrength = 120;
        Assert.Equal(100, editing.PresetStrength, Tolerance);
        editing.PresetStrength = 33.6;
        Assert.Equal(34, editing.PresetStrength, Tolerance);
        editing.PresetStrength = -1;
        Assert.Equal(0, editing.PresetStrength, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_09_normalized_value_in_edit()
    {
        var (editing, store) = await OpenAsync();
        editing.Sliders[1].Value = 12.5;
        await TestWait.WaitUntilAsync(() => store.Load(PhotoPath) != PhotoEdit.Default, "the edit is saved");
        Assert.Equal(13, store.Load(PhotoPath).Adjustments.Contrast);
    }

    [Fact]
    public async Task test_TC_5_20_10_one_assignment_one_undo_step()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[1].Value = 12.5;
        editing.UndoCommand.Execute(null);
        Assert.Equal(0, editing.Sliders[1].Value, Tolerance);
        Assert.False(editing.UndoCommand.CanExecute(null), "Undo can go back more than one step");
    }

    [Fact]
    public async Task test_TC_5_20_11_number_format()
    {
        var (editing, _) = await OpenAsync();
        Assert.Equal("0.00", editing.Sliders[0].NumberFormat);
        Assert.Equal("0", editing.Sliders[1].NumberFormat);
        Assert.Equal("0.0", editing.StraightenSlider.NumberFormat);
    }

    [Fact]
    public async Task test_TC_5_20_12_exact_step_unchanged()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[0].Value = 1.0;
        editing.Sliders[1].Value = 40;
        Assert.Equal(1.0, editing.Sliders[0].Value, Tolerance);
        Assert.Equal(40, editing.Sliders[1].Value, Tolerance);
    }

    [Fact]
    public async Task test_TC_5_20_13_plus_minus_one_step_exact()
    {
        var (editing, _) = await OpenAsync();
        editing.Sliders[0].Value = 0.35;
        editing.Sliders[0].Value += editing.Sliders[0].Step;
        Assert.Equal(0.40, editing.Sliders[0].Value);
        editing.Sliders[1].Value = 100;
        editing.Sliders[1].Value += editing.Sliders[1].Step;
        Assert.Equal(100, editing.Sliders[1].Value, Tolerance);
    }
}
