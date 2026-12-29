using System.Runtime.InteropServices;
using ImageMagick;
using ImageMagick.Formats;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.SharedKernel;
using SkiaSharp;

namespace SimplePhotoManager.Imaging;

/// <summary>
/// Decodes every viewable format: JPEG, PNG, WebP, GIF and BMP with SkiaSharp, HEIC and TIFF with Magick.NET, and the
/// largest JPEG preview embedded in a RAW file. Images are turned upright and shrunk.
/// </summary>
internal sealed class ImageDecoder : IImageDecoder
{
    private readonly IReadOnlyFiles _files;

    /// <summary>
    /// Creates a decoder that opens photos only through read-only file access (AT-1).
    /// </summary>
    /// <param name="files">The read-only file access used to open the photos.</param>
    public ImageDecoder(IReadOnlyFiles files) => _files = files;

    /// <summary>
    /// The library and settings used for one kind of file.
    /// </summary>
    private enum _Route
    {
        /// <summary>The file is not a viewable format.</summary>
        None,

        /// <summary>JPEG, PNG, WebP, GIF or BMP, decoded by SkiaSharp and turned upright following EXIF.</summary>
        Skia,

        /// <summary>TIFF, decoded by Magick.NET and turned upright following its orientation tag.</summary>
        Tiff,

        /// <summary>HEIC, decoded by Magick.NET, which already turns it upright.</summary>
        Heic,

        /// <summary>RAW, shown through the largest JPEG preview it embeds.</summary>
        Raw,
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A RAW file gives its largest embedded JPEG preview, or <see cref="DecodeError.NoEmbeddedPreview"/> when it has
    /// none. HEIC comes upright from the decoder and is not turned again following EXIF; every other format is. GIF and
    /// TIFF with several frames give the first one. A file that cannot be opened or decoded gives
    /// <see cref="DecodeError.Corrupt"/>; formats that are not viewable give <see cref="DecodeError.NotSupported"/>.
    /// Only cancellation ends the task with an exception.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLongEdge"/> is not positive.</exception>
    public Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (maxLongEdge is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLongEdge), maxLongEdge, "The long edge must be positive.");
        }

        var route = _RouteOf(path);
        if (route == _Route.None)
        {
            return Task.FromResult(new DecodeResult(null, DecodeError.NotSupported));
        }

        // Decoding takes tens of milliseconds for a large photo, up to a second for HEIC; keep it off the caller's thread.
        return Task.Run(() => _DecodeSafely(path, route, maxLongEdge, ct), ct);
    }

    /// <summary>
    /// Chooses how a file is decoded from its extension.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The route of the file, or <see cref="_Route.None"/> when it is not viewable.</returns>
    private static _Route _RouteOf(string path)
    {
        switch (FileKinds.FromPath(path))
        {
            case FileKind.Jpeg:
                return _Route.Skia;
            case FileKind.Heic:
                return _Route.Heic;
            case FileKind.Raw:
                return _Route.Raw;
            case FileKind.OtherImage:
                var extension = Path.GetExtension(path);
                return extension.Equals(".tif", StringComparison.OrdinalIgnoreCase)
                       || extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase)
                    ? _Route.Tiff
                    : _Route.Skia;
            default:
                return _Route.None;
        }
    }

    /// <summary>
    /// Decodes one file and turns every failure except cancellation into <see cref="DecodeError.Corrupt"/>.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="route">How the file is decoded.</param>
    /// <param name="maxLongEdge">The largest allowed long edge, or <see langword="null"/> for the full size.</param>
    /// <param name="ct">Cancels the decoding between steps.</param>
    /// <returns>The upright image, or the reason there is none.</returns>
    private DecodeResult _DecodeSafely(string path, _Route route, int? maxLongEdge, CancellationToken ct)
    {
        try
        {
            return route switch
            {
                _Route.Raw => _DecodeRaw(path, maxLongEdge, ct),
                _Route.Heic => _DecodeMagick(path, MagickFormat.Heic, maxLongEdge, ct),
                _Route.Tiff => _DecodeMagick(path, MagickFormat.Tiff, maxLongEdge, ct),
                _ => _DecodeSkia(path, maxLongEdge, ct),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A damaged file can make any library fail in its own way; the viewer must keep working (REQ §4.2).
            return new DecodeResult(null, DecodeError.Corrupt);
        }
    }

    /// <summary>
    /// Reads the whole content of a file into native memory.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The content, or <see langword="null"/> when the file is empty or cannot be read.</returns>
    private SKData? _ReadAll(string path)
    {
        using var stream = _files.OpenRead(path);
        var data = SKData.Create(stream);
        if (data is { Size: 0 })
        {
            data.Dispose();
            return null;
        }

        return data;
    }

    /// <summary>
    /// Decodes a file SkiaSharp knows, turning it upright following its EXIF orientation.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="maxLongEdge">The largest allowed long edge, or <see langword="null"/> for the full size.</param>
    /// <param name="ct">Cancels the decoding between steps.</param>
    /// <returns>The upright image, or <see cref="DecodeError.Corrupt"/>.</returns>
    private DecodeResult _DecodeSkia(string path, int? maxLongEdge, CancellationToken ct)
    {
        using var data = _ReadAll(path);
        ct.ThrowIfCancellationRequested();
        if (data is null)
        {
            return new DecodeResult(null, DecodeError.Corrupt);
        }

        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
        {
            return new DecodeResult(null, DecodeError.Corrupt);
        }

        // GetPixels decodes frame 0, so an animated GIF shows its first frame.
        var image = _DecodeCodec(codec, maxLongEdge, codec.EncodedOrigin, ct);
        return image is null ? new DecodeResult(null, DecodeError.Corrupt) : new DecodeResult(image, DecodeError.None);
    }

    /// <summary>
    /// Decodes the largest JPEG preview embedded in a RAW file, trying smaller ones when it is damaged.
    /// </summary>
    /// <param name="path">The full path of the RAW file.</param>
    /// <param name="maxLongEdge">The largest allowed long edge, or <see langword="null"/> for the full size.</param>
    /// <param name="ct">Cancels the decoding between steps.</param>
    /// <returns>
    /// The upright preview; <see cref="DecodeError.NoEmbeddedPreview"/> when the file has none;
    /// <see cref="DecodeError.Corrupt"/> when the file is not a RAW file or no preview can be decoded.
    /// </returns>
    private DecodeResult _DecodeRaw(string path, int? maxLongEdge, CancellationToken ct)
    {
        using var data = _ReadAll(path);
        ct.ThrowIfCancellationRequested();
        if (data is null || !_LooksLikeRaw(data.AsSpan()))
        {
            return new DecodeResult(null, DecodeError.Corrupt);
        }

        var previews = RawPreviewLocator.Find(data.AsSpan(), ct);
        if (previews.Count == 0)
        {
            return new DecodeResult(null, DecodeError.NoEmbeddedPreview);
        }

        SKEncodedOrigin? rawOrigin = null;
        foreach (var preview in previews)
        {
            ct.ThrowIfCancellationRequested();
            using var stream = data.Subset((ulong)preview.Offset, (ulong)(data.Size - preview.Offset));
            using var codec = SKCodec.Create(stream);
            if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Jpeg
                || codec.Info.Width <= 0 || codec.Info.Height <= 0)
            {
                continue;
            }

            // Previews are usually stored unturned without EXIF of their own; the RAW file then holds the orientation.
            var origin = codec.EncodedOrigin;
            if (origin == SKEncodedOrigin.TopLeft)
            {
                rawOrigin ??= _ReadRawOrigin(data);
                origin = rawOrigin.Value;
            }

            if (_DecodeCodec(codec, maxLongEdge, origin, ct) is { } image)
            {
                return new DecodeResult(image, DecodeError.None);
            }
        }

        return new DecodeResult(null, DecodeError.Corrupt);
    }

    /// <summary>
    /// Tells whether a file starts like one of the RAW formats: a TIFF header (CR2, ARW, NEF, NRW, ORF, RW2, PEF, SRW,
    /// DNG), the Fujifilm header (RAF) or an ISO media header (CR3).
    /// </summary>
    /// <param name="bytes">The content of the file.</param>
    /// <returns><see langword="true"/> when the header is known.</returns>
    private static bool _LooksLikeRaw(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith("II"u8)
        || bytes.StartsWith("MM"u8)
        || bytes.StartsWith("FUJIFILM"u8)
        || (bytes.Length >= 8 && bytes[4..8].SequenceEqual("ftyp"u8));

    /// <summary>
    /// Reads the EXIF orientation of a RAW file.
    /// </summary>
    /// <param name="data">The content of the RAW file.</param>
    /// <returns>The orientation, or <see cref="SKEncodedOrigin.TopLeft"/> when it cannot be read.</returns>
    private static SKEncodedOrigin _ReadRawOrigin(SKData data)
    {
        try
        {
            using var stream = data.AsStream();
            var directories = ImageMetadataReader.ReadMetadata(stream);
            var ifd0 = directories.FirstOrDefault(directory =>
                directory is ExifIfd0Directory or PanasonicRawIfd0Directory);
            return ifd0 is not null
                   && ifd0.TryGetInt32(ExifDirectoryBase.TagOrientation, out var value)
                   && value is >= 1 and <= 8
                ? (SKEncodedOrigin)value
                : SKEncodedOrigin.TopLeft;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Unreadable metadata only means the preview is shown as stored.
            return SKEncodedOrigin.TopLeft;
        }
    }

    /// <summary>
    /// Decodes a HEIC or TIFF file with Magick.NET. TIFF is turned upright following its orientation tag; HEIC already
    /// comes upright and is not turned again (architecture §7).
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="format">The format the file is read as; other formats are refused.</param>
    /// <param name="maxLongEdge">The largest allowed long edge, or <see langword="null"/> for the full size.</param>
    /// <param name="ct">Cancels the decoding between steps.</param>
    /// <returns>The upright image, or <see cref="DecodeError.Corrupt"/>.</returns>
    private DecodeResult _DecodeMagick(string path, MagickFormat format, int? maxLongEdge, CancellationToken ct)
    {
        var settings = new MagickReadSettings { Format = format };
        if (format == MagickFormat.Heic)
        {
            settings.SetDefines(new HeicReadDefines { PrimaryImage = true });
        }
        else
        {
            settings.FrameIndex = 0;
            settings.FrameCount = 1;
        }

        using var stream = _files.OpenRead(path);
        using var image = new MagickImage(stream, settings);
        ct.ThrowIfCancellationRequested();
        if (image.Width == 0 || image.Height == 0)
        {
            return new DecodeResult(null, DecodeError.Corrupt);
        }

        if (format != MagickFormat.Heic)
        {
            image.AutoOrient();
        }

        var (width, height) = _TargetSize((int)image.Width, (int)image.Height, maxLongEdge);
        if (width != image.Width || height != image.Height)
        {
            image.Resize(new MagickGeometry((uint)width, (uint)height) { IgnoreAspectRatio = true });
        }

        if (image.ColorSpace != ColorSpace.sRGB)
        {
            // Grey and CMYK files are shown in the same colour space as every other photo.
            image.ColorSpace = ColorSpace.sRGB;
        }

        ct.ThrowIfCancellationRequested();
        using var pixels = image.GetPixelsUnsafe();
        var bytes = pixels.ToByteArray(PixelMapping.BGRA);
        var outWidth = (int)image.Width;
        var outHeight = (int)image.Height;
        return bytes is null || bytes.Length != (long)outWidth * outHeight * 4
            ? new DecodeResult(null, DecodeError.Corrupt)
            : new DecodeResult(new PixelImage(outWidth, outHeight, bytes), DecodeError.None);
    }

    /// <summary>
    /// Decodes the pixels of an opened codec at the smallest size that is still large enough, then finishes the job.
    /// </summary>
    /// <param name="codec">The codec of the image.</param>
    /// <param name="maxLongEdge">The largest allowed long edge, or <see langword="null"/> for the full size.</param>
    /// <param name="origin">The orientation the image is turned upright from.</param>
    /// <param name="ct">Cancels the decoding between steps.</param>
    /// <returns>The upright image, or <see langword="null"/> when the pixels cannot be decoded.</returns>
    private static PixelImage? _DecodeCodec(SKCodec codec, int? maxLongEdge, SKEncodedOrigin origin, CancellationToken ct)
    {
        var fullWidth = codec.Info.Width;
        var fullHeight = codec.Info.Height;
        var (targetWidth, targetHeight) = _TargetSize(fullWidth, fullHeight, maxLongEdge);

        // JPEG can decode straight at 1/2, 1/4 or 1/8 of the size, which is much faster for thumbnails.
        var decodeSize = new SKSizeI(fullWidth, fullHeight);
        if (targetWidth < fullWidth)
        {
            var scaled = codec.GetScaledDimensions((float)targetWidth / fullWidth);
            if (scaled.Width >= targetWidth && scaled.Height >= targetHeight)
            {
                decodeSize = scaled;
            }
        }

        var info = new SKImageInfo(
            decodeSize.Width, decodeSize.Height, SKColorType.Bgra8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var decoded = new SKBitmap(info);
        if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();
        using var resized = _Resize(decoded, targetWidth, targetHeight);
        var source = resized ?? decoded;
        using var upright = _Orient(source, origin);
        return _ToPixelImage(upright ?? source);
    }

    /// <summary>
    /// Computes the stored size after shrinking, before turning upright; the long edge is the same either way.
    /// </summary>
    /// <param name="width">The full width.</param>
    /// <param name="height">The full height.</param>
    /// <param name="maxLongEdge">The largest allowed long edge, or <see langword="null"/>.</param>
    /// <returns>The size to produce; never larger than the full size and at least 1 pixel per side.</returns>
    private static (int Width, int Height) _TargetSize(int width, int height, int? maxLongEdge)
    {
        var longEdge = Math.Max(width, height);
        if (maxLongEdge is not { } max || max >= longEdge)
        {
            return (width, height);
        }

        var scale = (double)max / longEdge;
        return (
            Math.Max(1, (int)Math.Round(width * scale, MidpointRounding.AwayFromZero)),
            Math.Max(1, (int)Math.Round(height * scale, MidpointRounding.AwayFromZero)));
    }

    /// <summary>
    /// Resizes a bitmap when its size differs from the target.
    /// </summary>
    /// <param name="bitmap">The decoded bitmap.</param>
    /// <param name="width">The target width.</param>
    /// <param name="height">The target height.</param>
    /// <returns>A new bitmap, or <see langword="null"/> when <paramref name="bitmap"/> already has the target size.</returns>
    /// <exception cref="InvalidOperationException">Thrown when SkiaSharp cannot resize the bitmap.</exception>
    private static SKBitmap? _Resize(SKBitmap bitmap, int width, int height)
    {
        if (bitmap.Width == width && bitmap.Height == height)
        {
            return null;
        }

        var info = bitmap.Info.WithSize(width, height);
        return bitmap.Resize(info, new SKSamplingOptions(SKCubicResampler.Mitchell))
               ?? throw new InvalidOperationException("SkiaSharp could not resize the image.");
    }

    /// <summary>
    /// Turns a bitmap upright following where the EXIF orientation says its first row and column are.
    /// </summary>
    /// <param name="bitmap">The stored bitmap.</param>
    /// <param name="origin">The EXIF orientation of the image.</param>
    /// <returns>A new upright bitmap, or <see langword="null"/> when <paramref name="bitmap"/> is already upright.</returns>
    private static SKBitmap? _Orient(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        float w = bitmap.Width;
        float h = bitmap.Height;

        // Each matrix maps a stored pixel position to its upright position (EXIF orientations 2 to 8).
        SKMatrix? matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => null,
        };
        if (matrix is not { } transform)
        {
            return null;
        }

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var info = swap ? bitmap.Info.WithSize(bitmap.Height, bitmap.Width) : bitmap.Info;
        var result = new SKBitmap(info);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);
        canvas.SetMatrix(transform);
        canvas.DrawBitmap(bitmap, 0, 0);
        canvas.Flush();
        return result;
    }

    /// <summary>
    /// Copies a bitmap into a <see cref="PixelImage"/> with straight (not premultiplied) alpha.
    /// </summary>
    /// <param name="bitmap">The upright bitmap.</param>
    /// <returns>The pixels, rows packed without padding.</returns>
    /// <exception cref="InvalidOperationException">Thrown when SkiaSharp cannot copy the pixels.</exception>
    private static PixelImage _ToPixelImage(SKBitmap bitmap)
    {
        var info = new SKImageInfo(
            bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        var bytes = new byte[info.BytesSize];

        // Pin the array so SkiaSharp can write into it without unsafe code.
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            using var pixmap = bitmap.PeekPixels();
            if (!pixmap.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes, 0, 0))
            {
                throw new InvalidOperationException("SkiaSharp could not copy the pixels.");
            }
        }
        finally
        {
            handle.Free();
        }

        return new PixelImage(bitmap.Width, bitmap.Height, bytes);
    }
}
