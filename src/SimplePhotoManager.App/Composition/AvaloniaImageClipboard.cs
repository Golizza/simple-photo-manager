using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.App.Composition;

/// <summary>
/// Puts images on the clipboard of the system through the clipboard of the main window.
/// </summary>
internal sealed class AvaloniaImageClipboard : IImageClipboard
{
    /// <inheritdoc/>
    /// <remarks>
    /// The pixels are copied into a BGRA bitmap at 96 DPI, the way <see cref="PixelImageConverter"/> does, and the
    /// bitmap is placed on the clipboard; no file is written. Without a main window, or when the clipboard refuses,
    /// the answer is <see langword="false"/>. Must be called on the user interface thread.
    /// </remarks>
    public async Task<bool> SetImageAsync(PixelImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (_Clipboard() is not { } clipboard)
        {
            return false;
        }

        try
        {
            // Not disposed here: the clipboard of some systems reads the bitmap only when another app pastes it.
            var bitmap = _ToBitmap(image);
            await clipboard.SetBitmapAsync(bitmap);
            return true;
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or ArgumentException
                                       or NotSupportedException or TimeoutException or OperationCanceledException)
        {
            // Another app may hold the clipboard; the view model tells the user the copy failed.
            return false;
        }
    }

    /// <summary>
    /// Finds the clipboard of the main window.
    /// </summary>
    /// <returns>The clipboard, or <see langword="null"/> when there is no main window yet.</returns>
    private static IClipboard? _Clipboard() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }
            ? TopLevel.GetTopLevel(window)?.Clipboard
            : null;

    /// <summary>
    /// Copies the pixels of an image into a new bitmap of the same size.
    /// </summary>
    /// <param name="image">The image to copy.</param>
    /// <returns>The bitmap, at 96 DPI.</returns>
    private static WriteableBitmap _ToBitmap(PixelImage image)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using var buffer = bitmap.Lock();
        var rowBytes = image.Width * 4;
        if (buffer.RowBytes == rowBytes)
        {
            Marshal.Copy(image.Bgra, 0, buffer.Address, rowBytes * image.Height);
        }
        else
        {
            // The bitmap may pad its rows; copy row by row then.
            for (var y = 0; y < image.Height; y++)
            {
                Marshal.Copy(image.Bgra, y * rowBytes, buffer.Address + (y * buffer.RowBytes), rowBytes);
            }
        }

        return bitmap;
    }
}
