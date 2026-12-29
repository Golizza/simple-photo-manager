using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.App;

/// <summary>
/// Turns a <see cref="PixelImage"/> from a view model into an Avalonia bitmap for an <c>Image</c> control.
/// </summary>
internal sealed class PixelImageConverter : IValueConverter
{
    /// <summary>
    /// Bitmaps already made, so a row that scrolls back into view does not copy its pixels again. An entry lives as
    /// long as its <see cref="PixelImage"/>.
    /// </summary>
    private readonly ConditionalWeakTable<PixelImage, Bitmap> _bitmaps = new();

    /// <summary>
    /// Gets the shared converter used by the views.
    /// </summary>
    public static PixelImageConverter Instance { get; } = new();

    /// <inheritdoc/>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is PixelImage image ? _bitmaps.GetValue(image, _ToBitmap) : null;

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always thrown; bitmaps are never turned back into pixels.</exception>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    /// <summary>
    /// Copies the pixels into a new bitmap of the same size, at 96 DPI so one pixel is one device-independent pixel.
    /// </summary>
    /// <param name="image">The decoded image.</param>
    /// <returns>The bitmap.</returns>
    private static Bitmap _ToBitmap(PixelImage image)
    {
        var handle = GCHandle.Alloc(image.Bgra, GCHandleType.Pinned);
        try
        {
            return new Bitmap(
                PixelFormat.Bgra8888,
                AlphaFormat.Unpremul,
                handle.AddrOfPinnedObject(),
                new PixelSize(image.Width, image.Height),
                new Vector(96, 96),
                image.Width * 4);
        }
        finally
        {
            handle.Free();
        }
    }
}
