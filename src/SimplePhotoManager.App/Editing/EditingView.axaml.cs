using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;
using NormalizedRect = SimplePhotoManager.Modules.Editing.NormalizedRect;

namespace SimplePhotoManager.App;

/// <summary>
/// The editing screen: the photo, the ten sliders, the preset strip, undo and redo, and the original shown while held.
/// </summary>
/// <remarks>
/// The code-behind draws the photo into two bitmaps used in turn, tells the view model the size of the stage and when
/// a slider or the preset intensity is pressed and released, focuses the preset name box when it opens, and turns
/// keys and the held "Ảnh gốc" button into view model actions. In crop mode it draws the crop frame over the photo
/// and turns drags of its sides, corners and inside into new frames.
/// </remarks>
internal sealed partial class EditingView : UserControl
{
    private EditingViewModel? _viewModel;
    private TopLevel? _topLevel;

    // Two bitmaps used in turn: the one not on screen is filled, then shown, so a frame is never drawn half copied.
    private WriteableBitmap? _front;
    private WriteableBitmap? _back;

    /// <summary>
    /// The cursors of the crop frame, made once per kind.
    /// </summary>
    private readonly Dictionary<StandardCursorType, Cursor> _cursors = [];

    /// <summary>
    /// The drag of the crop frame in progress: what is dragged, where the pointer was pressed and the frame then;
    /// <see langword="null"/> when nothing is dragged.
    /// </summary>
    private (_CropZone Zone, Point Start, NormalizedRect Rect)? _cropDrag;

    /// <summary>
    /// How close to a side or a corner of the crop frame, in device-independent pixels, the pointer grabs it.
    /// </summary>
    private const double _GrabDistance = 10;

    /// <summary>
    /// The smallest side of the crop frame while dragging, in device-independent pixels.
    /// </summary>
    private const double _MinCropSide = 32;

    /// <summary>
    /// The parts of the crop frame the pointer can drag.
    /// </summary>
    [Flags]
    private enum _CropZone
    {
        /// <summary>Nothing: the pointer is outside the frame.</summary>
        None = 0,

        /// <summary>The left side.</summary>
        Left = 1,

        /// <summary>The top side.</summary>
        Top = 2,

        /// <summary>The right side.</summary>
        Right = 4,

        /// <summary>The bottom side.</summary>
        Bottom = 8,

        /// <summary>The inside of the frame, which moves it whole.</summary>
        Move = 16,
    }

    /// <summary>
    /// Creates the view from its markup and follows the stage size, the sliders and the "Ảnh gốc" button.
    /// </summary>
    public EditingView()
    {
        InitializeComponent();
        Stage.SizeChanged += (_, _) =>
        {
            _ReportViewport();
            _LayoutCrop();
        };
        PhotoImage.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty)
            {
                _LayoutCrop();
            }
        };
        CropOverlay.PointerPressed += _OnCropPressed;
        CropOverlay.PointerMoved += _OnCropMoved;
        CropOverlay.PointerReleased += _OnCropReleased;
        CropOverlay.PointerCaptureLost += (_, _) => _cropDrag = null;

        // Sliders and buttons handle the pointer themselves, so listen before them and even when handled.
        SliderList.AddHandler(PointerPressedEvent, _OnSliderPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        SliderList.AddHandler(PointerReleasedEvent, _OnSliderReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        SliderList.AddHandler(PointerCaptureLostEvent, _OnSliderCaptureLost, RoutingStrategies.Bubble, handledEventsToo: true);

        // One drag of the preset intensity is one undo step too.
        StrengthSlider.AddHandler(PointerPressedEvent, _OnSliderPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        StrengthSlider.AddHandler(PointerReleasedEvent, _OnSliderReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        StrengthSlider.AddHandler(PointerCaptureLostEvent, _OnSliderCaptureLost, RoutingStrategies.Bubble, handledEventsToo: true);
        OriginalButton.AddHandler(PointerPressedEvent, _OnOriginalPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        OriginalButton.AddHandler(PointerReleasedEvent, _OnOriginalReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        OriginalButton.AddHandler(PointerCaptureLostEvent, _OnOriginalCaptureLost, RoutingStrategies.Bubble, handledEventsToo: true);
        OriginalButton.Click += _OnOriginalClick;
    }

    /// <inheritdoc/>
    /// <remarks>Follows the image of the new view model.</remarks>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= _OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as EditingViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += _OnViewModelPropertyChanged;
            _ShowImage();
            _ReportViewport();
        }
    }

    /// <inheritdoc/>
    /// <remarks>Listens to the keys of the whole window, so they work wherever the focus is.</remarks>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, _OnWindowKeyDown, RoutingStrategies.Tunnel);
        _topLevel?.AddHandler(KeyUpEvent, _OnWindowKeyUp, RoutingStrategies.Tunnel);
        _ReportViewport();
    }

    /// <inheritdoc/>
    /// <remarks>Stops listening to the keys of the window.</remarks>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, _OnWindowKeyDown);
        _topLevel?.RemoveHandler(KeyUpEvent, _OnWindowKeyUp);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Draws the new image of the view model.
    /// </summary>
    /// <param name="sender">The view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EditingViewModel.DisplayImage):
                _ShowImage();
                _LayoutCrop();
                break;
            case nameof(EditingViewModel.IsCropping):
                _cropDrag = null;
                _LayoutCrop();
                break;
            case nameof(EditingViewModel.CropRect):
                _LayoutCrop();
                break;
            case nameof(EditingViewModel.IsNamingPreset) when _viewModel is { IsNamingPreset: true }:
                // The box is shown in this layout pass; give it the keyboard once it can take the focus.
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    PresetNameBox.Focus();
                    PresetNameBox.SelectAll();
                });
                break;
        }
    }

    /// <summary>
    /// Gets where the photo is drawn on the stage: the bitmap fitted inside the image control and centred, as
    /// <see cref="Avalonia.Media.Stretch.Uniform"/> draws it.
    /// </summary>
    /// <returns>The rectangle of the photo in stage coordinates, or <see langword="null"/> when nothing is drawn.</returns>
    private Rect? _ImageRect()
    {
        var bounds = PhotoImage.Bounds;
        if (PhotoImage.Source is not { } source || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        var size = source.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return null;
        }

        // The image sits inside its frame, so its own bounds are not in stage coordinates.
        var origin = PhotoImage.TranslatePoint(default, Stage) ?? bounds.Position;
        var scale = Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
        var width = size.Width * scale;
        var height = size.Height * scale;
        return new Rect(
            origin.X + ((bounds.Width - width) / 2), origin.Y + ((bounds.Height - height) / 2), width, height);
    }

    /// <summary>
    /// Places the crop frame, its handles and the shade around it over the photo.
    /// </summary>
    private void _LayoutCrop()
    {
        if (_viewModel is not { IsCropping: true } viewModel || _ImageRect() is not { } image)
        {
            return;
        }

        var crop = viewModel.CropRect;
        var left = image.X + (crop.X * image.Width);
        var top = image.Y + (crop.Y * image.Height);
        var right = left + (crop.Width * image.Width);
        var bottom = top + (crop.Height * image.Height);
        var stage = CropOverlay.Bounds.Size;
        var stageWidth = Math.Max(stage.Width, right);
        var stageHeight = Math.Max(stage.Height, bottom);

        _Place(ShadeTop, 0, 0, stageWidth, top);
        _Place(ShadeBottom, 0, bottom, stageWidth, stageHeight - bottom);
        _Place(ShadeLeft, 0, top, left, bottom - top);
        _Place(ShadeRight, right, top, stageWidth - right, bottom - top);
        _Place(CropFrame, left, top, right - left, bottom - top);

        var half = HandleTopLeft.Width / 2;
        Canvas.SetLeft(HandleTopLeft, left - half);
        Canvas.SetTop(HandleTopLeft, top - half);
        Canvas.SetLeft(HandleTopRight, right - half);
        Canvas.SetTop(HandleTopRight, top - half);
        Canvas.SetLeft(HandleBottomLeft, left - half);
        Canvas.SetTop(HandleBottomLeft, bottom - half);
        Canvas.SetLeft(HandleBottomRight, right - half);
        Canvas.SetTop(HandleBottomRight, bottom - half);
    }

    /// <summary>
    /// Puts a control at a rectangle of the crop overlay.
    /// </summary>
    /// <param name="control">The control.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width; a negative width counts as 0.</param>
    /// <param name="height">The height; a negative height counts as 0.</param>
    private static void _Place(Control control, double x, double y, double width, double height)
    {
        Canvas.SetLeft(control, x);
        Canvas.SetTop(control, y);
        control.Width = Math.Max(0, width);
        control.Height = Math.Max(0, height);
    }

    /// <summary>
    /// Tells which part of the crop frame is under a point.
    /// </summary>
    /// <param name="point">The point in stage coordinates.</param>
    /// <returns>The sides under the point, <see cref="_CropZone.Move"/> inside the frame, or none.</returns>
    private _CropZone _HitCrop(Point point)
    {
        if (_viewModel is not { IsCropping: true } viewModel || _ImageRect() is not { } image)
        {
            return _CropZone.None;
        }

        var crop = viewModel.CropRect;
        var left = image.X + (crop.X * image.Width);
        var top = image.Y + (crop.Y * image.Height);
        var right = left + (crop.Width * image.Width);
        var bottom = top + (crop.Height * image.Height);
        var withinX = point.X >= left - _GrabDistance && point.X <= right + _GrabDistance;
        var withinY = point.Y >= top - _GrabDistance && point.Y <= bottom + _GrabDistance;
        if (!withinX || !withinY)
        {
            return _CropZone.None;
        }

        var zone = _CropZone.None;
        var nearLeft = Math.Abs(point.X - left);
        var nearRight = Math.Abs(point.X - right);
        if (Math.Min(nearLeft, nearRight) <= _GrabDistance)
        {
            // On a tiny frame both sides are in reach; the nearer one wins.
            zone |= nearLeft <= nearRight ? _CropZone.Left : _CropZone.Right;
        }

        var nearTop = Math.Abs(point.Y - top);
        var nearBottom = Math.Abs(point.Y - bottom);
        if (Math.Min(nearTop, nearBottom) <= _GrabDistance)
        {
            zone |= nearTop <= nearBottom ? _CropZone.Top : _CropZone.Bottom;
        }

        if (zone == _CropZone.None && point.X > left && point.X < right && point.Y > top && point.Y < bottom)
        {
            zone = _CropZone.Move;
        }

        return zone;
    }

    /// <summary>
    /// Starts dragging the part of the crop frame under the pointer.
    /// </summary>
    /// <param name="sender">The crop overlay.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnCropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_viewModel is not { IsCropping: true } viewModel || !e.GetCurrentPoint(CropOverlay).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var point = e.GetPosition(CropOverlay);
        var zone = _HitCrop(point);
        if (zone == _CropZone.None)
        {
            return;
        }

        _cropDrag = (zone, point, viewModel.CropRect);
        e.Pointer.Capture(CropOverlay);
        e.Handled = true;
    }

    /// <summary>
    /// Moves or resizes the crop frame while it is dragged, or shows which part is under the pointer otherwise.
    /// </summary>
    /// <param name="sender">The crop overlay.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnCropMoved(object? sender, PointerEventArgs e)
    {
        var point = e.GetPosition(CropOverlay);
        if (_cropDrag is not { } drag)
        {
            CropOverlay.Cursor = _CursorFor(_HitCrop(point));
            return;
        }

        if (_viewModel is not { IsCropping: true } viewModel || _ImageRect() is not { } image)
        {
            return;
        }

        var u = (point.X - drag.Start.X) / image.Width;
        var v = (point.Y - drag.Start.Y) / image.Height;
        var minWidth = Math.Min(1, _MinCropSide / image.Width);
        var minHeight = Math.Min(1, _MinCropSide / image.Height);
        viewModel.SetCropRect(_Drag(drag.Rect, drag.Zone, u, v, viewModel.CropRatio, minWidth, minHeight));
        e.Handled = true;
    }

    /// <summary>
    /// Ends the drag of the crop frame.
    /// </summary>
    /// <param name="sender">The crop overlay.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnCropReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_cropDrag is null)
        {
            return;
        }

        _cropDrag = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>
    /// Computes the crop frame after a drag, kept inside the photo and at the shape chosen.
    /// </summary>
    /// <param name="start">The frame when the drag started, as fractions of the photo.</param>
    /// <param name="zone">The part of the frame dragged.</param>
    /// <param name="u">How far the pointer moved across, as a fraction of the photo width.</param>
    /// <param name="v">How far the pointer moved down, as a fraction of the photo height.</param>
    /// <param name="ratio">The width-to-height ratio of the frame in fractions of the photo, or 0 when free.</param>
    /// <param name="minWidth">The smallest width, as a fraction of the photo width.</param>
    /// <param name="minHeight">The smallest height, as a fraction of the photo height.</param>
    /// <returns>The new frame.</returns>
    private static NormalizedRect _Drag(
        NormalizedRect start, _CropZone zone, double u, double v, double ratio, double minWidth, double minHeight)
    {
        if (zone == _CropZone.Move)
        {
            return start with
            {
                X = _Limit(start.X + u, 0, 1 - start.Width),
                Y = _Limit(start.Y + v, 0, 1 - start.Height),
            };
        }

        var west = zone.HasFlag(_CropZone.Left);
        var east = zone.HasFlag(_CropZone.Right);
        var north = zone.HasFlag(_CropZone.Top);
        var south = zone.HasFlag(_CropZone.Bottom);
        var startRight = start.X + start.Width;
        var startBottom = start.Y + start.Height;

        if (ratio <= 0)
        {
            var left = west ? _Limit(start.X + u, 0, startRight - minWidth) : start.X;
            var right = east ? _Limit(startRight + u, start.X + minWidth, 1) : startRight;
            var top = north ? _Limit(start.Y + v, 0, startBottom - minHeight) : start.Y;
            var bottom = south ? _Limit(startBottom + v, start.Y + minHeight, 1) : startBottom;
            return new NormalizedRect(left, top, right - left, bottom - top);
        }

        var smallest = Math.Max(minWidth, minHeight * ratio);
        if ((west || east) && (north || south))
        {
            // A corner: the opposite corner stays, the frame grows along the larger of the two moves.
            var anchorX = west ? startRight : start.X;
            var anchorY = north ? startBottom : start.Y;
            var roomX = west ? anchorX : 1 - anchorX;
            var roomY = north ? anchorY : 1 - anchorY;
            var byU = start.Width + (west ? -u : u);
            var byV = (start.Height + (north ? -v : v)) * ratio;
            var wanted = Math.Abs(byU - start.Width) >= Math.Abs(byV - start.Width) ? byU : byV;
            var width = Math.Min(_Limit(wanted, smallest, roomX), roomY * ratio);
            var height = width / ratio;
            return new NormalizedRect(west ? anchorX - width : anchorX, north ? anchorY - height : anchorY, width, height);
        }

        if (west || east)
        {
            // A side: the opposite side stays and the frame grows evenly up and down.
            var anchorX = west ? startRight : start.X;
            var centreY = start.Y + (start.Height / 2);
            var roomX = west ? anchorX : 1 - anchorX;
            var roomY = 2 * Math.Min(centreY, 1 - centreY);
            var width = Math.Min(_Limit(start.Width + (west ? -u : u), smallest, roomX), roomY * ratio);
            var height = width / ratio;
            return new NormalizedRect(west ? anchorX - width : anchorX, centreY - (height / 2), width, height);
        }

        // The top or bottom side: the opposite side stays and the frame grows evenly left and right.
        var edgeY = north ? startBottom : start.Y;
        var middleX = start.X + (start.Width / 2);
        var spaceY = north ? edgeY : 1 - edgeY;
        var spaceX = 2 * Math.Min(middleX, 1 - middleX);
        var tall = Math.Min(_Limit(start.Height + (north ? -v : v), smallest / ratio, spaceY), spaceX / ratio);
        var wide = tall * ratio;
        return new NormalizedRect(middleX - (wide / 2), north ? edgeY - tall : edgeY, wide, tall);
    }

    /// <summary>
    /// Limits a value to a range.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="min">The low end.</param>
    /// <param name="max">The high end; when below <paramref name="min"/>, <paramref name="min"/> wins.</param>
    /// <returns>The limited value.</returns>
    private static double _Limit(double value, double min, double max) => Math.Max(min, Math.Min(max, value));

    /// <summary>
    /// Gets the cursor that tells which part of the crop frame the pointer would drag.
    /// </summary>
    /// <param name="zone">The part under the pointer.</param>
    /// <returns>The cursor, or <see langword="null"/> for the default one.</returns>
    private Cursor? _CursorFor(_CropZone zone)
    {
        StandardCursorType? type = zone switch
        {
            _CropZone.Left | _CropZone.Top => StandardCursorType.TopLeftCorner,
            _CropZone.Right | _CropZone.Top => StandardCursorType.TopRightCorner,
            _CropZone.Left | _CropZone.Bottom => StandardCursorType.BottomLeftCorner,
            _CropZone.Right | _CropZone.Bottom => StandardCursorType.BottomRightCorner,
            _CropZone.Left => StandardCursorType.LeftSide,
            _CropZone.Right => StandardCursorType.RightSide,
            _CropZone.Top => StandardCursorType.TopSide,
            _CropZone.Bottom => StandardCursorType.BottomSide,
            _CropZone.Move => StandardCursorType.SizeAll,
            _ => null,
        };
        if (type is not { } kind)
        {
            return null;
        }

        if (!_cursors.TryGetValue(kind, out var cursor))
        {
            cursor = new Cursor(kind);
            _cursors[kind] = cursor;
        }

        return cursor;
    }

    /// <summary>
    /// Copies the image of the view model into the bitmap not on screen, then shows that bitmap. The pixels are copied
    /// at once because the view model reuses the buffer of a replaced image.
    /// </summary>
    private void _ShowImage()
    {
        if (_viewModel?.DisplayImage is not { Width: > 0, Height: > 0 } image)
        {
            PhotoImage.Source = null;
            return;
        }

        var target = _back;
        if (target is null || target.PixelSize.Width != image.Width || target.PixelSize.Height != image.Height)
        {
            // The old bitmap of another size may still be referenced by the last frame drawn; the garbage collector
            // frees it once it is no longer used.
            target = new WriteableBitmap(
                new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        }

        _Copy(image, target);
        PhotoImage.Source = target;
        _back = _front;
        _front = target;
    }

    /// <summary>
    /// Copies the pixels of an image into a bitmap of the same size.
    /// </summary>
    /// <param name="image">The image to copy.</param>
    /// <param name="bitmap">The bitmap that receives the pixels.</param>
    private static void _Copy(PixelImage image, WriteableBitmap bitmap)
    {
        using var buffer = bitmap.Lock();
        var rowBytes = image.Width * 4;
        if (buffer.RowBytes == rowBytes)
        {
            Marshal.Copy(image.Bgra, 0, buffer.Address, rowBytes * image.Height);
            return;
        }

        // The bitmap rows may be padded; copy row by row then.
        for (var y = 0; y < image.Height; y++)
        {
            Marshal.Copy(image.Bgra, y * rowBytes, buffer.Address + (y * buffer.RowBytes), rowBytes);
        }
    }

    /// <summary>
    /// Tells the view model the size the photo is drawn at, so it renders that many pixels.
    /// </summary>
    private void _ReportViewport()
    {
        var size = Stage.Bounds.Size;
        if (_viewModel is null || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        var scaling = _topLevel?.RenderScaling ?? 1;
        _viewModel.SetViewport((int)Math.Ceiling(Math.Max(size.Width, size.Height) * scaling));
    }

    /// <summary>
    /// Starts one undo step when a slider is pressed.
    /// </summary>
    /// <param name="sender">The list of sliders.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnSliderPressed(object? sender, PointerPressedEventArgs e) => _viewModel?.BeginChange();

    /// <summary>
    /// Ends the undo step when the slider is released.
    /// </summary>
    /// <param name="sender">The list of sliders.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnSliderReleased(object? sender, PointerReleasedEventArgs e) => _viewModel?.EndChange();

    /// <summary>
    /// Ends the undo step when the slider loses the pointer without a release, for example when the window loses focus.
    /// </summary>
    /// <param name="sender">The list of sliders.</param>
    /// <param name="e">The capture data.</param>
    private void _OnSliderCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _viewModel?.EndChange();

    /// <summary>
    /// Brings a double-clicked slider back to its default.
    /// </summary>
    /// <param name="sender">The slider.</param>
    /// <param name="e">The tap data.</param>
    private void _OnSliderDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: EditingSlider slider } && slider.ResetCommand.CanExecute(null))
        {
            slider.ResetCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Shows the original while the "Ảnh gốc" button is pressed.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnOriginalPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_viewModel is { HasEdits: true, IsCropping: false } viewModel)
        {
            viewModel.IsShowingOriginal = true;
        }
    }

    /// <summary>
    /// Shows the edited photo again when the "Ảnh gốc" button is released.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The pointer data.</param>
    private void _OnOriginalReleased(object? sender, PointerReleasedEventArgs e) => _StopOriginal();

    /// <summary>
    /// Shows the edited photo again when the "Ảnh gốc" button loses the pointer without a release.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The capture data.</param>
    private void _OnOriginalCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _StopOriginal();

    /// <summary>
    /// Undoes the toggle a click makes on the "Ảnh gốc" button, so the button stays red exactly while the original is
    /// shown: holding the button, not clicking it, shows the original.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The click data.</param>
    private void _OnOriginalClick(object? sender, RoutedEventArgs e) =>
        OriginalButton.SetCurrentValue(ToggleButton.IsCheckedProperty, _viewModel?.IsShowingOriginal ?? false);

    /// <summary>
    /// Shows the edited photo instead of the original.
    /// </summary>
    private void _StopOriginal()
    {
        if (_viewModel is not null)
        {
            _viewModel.IsShowingOriginal = false;
        }
    }

    /// <summary>
    /// Goes back to the viewing screen, from the "Xem" button.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The click data.</param>
    private void _OnBackClick(object? sender, RoutedEventArgs e)
    {
        if (_topLevel?.DataContext is ShellViewModel shell)
        {
            _Execute(shell.ShowViewingCommand);
        }
    }

    /// <summary>
    /// Turns the keys of the editing screen into actions: Ctrl+Z and Ctrl+Y for undo and redo, the arrows for the
    /// previous and next photo, and holding \ for the original.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The key data.</param>
    private void _OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _viewModel is not { } viewModel || !IsEffectivelyVisible
            || _topLevel?.FocusManager?.GetFocusedElement() is TextBox)
        {
            return;
        }

        if (viewModel.IsCropping)
        {
            // Crop mode only knows Esc and Enter; the other keys keep their meaning for the focused control.
            if (e.KeyModifiers != KeyModifiers.None)
            {
                return;
            }

            switch (e.Key)
            {
                case Key.Escape:
                    _Execute(viewModel.CancelCropCommand);
                    break;
                case Key.Enter:
                    _Execute(viewModel.ApplyCropCommand);
                    break;
                default:
                    return;
            }

            e.Handled = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Control)
        {
            switch (e.Key)
            {
                case Key.Z:
                    _Execute(viewModel.UndoCommand);
                    break;
                case Key.Y:
                    _Execute(viewModel.RedoCommand);
                    break;
                default:
                    return;
            }

            e.Handled = true;
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (_IsBackslash(e))
        {
            if (viewModel.HasEdits)
            {
                viewModel.IsShowingOriginal = true;
            }

            e.Handled = true;
            return;
        }

        // A focused slider moves with the arrows; only step to another photo when no slider has the focus.
        if (_topLevel?.FocusManager?.GetFocusedElement() is Slider)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
                _Execute(viewModel.PreviousCommand);
                break;
            case Key.Right:
                _Execute(viewModel.NextCommand);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>
    /// Shows the edited photo again when \ is released.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The key data.</param>
    private void _OnWindowKeyUp(object? sender, KeyEventArgs e)
    {
        if (_IsBackslash(e))
        {
            _StopOriginal();
        }
    }

    /// <summary>
    /// Tells whether a key is the backslash key, whatever the keyboard layout reports.
    /// </summary>
    /// <param name="e">The key data.</param>
    /// <returns><see langword="true"/> for the \ key.</returns>
    private static bool _IsBackslash(KeyEventArgs e) =>
        e.Key is Key.OemPipe or Key.OemBackslash || e.KeySymbol == "\\";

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
}
