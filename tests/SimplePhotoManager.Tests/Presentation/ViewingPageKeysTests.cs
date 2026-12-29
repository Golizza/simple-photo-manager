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

[Collection("AppData")]
public sealed class ViewingPageKeysTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-2-15-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Creates the temporary folder that holds the five photos.
    /// </summary>
    public ViewingPageKeysTests() => Directory.CreateDirectory(Path.Combine(_root, "Five"));

    private string Five => Path.Combine(_root, "Five");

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
    /// Builds the view model over a fake folder of photos A to E and shows that folder.
    /// </summary>
    /// <param name="picked">The file names to mark as picked before the folder is shown.</param>
    /// <returns>The view model with five cells.</returns>
    private async Task<ViewingViewModel> OpenFiveAsync(params string[] picked)
    {
        var folder = new SortFakePhotoFolder(_root);
        folder.AddFolder(
            Five,
            "ABCDE".Select((c, i) => (c + ".JPG", new DateTime(2026, 12, 21, 9, i, 0))).ToArray());
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(new MemoryAppDataFiles());
        services.AddSingleton<IAppPaths>(new FixedAppPaths { PicturesDirectory = Five });
        services.AddSingleton<IFileExplorer>(new RecordingFileExplorer());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(folder);
        services.AddSingleton<IImageDecoder>(new TreeFakeDecoder());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddPresentationModule();
        var provider = services.BuildServiceProvider();
        foreach (var name in picked)
        {
            provider.GetRequiredService<IPickStore>().Set(Five, name + ".JPG", true);
        }

        var vm = provider.GetRequiredService<ViewingViewModel>();
        vm.OpenFolder(Five);
        await TestWait.WaitUntilAsync(() => Cells(vm).Count == 5, "grid shows 5 cells");
        return vm;
    }

    /// <summary>
    /// Lists the cells of the grid in the order they are shown.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <returns>The cells.</returns>
    private static List<ViewingPhotoCell> Cells(ViewingViewModel vm) => vm.Rows.SelectMany(r => r.Cells).ToList();

    /// <summary>
    /// Shows the photo with a letter alone and waits until its image is there.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <param name="letter">The letter of the photo, such as <c>C</c>.</param>
    private static async Task ViewAsync(ViewingViewModel vm, string letter)
    {
        vm.OpenPhoto(Cells(vm).First(c => c.FileName == letter + ".JPG"));
        await TestWait.WaitUntilAsync(() => vm.CurrentImage is not null && vm.CurrentCell?.FileName == letter + ".JPG", "photo " + letter + " shown");
    }

    /// <summary>
    /// Waits until the photo with a letter is the one shown.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <param name="letter">The letter of the photo.</param>
    private static Task WaitShownAsync(ViewingViewModel vm, string letter) =>
        TestWait.WaitUntilAsync(() => vm.CurrentCell?.FileName == letter + ".JPG", "photo " + letter + " becomes the shown one");

    /// <summary>
    /// Lists the file names of the chosen cells of the grid.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <returns>The file names, in grid order.</returns>
    private static List<string> Chosen(ViewingViewModel vm) =>
        Cells(vm).Where(c => c.IsSelected).Select(c => c.FileName).ToList();

    [Fact]
    public async Task test_TC_2_15_01_first_photo()
    {
        var vm = await OpenFiveAsync();
        await ViewAsync(vm, "C");

        vm.FirstPhotoCommand.Execute(null);

        await WaitShownAsync(vm, "A");
        Assert.Contains("1 / 5", vm.PositionText);
    }

    [Fact]
    public async Task test_TC_2_15_02_last_photo()
    {
        var vm = await OpenFiveAsync();
        await ViewAsync(vm, "C");

        vm.LastPhotoCommand.Execute(null);

        await WaitShownAsync(vm, "E");
        Assert.Contains("5 / 5", vm.PositionText);
    }

    [Fact]
    public async Task test_TC_2_15_03_already_first()
    {
        var vm = await OpenFiveAsync();

        await ViewAsync(vm, "A");

        Assert.False(vm.FirstPhotoCommand.CanExecute(null));
        Assert.True(vm.LastPhotoCommand.CanExecute(null));
    }

    [Fact]
    public async Task test_TC_2_15_04_already_last()
    {
        var vm = await OpenFiveAsync();

        await ViewAsync(vm, "E");

        Assert.False(vm.LastPhotoCommand.CanExecute(null));
    }

    [Fact]
    public async Task test_TC_2_15_05_descending_order()
    {
        var vm = await OpenFiveAsync();
        vm.IsSortDescending = true;
        await TestWait.WaitUntilAsync(() => Cells(vm).Count == 5 && Cells(vm)[0].FileName == "E.JPG", "descending order");
        await ViewAsync(vm, "C");

        vm.FirstPhotoCommand.Execute(null);

        await WaitShownAsync(vm, "E");
    }

    [Fact]
    public async Task test_TC_2_15_06_picked_filter()
    {
        var vm = await OpenFiveAsync("B", "D");
        vm.IsPickedOnly = true;
        await TestWait.WaitUntilAsync(() => Cells(vm).Select(c => c.FileName).SequenceEqual(new[] { "B.JPG", "D.JPG" }), "only B and D");
        await ViewAsync(vm, "D");

        vm.FirstPhotoCommand.Execute(null);

        await WaitShownAsync(vm, "B");
    }

    [Fact]
    public async Task test_TC_2_15_07_grid_has_no_photo_commands()
    {
        var vm = await OpenFiveAsync();

        Assert.False(vm.IsSingle);
        Assert.False(vm.FirstPhotoCommand.CanExecute(null));
        Assert.False(vm.LastPhotoCommand.CanExecute(null));
    }

    [Fact]
    public async Task test_TC_2_15_08_rows_per_page()
    {
        var vm = await OpenFiveAsync();
        vm.SizeIndex = 1;
        vm.SetGridWidth(1000);

        Assert.Equal(244, vm.CellSize);
        Assert.Equal(2, vm.PageRows(800));
        Assert.Equal(1, vm.PageRows(200));
    }

    [Fact]
    public async Task test_TC_2_15_09_choice_is_kept()
    {
        var vm = await OpenFiveAsync();
        var cells = Cells(vm);
        vm.SelectCell(cells[1], false, false);
        vm.SelectCell(cells[3], true, false);
        Assert.Equal(new[] { "B.JPG", "D.JPG" }, Chosen(vm));
        await ViewAsync(vm, "C");

        vm.LastPhotoCommand.Execute(null);

        await WaitShownAsync(vm, "E");
        Assert.Equal(new[] { "B.JPG", "D.JPG" }, Chosen(vm));
    }
}
