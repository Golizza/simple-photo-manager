using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.App;

/// <summary>
/// The viewing screen: folder tree, the virtualized grid of thumbnails, and one photo alone.
/// </summary>
/// <remarks>
/// The code-behind tells the view model the width of the grid, reports which rows are built on screen, turns keys
/// into commands, follows the path of a drag selection and scrolls while it is dragged near an edge, and does the pure
/// display work of the photo shown alone: fit, zoom around the pointer and drag.
/// </remarks>
internal sealed partial class ViewingView : UserControl
{
    /// <summary>
    /// How far the pointer must move with the left button down before a press becomes a drag selection, in
    /// device-independent pixels; a shorter move stays a click.
    /// </summary>
    private const double _DragThreshold = 4;

    /// <summary>
    /// The band along the top and bottom of the grid where a drag selection scrolls, in device-independent pixels.
    /// </summary>
    private const double _AutoScrollEdge = 24;

    /// <summary>
    /// How far past the start of the scrolling band the pointer must be for the fastest scrolling, in
    /// device-independent pixels.
    /// </summary>
    private const double _AutoScrollRamp = 100;

    /// <summary>
    /// The time in which the fastest scrolling of a drag selection moves one row, in milliseconds.
    /// </summary>
    private const double _AutoScrollRowTime = 100;

    /// <summary>
    /// How often a drag selection near an edge scrolls.
    /// </summary>
    private static readonly TimeSpan _AutoScrollTick = TimeSpan.FromMilliseconds(30);

    /// <summary>
    /// Scrolls the grid while a drag selection is near or past its top or bottom edge.
    /// </summary>
    private readonly DispatcherTimer _autoScrollTimer;

    /// <summary>
    /// Where the left button went down in the content of the grid; <see langword="null"/> when no press waits and no
    /// drag selection is going on.
    /// </summary>
    private Point? _selectStart;

    /// <summary>
    /// The last pointer position during a press or drag selection, relative to the scroll viewer of the grid.
    /// </summary>
    private Point _selectPointerPosition;

    /// <summary>
    /// The point of the content of the grid handled last during a drag selection; the next path starts there.
    /// </summary>
    private Point _selectLast;

    /// <summary>
    /// Whether the press has moved far enough to be a drag selection.
    /// </summary>
    private bool _selecting;

    /// <summary>
    /// Whether the drag selection adds to the choice it began with (Ctrl or Shift held at the press).
    /// </summary>
    private bool _selectAdd;

    /// <summary>
    /// The pointer captured by the grid during a drag selection; <see langword="null"/> otherwise.
    /// </summary>
    private IPointer? _selectPointer;

    /// <summary>
    /// The position in the grid of the first cell of the top row on screen, kept at the top when the layout changes.
    /// </summary>
    private int _topCellIndex;

    /// <summary>
    /// Set from a change of the layout of the grid until the top cell is scrolled back to the top.
    /// </summary>
    private bool _restoringTop;
    /// <summary>
    /// The smallest zoom, where 1 is one pixel of the photo in the file per screen pixel.
    /// </summary>
    private const double _MinZoom = 0.1;

    /// <summary>
    /// The largest zoom, where 1 is one pixel of the photo in the file per screen pixel.
    /// </summary>
    private const double _MaxZoom = 8;

    /// <summary>
    /// How much one notch of the mouse wheel zooms.
    /// </summary>
    private const double _WheelStep = 1.2;

    /// <summary>
    /// How much the zoom buttons zoom.
    /// </summary>
    private const double _ButtonStep = 1.25;

    /// <summary>
    /// The margin kept around a fitted photo inside the photo area (ui-spec §6), in device-independent pixels.
    /// </summary>
    private const double _StagePadding = 24;

    /// <summary>
    /// The width of the thin frame drawn around the photo (ui-spec §4), in device-independent pixels.
    /// </summary>
    private const double _FrameWidth = 1;

    private readonly Dictionary<Control, ViewingRow> _rowOfContainer = [];
    private ViewingViewModel? _viewModel;
    private TopLevel? _topLevel;

    private PixelImage? _image;
    private ViewingPhotoCell? _imageCell;
    private double _scale;
    private Point _offset;
    private bool _zoomed;
    private bool _pendingActualSize;
    private Point? _dragStart;
    private Point _dragOffset;

    /// <summary>
    /// Creates the view from its markup and follows the grid size, its built rows and the stage of the single photo.
    /// </summary>
    public ViewingView()
    {
        InitializeComponent();
        _autoScrollTimer = new DispatcherTimer { Interval = _AutoScrollTick };
        _autoScrollTimer.Tick += (_, _) => _AutoScroll();
        RowsControl.SizeChanged += (_, _) => _UpdateGridWidth();
        GridScroll.PointerPressed += _OnGridPointerPressed;
        GridScroll.PointerMoved += _OnGridPointerMoved;
        GridScroll.PointerReleased += _OnGridPointerReleased;
        GridScroll.PointerCaptureLost += (_, _) => _OnGridCaptureLost();
        GridScroll.ScrollChanged += (_, _) => _OnGridScrollChanged();
        RowsControl.ContainerPrepared += _OnContainerPrepared;
        RowsControl.ContainerClearing += _OnContainerClearing;
        Stage.SizeChanged += (_, _) => _OnStageSizeChanged();
        Stage.PointerWheelChanged += _OnStageWheel;
        Stage.PointerPressed += _OnStagePointerPressed;
        Stage.PointerMoved += _OnStagePointerMoved;
        Stage.PointerReleased += _OnStagePointerReleased;
        Stage.PointerCaptureLost += (_, _) => _dragStart = null;
    }

    /// <summary>
    /// Gets the zoom shown now, where 1 is one pixel of the photo in the file per screen pixel.
    /// </summary>
    private double _Zoom => _scale * _Scaling / _SourceScale;

    /// <summary>
    /// Gets how many pixels of the photo in the file one pixel of the decoded image stands for; 1 when not known.
    /// </summary>
    private double _SourceScale =>
        _viewModel?.CurrentSourceScale is double scale && double.IsFinite(scale) && scale > 0 ? scale : 1;

    /// <summary>
    /// Gets how many screen pixels make one device-independent pixel.
    /// </summary>
    private double _Scaling => _topLevel?.RenderScaling ?? 1;

    /// <summary>
    /// Gets the middle of the stage, the point the zoom buttons and the Z key zoom around.
    /// </summary>
    private Point _StageCenter => new(Stage.Bounds.Width / 2, Stage.Bounds.Height / 2);

    /// <inheritdoc/>
    /// <remarks>Follows the cell size and the photo of the new view model.</remarks>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= _OnViewModelPropertyChanged;
        }

        _rowOfContainer.Clear();
        _viewModel = DataContext as ViewingViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += _OnViewModelPropertyChanged;
            _UpdateGridWidth();
            _OnImageChanged();
        }
    }

    /// <inheritdoc/>
    /// <remarks>Listens to the keys of the whole window, so they work wherever the focus is.</remarks>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, _OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    /// <inheritdoc/>
    /// <remarks>Stops listening to the keys of the window.</remarks>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, _OnWindowKeyDown);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Tries again to open a folder of the tree that could not be reached, when it is clicked while already chosen;
    /// a click on another folder only chooses it, through the binding of the selected item.
    /// </summary>
    /// <param name="sender">The row of the folder in the tree.</param>
    /// <param name="e">The tap.</param>
    private void _OnFolderTapped(object? sender, TappedEventArgs e)
    {
        if (_viewModel is { } viewModel
            && sender is Control { DataContext: FolderNode node }
            && ReferenceEquals(node, viewModel.SelectedFolder))
        {
            viewModel.RetryFolderCommand.Execute(node);
        }
    }

    /// <summary>
    /// Opens the menu of a folder of the tree only for the shared folders the user added, the only ones it applies to.
    /// </summary>
    /// <param name="sender">The menu.</param>
    /// <param name="e">Lets the opening be cancelled.</param>
    private void _OnFolderMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu { DataContext: FolderNode { IsNetworkLocation: true } })
        {
            e.Cancel = true;
        }
    }

    /// <summary>
    /// Takes the shared folder whose menu was opened out of the tree; nothing is deleted on the NAS.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">The click.</param>
    private void _OnRemoveNetworkLocationClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: FolderNode node })
        {
            _viewModel?.RemoveNetworkLocationCommand.Execute(node);
        }
    }

    /// <summary>
    /// Chooses the photo whose menu is opening, unless it is already among the chosen photos.
    /// </summary>
    /// <param name="sender">The context menu of a cell.</param>
    /// <param name="e">The opening, never cancelled.</param>
    private void _OnCellMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu { DataContext: ViewingPhotoCell cell })
        {
            _viewModel?.SelectForContextMenu(cell);
        }
    }

    /// <summary>
    /// Opens the "Open with" box of Windows for the photo whose menu was used.
    /// </summary>
    /// <param name="sender">The menu item, in the menu of a cell or of the photo shown alone.</param>
    /// <param name="e">The click.</param>
    private void _OnOpenWithClick(object? sender, RoutedEventArgs e) =>
        _viewModel?.OpenWithCommand.Execute(_MenuCell(sender));

    /// <summary>
    /// Copies the image of the photo whose menu was used to the clipboard.
    /// </summary>
    /// <param name="sender">The menu item, in the menu of a cell or of the photo shown alone.</param>
    /// <param name="e">The click.</param>
    private void _OnCopyImageClick(object? sender, RoutedEventArgs e) =>
        _viewModel?.CopyImageCommand.Execute(_MenuCell(sender));

    /// <summary>
    /// Shows the information panel of the photo whose menu was used, opening it first from the grid.
    /// </summary>
    /// <param name="sender">The menu item, in the menu of a cell or of the photo shown alone.</param>
    /// <param name="e">The click.</param>
    private void _OnShowInfoClick(object? sender, RoutedEventArgs e) =>
        _viewModel?.ShowInfoCommand.Execute(_MenuCell(sender));

    /// <summary>
    /// Finds the photo a menu item acts on.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <returns>
    /// The cell of the menu of a cell; <see langword="null"/> for the menu of the photo shown alone, so the command
    /// uses the current photo.
    /// </returns>
    private static ViewingPhotoCell? _MenuCell(object? sender) =>
        sender is Control { DataContext: ViewingPhotoCell cell } ? cell : null;

    /// <summary>
    /// Keeps the top cell on screen when the layout of the grid changes, and follows the photo shown alone.
    /// </summary>
    /// <param name="sender">The view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ViewingViewModel.CellSize):
            case nameof(ViewingViewModel.ColumnCount):
                _KeepTopCellAfterLayout();
                break;
            case nameof(ViewingViewModel.CurrentImage):
                _OnImageChanged();
                break;
            case nameof(ViewingViewModel.CurrentSourceScale):
                // Reported just before a new image too; wait until that image is in place, then follow the new ratio.
                Dispatcher.UIThread.Post(_OnSourceScaleChanged, DispatcherPriority.Background);
                break;
            case nameof(ViewingViewModel.IsSingle):
                _OnSingleChanged();
                break;
            case nameof(ViewingViewModel.SelectedFolder):
            case nameof(ViewingViewModel.IsTreeShown):
                _BringSelectedFolderIntoView();
                break;
        }
    }

    /// <summary>
    /// Scrolls the folder tree so the chosen folder is on screen, once the tree has built the items of the folders
    /// just expanded. Does nothing while the tree is hidden; it runs again when the tree is shown.
    /// </summary>
    private void _BringSelectedFolderIntoView()
    {
        if (_viewModel is not { SelectedFolder: { } folder, IsTreeShown: true })
        {
            return;
        }

        // The items of folders expanded a moment ago only exist after the next layout pass.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_viewModel is { IsTreeShown: true } viewModel && ReferenceEquals(viewModel.SelectedFolder, folder))
                {
                    FolderTree.TreeContainerFromItem(folder)?.BringIntoView();
                }
            },
            DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Tells the view model the width of the grid, from which it works out the columns and the cell size.
    /// </summary>
    private void _UpdateGridWidth()
    {
        var width = RowsControl.Bounds.Width;
        if (_viewModel is null || width <= 0)
        {
            return;
        }

        _viewModel.SetGridWidth(width);
    }

    /// <summary>
    /// Scrolls the cell that was first in the top row back to the top once the grid is laid out again.
    /// </summary>
    private void _KeepTopCellAfterLayout()
    {
        if (_restoringTop)
        {
            return;
        }

        _restoringTop = true;
        var index = _topCellIndex;

        // The new rows only have their place after the next layout pass.
        Dispatcher.UIThread.Post(() => _RestoreTopCell(index), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Scrolls the grid so the row that holds a cell starts at the top of the grid.
    /// </summary>
    /// <param name="index">The position of the cell in the grid.</param>
    private void _RestoreTopCell(int index)
    {
        try
        {
            if (_viewModel is not { } viewModel || GridScroll.TranslatePoint(default, RowsControl) is not { } top)
            {
                return;
            }

            var row = index / Math.Max(1, viewModel.ColumnCount);
            var wanted = row * (viewModel.CellSize + ViewingViewModel.CellGap);
            var max = Math.Max(0, GridScroll.Extent.Height - GridScroll.Viewport.Height);
            var offset = row == 0 ? 0 : Math.Clamp(GridScroll.Offset.Y + (wanted - top.Y), 0, max);
            GridScroll.Offset = GridScroll.Offset.WithY(offset);
        }
        finally
        {
            _restoringTop = false;
            _topCellIndex = index;
        }
    }

    /// <summary>
    /// Follows the scrolling of the grid: remembers its top cell and moves the drag selection with the content.
    /// </summary>
    private void _OnGridScrollChanged()
    {
        if (_selecting)
        {
            // The content slides under the still pointer once the next layout pass moved it; the cells it slid over
            // are chosen then.
            Dispatcher.UIThread.Post(_UpdateDragSelection, DispatcherPriority.Loaded);
        }

        if (_restoringTop || _viewModel is not { } viewModel
            || GridScroll.TranslatePoint(default, RowsControl) is not { } top)
        {
            return;
        }

        var columns = Math.Max(1, viewModel.ColumnCount);
        var row = (int)Math.Floor(Math.Max(0, top.Y) / (viewModel.CellSize + ViewingViewModel.CellGap));

        // A cell still in the top row is kept as it is, so repeated resizes do not creep back to a row start.
        if (row != _topCellIndex / columns)
        {
            _topCellIndex = row * columns;
        }
    }

    /// <summary>
    /// Notes where the left mouse button went down in the grid; moving far enough turns the press into a drag
    /// selection.
    /// </summary>
    /// <param name="sender">The scroll viewer of the grid.</param>
    /// <param name="e">The pointer data, with the keys held.</param>
    private void _OnGridPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(GridScroll);
        if (_viewModel is not { IsSingle: false } || _selecting || e.Pointer.Type != PointerType.Mouse
            || !point.Properties.IsLeftButtonPressed || e.ClickCount > 1)
        {
            return;
        }

        var modifiers = e.KeyModifiers;
        _selectStart = e.GetPosition(RowsControl);
        _selectPointerPosition = point.Position;
        _selectAdd = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta)
                     || modifiers.HasFlag(KeyModifiers.Shift);
    }

    /// <summary>
    /// Starts the drag selection once the pointer moved far enough, and then follows the pointer with it.
    /// </summary>
    /// <param name="sender">The scroll viewer of the grid.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnGridPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_selectStart is not { } start || _viewModel is not { } viewModel)
        {
            return;
        }

        _selectPointerPosition = e.GetPosition(GridScroll);
        if (!_selecting)
        {
            if (!e.GetCurrentPoint(GridScroll).Properties.IsLeftButtonPressed)
            {
                _selectStart = null;
                return;
            }

            var moved = e.GetPosition(RowsControl) - start;
            if (Math.Sqrt((moved.X * moved.X) + (moved.Y * moved.Y)) <= _DragThreshold)
            {
                return;
            }

            // Capturing the pointer also keeps the cell under the press from seeing a tap on release.
            _selecting = true;
            _selectPointer = e.Pointer;
            _selectLast = start;
            viewModel.BeginDragSelection(_selectAdd);
            e.Pointer.Capture(GridScroll);
            _autoScrollTimer.Start();
        }

        _UpdateDragSelection();
        e.Handled = true;
    }

    /// <summary>
    /// Ends the drag selection, keeping the photos it chose; a press that never became a drag is left to the tap.
    /// </summary>
    /// <param name="sender">The scroll viewer of the grid.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnGridPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_selecting)
        {
            _selectStart = null;
            return;
        }

        _selectPointerPosition = e.GetPosition(GridScroll);
        _UpdateDragSelection();
        _EndDragSelection();
        e.Handled = true;
    }

    /// <summary>
    /// Ends the drag selection when the grid loses the pointer, for example when the window loses the focus; the
    /// photos chosen so far stay chosen.
    /// </summary>
    private void _OnGridCaptureLost()
    {
        if (_selecting)
        {
            _EndDragSelection();
        }
    }

    /// <summary>
    /// Chooses the cells on the path from the last point handled to the point of the content now under the pointer.
    /// </summary>
    /// <remarks>
    /// Passing the whole segment, not just the end point, keeps a fast move from skipping cells; the same call covers
    /// the content that scrolls under a still pointer.
    /// </remarks>
    private void _UpdateDragSelection()
    {
        if (!_selecting || _viewModel is not { } viewModel
            || GridScroll.TranslatePoint(_selectPointerPosition, RowsControl) is not { } end)
        {
            return;
        }

        var from = _selectLast;
        _selectLast = end;
        viewModel.SelectAlong(from.X, from.Y, end.X, end.Y);
    }

    /// <summary>
    /// Stops scrolling and lets go of the pointer.
    /// </summary>
    private void _EndDragSelection()
    {
        // Cleared first: letting go of the pointer raises the capture-lost event, which must find nothing to end.
        _selecting = false;
        _selectStart = null;
        _autoScrollTimer.Stop();
        var pointer = _selectPointer;
        _selectPointer = null;
        pointer?.Capture(null);
    }

    /// <summary>
    /// Scrolls the grid while the drag selection is near or past its top or bottom edge: faster the farther out the
    /// pointer is, at most about one row every 100 ms.
    /// </summary>
    private void _AutoScroll()
    {
        if (!_selecting || _viewModel is not { } viewModel)
        {
            _autoScrollTimer.Stop();
            return;
        }

        var y = _selectPointerPosition.Y;
        var bottomEdge = GridScroll.Bounds.Height - _AutoScrollEdge;
        var distance = y < _AutoScrollEdge ? _AutoScrollEdge - y : y > bottomEdge ? y - bottomEdge : 0;
        if (distance <= 0)
        {
            return;
        }

        var fastest = (viewModel.CellSize + ViewingViewModel.CellGap)
                      * _AutoScrollTick.TotalMilliseconds / _AutoScrollRowTime;
        var step = fastest * Math.Clamp(distance / _AutoScrollRamp, 0.1, 1) * (y < _AutoScrollEdge ? -1 : 1);
        var max = Math.Max(0, GridScroll.Extent.Height - GridScroll.Viewport.Height);
        var offset = Math.Clamp(GridScroll.Offset.Y + step, 0, max);
        if (offset != GridScroll.Offset.Y)
        {
            GridScroll.Offset = GridScroll.Offset.WithY(offset);
        }
    }

    /// <summary>
    /// Reports a row that was built on screen, so its thumbnails are decoded.
    /// </summary>
    /// <param name="sender">The list of rows.</param>
    /// <param name="e">The container and the position of its row.</param>
    private void _OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (_viewModel is null || e.Index < 0 || e.Index >= RowsControl.Items.Count
            || RowsControl.Items[e.Index] is not ViewingRow row)
        {
            return;
        }

        // A recycled container may still hold an older row.
        if (_rowOfContainer.Remove(e.Container, out var previous))
        {
            _viewModel.HideRow(previous);
        }

        _rowOfContainer[e.Container] = row;
        _viewModel.ShowRow(row);
    }

    /// <summary>
    /// Reports a row that is no longer built, so the decoding of its thumbnails is dropped.
    /// </summary>
    /// <param name="sender">The list of rows.</param>
    /// <param name="e">The container being cleared.</param>
    private void _OnContainerClearing(object? sender, ContainerClearingEventArgs e)
    {
        if (_rowOfContainer.Remove(e.Container, out var row))
        {
            _viewModel?.HideRow(row);
        }
    }

    /// <summary>
    /// Changes the chosen photos after a click on a cell: alone, Ctrl+click adds or removes, Shift+click a range.
    /// </summary>
    /// <param name="sender">The border of the cell.</param>
    /// <param name="e">The tap data, with the keys held.</param>
    private void _OnCellTapped(object? sender, TappedEventArgs e)
    {
        // The tick box handles its own click; a tap on it must not choose the cell alone afterwards.
        if (e.Source is Visual source && source.FindAncestorOfType<CheckBox>(includeSelf: true) is not null)
        {
            return;
        }

        if (sender is Control { DataContext: ViewingPhotoCell cell })
        {
            var modifiers = e.KeyModifiers;
            _viewModel?.SelectCell(
                cell,
                toggle: modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta),
                extend: modifiers.HasFlag(KeyModifiers.Shift));
            e.Handled = true;
        }
    }

    /// <summary>
    /// Adds the cell to the chosen photos or removes it, like Ctrl+click, from its tick box.
    /// </summary>
    /// <param name="sender">The tick box.</param>
    /// <param name="e">The click data.</param>
    private void _OnCellCheckClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ViewingPhotoCell cell })
        {
            _viewModel?.SelectCell(cell, toggle: true, extend: false);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Opens the double-clicked cell as one photo alone.
    /// </summary>
    /// <param name="sender">The border of the cell.</param>
    /// <param name="e">The tap data.</param>
    private void _OnCellDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ViewingPhotoCell cell })
        {
            _viewModel?.OpenPhoto(cell);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Scrolls the grid back to the last photo shown alone when going back to the grid.
    /// </summary>
    private void _OnSingleChanged()
    {
        if (_viewModel is not { IsSingle: false, CurrentCell: { } cell })
        {
            return;
        }

        var rows = _viewModel.Rows;
        for (var index = 0; index < rows.Count; index++)
        {
            if (rows[index].Cells.Contains(cell))
            {
                RowsControl.ScrollIntoView(index);
                return;
            }
        }
    }

    /// <summary>
    /// Turns the keys of the viewing screen into commands while one photo is shown alone: arrows, Page Up and Page
    /// Down, Home and End, F, E, Z, and I for the information panel, P for the "Pick" mark, Delete for the Recycle
    /// Bin. In the grid, Home, End, Page Up and Page Down scroll it.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The key data.</param>
    private void _OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        // Esc during a drag selection puts back the choice it began with.
        if (!e.Handled && e.Key == Key.Escape && _selecting)
        {
            _viewModel?.CancelDragSelection();
            _EndDragSelection();
            e.Handled = true;
            return;
        }

        // Ctrl+A in the grid chooses every photo shown; the "Chọn tất cả" button does the same with the mouse.
        if (!e.Handled && e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control
            && _viewModel is { IsSingle: false } grid && IsEffectivelyVisible
            && _topLevel?.FocusManager?.GetFocusedElement() is not TextBox)
        {
            _Execute(grid.SelectAllCommand);
            e.Handled = true;
            return;
        }

        // Home, End, Page Up and Page Down in the grid only scroll it; the choice of photos stays as it is.
        if (!e.Handled && e.KeyModifiers == KeyModifiers.None && _viewModel is { IsSingle: false } scrolled
            && IsEffectivelyVisible && _topLevel?.FocusManager?.GetFocusedElement() is not TextBox
            && _ScrollGridByKey(scrolled, e.Key))
        {
            e.Handled = true;
            return;
        }

        if (e.Handled || e.KeyModifiers != KeyModifiers.None || _viewModel is not { IsSingle: true } viewModel
            || !IsEffectivelyVisible || _topLevel?.FocusManager?.GetFocusedElement() is TextBox)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
            case Key.PageUp:
                _Execute(viewModel.PreviousCommand);
                break;
            case Key.Right:
            case Key.PageDown:
                _Execute(viewModel.NextCommand);
                break;
            case Key.Home:
                _Execute(viewModel.FirstPhotoCommand);
                break;
            case Key.End:
                _Execute(viewModel.LastPhotoCommand);
                break;
            case Key.F:
                _Execute(viewModel.ToggleFullScreenCommand);
                break;
            case Key.E:
                _Execute(viewModel.EditCommand);
                break;
            case Key.Z:
                _ToggleActualSize();
                break;
            case Key.I:
                _Execute(viewModel.ToggleInfoCommand);
                break;
            case Key.P:
                _Execute(viewModel.TogglePickCommand);
                break;
            case Key.Delete:
                _Execute(viewModel.DeleteCommand);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>
    /// Scrolls the grid for Home, End, Page Up or Page Down: to the top, to the bottom, or by one page of rows.
    /// </summary>
    /// <param name="viewModel">The view model, which gives the number of rows in a page.</param>
    /// <param name="key">The key that was pressed.</param>
    /// <returns><see langword="true"/> when the key is one of the four scrolling keys.</returns>
    private bool _ScrollGridByKey(ViewingViewModel viewModel, Key key)
    {
        var max = Math.Max(0, GridScroll.Extent.Height - GridScroll.Viewport.Height);
        var page = viewModel.PageRows(GridScroll.Viewport.Height) * (viewModel.CellSize + ViewingViewModel.CellGap);
        double offset;
        switch (key)
        {
            case Key.Home:
                offset = 0;
                break;
            case Key.End:
                offset = max;
                break;
            case Key.PageUp:
                offset = Math.Clamp(GridScroll.Offset.Y - page, 0, max);
                break;
            case Key.PageDown:
                offset = Math.Clamp(GridScroll.Offset.Y + page, 0, max);
                break;
            default:
                return false;
        }

        GridScroll.Offset = GridScroll.Offset.WithY(offset);
        return true;
    }

    /// <summary>
    /// Runs a command when it can run.
    /// </summary>
    /// <param name="command">The command of the view model.</param>
    private static void _Execute(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <summary>
    /// Zooms out around the middle of the stage.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The click data.</param>
    private void _OnZoomOutClick(object? sender, RoutedEventArgs e) => _ZoomAt(_Zoom / _ButtonStep, _StageCenter);

    /// <summary>
    /// Zooms in around the middle of the stage.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The click data.</param>
    private void _OnZoomInClick(object? sender, RoutedEventArgs e) => _ZoomAt(_Zoom * _ButtonStep, _StageCenter);

    /// <summary>
    /// Switches between fit to screen and 100%.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The click data.</param>
    private void _OnFitClick(object? sender, RoutedEventArgs e) => _ToggleActualSize();

    /// <summary>
    /// Fits the photo to the screen when zoomed, or shows it at 100% around the middle of the stage.
    /// </summary>
    private void _ToggleActualSize()
    {
        if (_image is null)
        {
            return;
        }

        if (_zoomed)
        {
            _Fit();
            return;
        }

        // Only a whole image can be shown at a true 100%; finish the zoom once it is decoded.
        _pendingActualSize = _viewModel?.IsFullResolution != true;
        _ZoomAt(1, _StageCenter);
    }

    /// <summary>
    /// Zooms with the mouse wheel; the point under the pointer stays still.
    /// </summary>
    /// <param name="sender">The stage.</param>
    /// <param name="e">The wheel data.</param>
    private void _OnStageWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_image is null || e.Delta.Y == 0)
        {
            return;
        }

        _pendingActualSize = false;
        _ZoomAt(_Zoom * Math.Pow(_WheelStep, e.Delta.Y), e.GetPosition(Stage));
        e.Handled = true;
    }

    /// <summary>
    /// Starts dragging the zoomed photo with the left button.
    /// </summary>
    /// <param name="sender">The stage.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnStagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_image is null || !_zoomed || !e.GetCurrentPoint(Stage).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragStart = e.GetPosition(Stage);
        _dragOffset = _offset;
        e.Pointer.Capture(Stage);
        e.Handled = true;
    }

    /// <summary>
    /// Moves the photo with the pointer while dragging.
    /// </summary>
    /// <param name="sender">The stage.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnStagePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start)
        {
            return;
        }

        _offset = _dragOffset + (e.GetPosition(Stage) - start);
        _Clamp();
        _Apply();
    }

    /// <summary>
    /// Ends dragging.
    /// </summary>
    /// <param name="sender">The stage.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnStagePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragStart is null)
        {
            return;
        }

        _dragStart = null;
        e.Pointer.Capture(null);
    }

    /// <summary>
    /// Keeps the photo fitted, or inside the stage when zoomed, after the stage changed size, and tells the view model
    /// the new size.
    /// </summary>
    private void _OnStageSizeChanged()
    {
        if (_zoomed)
        {
            _Clamp();
            _Apply();
        }
        else
        {
            _Fit();
        }

        _ReportViewport();
    }

    /// <summary>
    /// Shows the new photo fitted to the screen, or swaps in a sharper version of the same photo without moving it.
    /// </summary>
    private void _OnImageChanged()
    {
        var image = _viewModel?.CurrentImage;
        var cell = _viewModel?.CurrentCell;
        if (image is null)
        {
            _image = null;
            _dragStart = null;
            PhotoFrame.IsVisible = false;
            ZoomText.Text = string.Empty;
            if (!ReferenceEquals(cell, _imageCell))
            {
                // The next photo starts fitted, even when the previous one was zoomed.
                _imageCell = cell;
                _zoomed = false;
                _pendingActualSize = false;
            }

            return;
        }

        var previous = _image;
        var samePhoto = previous is not null && ReferenceEquals(cell, _imageCell);
        _image = image;
        _imageCell = cell;
        PhotoFrame.IsVisible = true;
        if (!samePhoto || !_zoomed)
        {
            _pendingActualSize = false;
            _Fit();
            return;
        }

        // Same size on screen, more pixels: the scale per pixel shrinks by the growth of the image, so the zoom of the
        // photo in the file stays as it was.
        _scale *= (double)previous!.Width / image.Width;
        if (_pendingActualSize && _viewModel?.IsFullResolution == true)
        {
            _pendingActualSize = false;
            _ZoomAt(1, _StageCenter);
            return;
        }

        // The zoom was measured on fewer pixels; with the real size it may now fall outside 10%–800%.
        if (_Zoom is < _MinZoom or > _MaxZoom)
        {
            _ZoomAt(_Zoom, _StageCenter);
            return;
        }

        _Clamp();
        _Apply();
    }

    /// <summary>
    /// Follows a new ratio between the photo in the file and the decoded image, for example once the size of the file
    /// is read after the photo is shown: refits a fitted photo, and keeps a zoomed one where it is on screen.
    /// </summary>
    private void _OnSourceScaleChanged()
    {
        if (_image is null)
        {
            return;
        }

        if (!_zoomed)
        {
            _Fit();
            return;
        }

        // The size on screen stays; only the zoom it stands for changed and may now fall outside 10%–800%.
        if (_Zoom is < _MinZoom or > _MaxZoom)
        {
            _ZoomAt(_Zoom, _StageCenter);
            return;
        }

        _Apply();
    }

    /// <summary>
    /// Fits the whole photo in the stage, inside its margin, never above 100% of the photo in the file, and centres it.
    /// </summary>
    private void _Fit()
    {
        _zoomed = false;
        var size = Stage.Bounds.Size;
        if (_image is null || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        // The margin is dropped on a stage too small to keep it, so the photo never vanishes.
        var width = size.Width > 4 * _StagePadding ? size.Width - (2 * _StagePadding) : size.Width;
        var height = size.Height > 4 * _StagePadding ? size.Height - (2 * _StagePadding) : size.Height;
        _scale = Math.Min(width / _image.Width, height / _image.Height);
        _scale = Math.Min(_scale, _SourceScale / _Scaling);

        _Clamp();
        _Apply();
        _ReportViewport();
    }

    /// <summary>
    /// Zooms to a level, keeping the point of the stage under <paramref name="anchor"/> still.
    /// </summary>
    /// <param name="zoom">The wanted zoom of the photo in the file; kept between 10% and 800%.</param>
    /// <param name="anchor">The point of the stage that must not move, in device-independent pixels.</param>
    private void _ZoomAt(double zoom, Point anchor)
    {
        if (_image is null || _scale <= 0)
        {
            return;
        }

        var scale = Math.Clamp(zoom, _MinZoom, _MaxZoom) * _SourceScale / _Scaling;
        _offset = anchor - ((anchor - _offset) * (scale / _scale));
        _scale = scale;
        var wasZoomed = _zoomed;
        _zoomed = true;
        _Clamp();
        _Apply();
        if (!wasZoomed)
        {
            _ReportViewport();
        }
    }

    /// <summary>
    /// Centres the photo on an axis where it is smaller than the stage, and keeps the stage covered on an axis where
    /// it is larger.
    /// </summary>
    private void _Clamp()
    {
        if (_image is null)
        {
            return;
        }

        var size = Stage.Bounds.Size;
        _offset = new Point(
            _Limit(_offset.X, _image.Width * _scale, size.Width),
            _Limit(_offset.Y, _image.Height * _scale, size.Height));
    }

    /// <summary>
    /// Places one axis of the photo in the stage.
    /// </summary>
    /// <param name="offset">The wanted position of the photo's edge.</param>
    /// <param name="content">The length of the photo on screen.</param>
    /// <param name="viewport">The length of the stage.</param>
    /// <returns>The allowed position.</returns>
    private static double _Limit(double offset, double content, double viewport) =>
        content <= viewport ? (viewport - content) / 2 : Math.Clamp(offset, viewport - content, 0);

    /// <summary>
    /// Moves and sizes the image control to the current zoom and position, and shows the zoom level.
    /// </summary>
    private void _Apply()
    {
        if (_image is null)
        {
            return;
        }

        PhotoImage.Width = _image.Width * _scale;
        PhotoImage.Height = _image.Height * _scale;

        // The frame sits just outside the photo, so the photo keeps its exact place and size.
        Canvas.SetLeft(PhotoFrame, _offset.X - _FrameWidth);
        Canvas.SetTop(PhotoFrame, _offset.Y - _FrameWidth);
        ZoomText.Text = string.Format(CultureInfo.CurrentCulture, Strings.Viewing_ZoomPercent, Math.Round(_Zoom * 100));
    }

    /// <summary>
    /// Tells the view model the size the photo is drawn at, so it decodes enough pixels.
    /// </summary>
    private void _ReportViewport()
    {
        var size = Stage.Bounds.Size;
        if (_viewModel is null || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        _viewModel.SetViewport((int)Math.Ceiling(Math.Max(size.Width, size.Height) * _Scaling), _zoomed);
    }
}
