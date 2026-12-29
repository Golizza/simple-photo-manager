using System.Collections.Concurrent;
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
/// An <see cref="IImageDecoder"/> that records the long edge of every request and answers with a one-pixel image.
/// </summary>
internal sealed class GridRecordingDecoder : ImageDecoderFake
{
    private readonly ConcurrentQueue<int?> _edges = new();

    /// <summary>
    /// Gets the long edges that were asked for, in the order of the requests.
    /// </summary>
    public IReadOnlyList<int?> Edges => _edges.ToArray();

    /// <inheritdoc/>
    public override Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct)
    {
        _edges.Enqueue(maxLongEdge);
        return Task.FromResult(new DecodeResult(new PixelImage(1, 1, new byte[4]), DecodeError.None));
    }
}

[Collection("AppData")]
public sealed class ViewingGridSelectTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-2-11-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Creates the temporary folder that holds the ten photos.
    /// </summary>
    public ViewingGridSelectTests() => Directory.CreateDirectory(Path.Combine(_root, "Grid"));

    private string Grid => Path.Combine(_root, "Grid");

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
    /// Builds the view model over a fake folder of ten photos and shows that folder.
    /// </summary>
    /// <param name="decoder">The decoder that the thumbnails use.</param>
    /// <returns>The view model with ten cells.</returns>
    private async Task<ViewingViewModel> OpenTenAsync(GridRecordingDecoder? decoder = null)
    {
        var folder = new SortFakePhotoFolder(_root);
        folder.AddFolder(
            Grid,
            Enumerable.Range(0, 10)
                .Select(i => ("P" + i.ToString("00") + ".JPG", new DateTime(2026, 12, 21, 9, i, 0)))
                .ToArray());
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(new MemoryAppDataFiles());
        services.AddSingleton<IAppPaths>(new FixedAppPaths { PicturesDirectory = Grid });
        services.AddSingleton<IFileExplorer>(new RecordingFileExplorer());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(folder);
        services.AddSingleton<IImageDecoder>(decoder ?? new GridRecordingDecoder());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(new DialogsFake());
        services.AddPresentationModule();
        var vm = services.BuildServiceProvider().GetRequiredService<ViewingViewModel>();

        vm.OpenFolder(Grid);
        await TestWait.WaitUntilAsync(() => Cells(vm).Count == 10, "grid shows 10 cells");
        return vm;
    }

    /// <summary>
    /// Lists the cells of the grid in the order they are shown.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <returns>The cells.</returns>
    private static List<ViewingPhotoCell> Cells(ViewingViewModel vm) => vm.Rows.SelectMany(r => r.Cells).ToList();

    /// <summary>
    /// Lists the positions in the grid of the chosen cells.
    /// </summary>
    /// <param name="vm">The view model.</param>
    /// <returns>The indexes of the chosen cells, ascending.</returns>
    private static List<int> Chosen(ViewingViewModel vm)
    {
        var cells = Cells(vm);
        return Enumerable.Range(0, cells.Count).Where(i => cells[i].IsSelected).ToList();
    }

    /// <summary>
    /// Sets the middle size (200) and the width 1000 that TC-2.11-01 uses.
    /// </summary>
    /// <param name="vm">The view model.</param>
    private static void Medium1000(ViewingViewModel vm)
    {
        vm.SizeIndex = 1;
        vm.SetGridWidth(1000);
    }

    [Fact]
    public async Task test_TC_2_11_01_even_grid_medium()
    {
        var vm = await OpenTenAsync();

        Medium1000(vm);

        Assert.Equal(4, vm.ColumnCount);
        Assert.Equal(244, vm.CellSize);
    }

    [Fact]
    public async Task test_TC_2_11_02_not_below_minimum_size()
    {
        var vm = await OpenTenAsync();

        vm.SizeIndex = 2;
        vm.SetGridWidth(1000);

        Assert.Equal(3, vm.ColumnCount);
        Assert.Equal(328, vm.CellSize);
        Assert.True(vm.CellSize >= 320, "CellSize is " + vm.CellSize);
    }

    [Fact]
    public async Task test_TC_2_11_03_narrower_than_one_cell()
    {
        var vm = await OpenTenAsync();

        vm.SizeIndex = 2;
        vm.SetGridWidth(200);

        Assert.Equal(1, vm.ColumnCount);
        Assert.Equal(200, vm.CellSize);
    }

    [Fact]
    public async Task test_TC_2_11_04_rows_and_cells_same_size()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);

        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal(2, vm.Rows[^1].Cells.Count);
        foreach (var cell in Cells(vm))
        {
            Assert.True(cell.Size == 244, cell.FileName + " has Size " + cell.Size);
        }

        foreach (var row in vm.Rows)
        {
            Assert.True(row.Height == 252, "A row has Height " + row.Height);
        }
    }

    [Fact]
    public async Task test_TC_2_11_05_decode_step()
    {
        var decoder = new GridRecordingDecoder();
        var vm = await OpenTenAsync(decoder);
        vm.SizeIndex = 1;

        vm.SetGridWidth(1000);
        foreach (var row in vm.Rows.ToList())
        {
            vm.ShowRow(row);
        }

        await TestWait.WaitUntilAsync(() => decoder.Edges.Count >= 10, "first decodes");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var afterFirst = decoder.Edges.Count;
        Assert.All(decoder.Edges, edge => Assert.Equal(320, edge));

        vm.SetGridWidth(1010);
        foreach (var row in vm.Rows.ToList())
        {
            vm.ShowRow(row);
        }

        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.Equal(afterFirst, decoder.Edges.Count);
        Assert.All(decoder.Edges, edge => Assert.Equal(320, edge));
    }

    /// <summary>
    /// TC-2.11-06 to 13 tested the rectangle API; the issue replaces them with TC-2.12-01 to 10, so this only checks the old API is gone.
    /// </summary>
    [Fact]
    public void test_TC_2_11_06_rect_api_replaced()
    {
        var methods = typeof(ViewingViewModel).GetMethods().Select(m => m.Name).ToList();

        Assert.DoesNotContain("SelectInRect", methods);
        Assert.DoesNotContain("BeginRectSelection", methods);
        Assert.DoesNotContain("CancelRectSelection", methods);
    }

    [Fact]
    public async Task test_TC_2_12_01_line_over_three_cells()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);

        vm.BeginDragSelection(false);
        vm.SelectAlong(122, 122, 626, 122);

        Assert.Equal(new[] { 0, 1, 2 }, Chosen(vm));
        Assert.Equal(3, vm.SelectedCount);
    }

    [Fact]
    public async Task test_TC_2_12_02_diagonal_only_cells_on_path()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);

        vm.BeginDragSelection(false);
        vm.SelectAlong(10, 10, 370, 370);

        Assert.Equal(new[] { 0, 5 }, Chosen(vm));
        Assert.Equal(2, vm.SelectedCount);
    }

    [Fact]
    public async Task test_TC_2_12_03_segments_add_up()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);

        vm.SelectAlong(122, 122, 122, 374);
        vm.SelectAlong(122, 374, 374, 374);

        Assert.Equal(new[] { 0, 4, 5 }, Chosen(vm));
    }

    [Fact]
    public async Task test_TC_2_12_04_backwards_keeps_choice()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);
        vm.BeginDragSelection(false);
        vm.SelectAlong(122, 122, 626, 122);

        vm.SelectAlong(626, 122, 122, 122);

        Assert.Equal(new[] { 0, 1, 2 }, Chosen(vm));
    }

    [Fact]
    public async Task test_TC_2_12_05_no_key_drops_old_choice()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);
        vm.SelectCell(Cells(vm)[9], false, false);

        vm.BeginDragSelection(false);
        vm.SelectAlong(122, 122, 130, 130);

        Assert.Equal(new[] { 0 }, Chosen(vm));
    }

    [Fact]
    public async Task test_TC_2_12_06_ctrl_shift_adds()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);
        vm.SelectCell(Cells(vm)[9], false, false);

        vm.BeginDragSelection(true);
        vm.SelectAlong(122, 122, 374, 122);

        Assert.Equal(new[] { 0, 1, 9 }, Chosen(vm));
    }

    [Fact]
    public async Task test_TC_2_12_07_inside_gap_only()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);

        vm.BeginDragSelection(false);
        vm.SelectAlong(246, 10, 249, 230);

        Assert.Empty(Chosen(vm));
    }

    [Fact]
    public async Task test_TC_2_12_08_escape_cancels()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);
        vm.SelectCell(Cells(vm)[9], false, false);

        vm.BeginDragSelection(false);
        vm.SelectAlong(0, 0, 1000, 0);
        vm.CancelDragSelection();

        Assert.Equal(new[] { 9 }, Chosen(vm));
    }

    [Fact]
    public async Task test_TC_2_12_09_outside_grid()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);

        vm.SelectAlong(122, 122, 2000, 122);

        Assert.Equal(new[] { 0, 1, 2, 3 }, Chosen(vm));
    }

    [Fact]
    public async Task test_TC_2_12_10_last_row_missing_cells()
    {
        var vm = await OpenTenAsync();
        Medium1000(vm);

        vm.SelectAlong(122, 626, 1000, 626);

        Assert.Equal(new[] { 8, 9 }, Chosen(vm));
    }
}
