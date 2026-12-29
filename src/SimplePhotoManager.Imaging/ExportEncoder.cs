using System.Text;
using ImageMagick;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Imaging;

/// <summary>
/// Writes edited photos as JPEG files with Magick.NET.
/// </summary>
internal sealed class ExportEncoder : IExportEncoder
{
    private const int _MinQuality = 60;
    private const int _MaxQuality = 100;

    private readonly IPhotoRenderer _renderer;

    /// <summary>
    /// Creates an encoder that applies edits with the shared renderer, so exported photos match the screen.
    /// </summary>
    /// <param name="renderer">The renderer of the editing module.</param>
    public ExportEncoder(IPhotoRenderer renderer) => _renderer = renderer;

    /// <inheritdoc/>
    /// <remarks>
    /// Follows architecture §8.3: the photo is turned upright following EXIF (HEIC already comes upright), the geometry
    /// is applied, the result is shrunk to <paramref name="maxLongEdge"/> without enlarging, and the colour adjustments
    /// come last. The EXIF of the photo is kept with <c>Orientation</c> 1; the GPS part is left out when
    /// <paramref name="keepGps"/> is <see langword="false"/>. A quality outside 60 to 100 is brought into that range.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="source"/>, <paramref name="target"/> or <paramref name="edit"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLongEdge"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">Thrown when the photo cannot be decoded or the edit leaves no pixel.</exception>
    public void Encode(Stream source, string fileName, Stream target, PhotoEdit edit, int quality, int? maxLongEdge, bool keepGps)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(edit);
        if (maxLongEdge is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLongEdge), maxLongEdge, "The long edge must be positive.");
        }

        var name = fileName ?? string.Empty;
        IExifProfile? exif;
        PixelImage upright;
        using (var image = new MagickImage(source))
        {
            exif = image.GetExifProfile();
            if (exif is not null && !Path.GetExtension(name).StartsWith(".hei", StringComparison.OrdinalIgnoreCase))
            {
                _TurnUpright(image, exif.GetValue(ExifTag.Orientation)?.Value ?? 1);
            }

            upright = _ToPixels(image);
        }

        var shaped = _renderer.Render(upright, edit with { Adjustments = AdjustmentSettings.Default }, 0);
        if (shaped.Width == 0 || shaped.Height == 0)
        {
            throw new InvalidDataException("The edit leaves no pixel to export.");
        }

        using var output = _FromPixels(shaped);
        var (width, height) = _TargetSize(shaped.Width, shaped.Height, maxLongEdge);
        if (width != shaped.Width || height != shaped.Height)
        {
            output.Resize(new MagickGeometry((uint)width, (uint)height) { IgnoreAspectRatio = true });
        }

        var small = _ToPixels(output);
        var coloured = _renderer.Render(small, edit with { Geometry = GeometrySettings.Default }, _GrainSeed(name));
        using var final = _FromPixels(coloured);
        // Without this, Magick.NET writes a grey photo as a one-channel JPEG; exported files are always colour.
        final.Settings.ColorType = ColorType.TrueColor;
        if (exif is not null)
        {
            exif.SetValue(ExifTag.Orientation, (ushort)1);
            if (!keepGps)
            {
                _RemoveGps(exif);
            }

            final.SetProfile(exif);
            // Magick.NET rewrites the EXIF tag from this property on write; an image built from pixels has it undefined.
            final.Orientation = Orientation.TopLeft;
        }

        final.Format = MagickFormat.Jpeg;
        final.Quality = (uint)Math.Clamp(quality, _MinQuality, _MaxQuality);
        final.Write(target);
    }

    /// <summary>
    /// Turns an image upright following the EXIF orientation read from its profile.
    /// </summary>
    /// <param name="image">The image to turn in place.</param>
    /// <param name="orientation">The EXIF orientation, from 1 to 8; other values leave the image as stored.</param>
    private static void _TurnUpright(MagickImage image, ushort orientation)
    {
        // The orientation is taken from the EXIF value itself because Magick.NET does not always copy it to the image.
        switch (orientation)
        {
            case 2:
                image.Flop();
                break;
            case 3:
                image.Rotate(180);
                break;
            case 4:
                image.Flip();
                break;
            case 5:
                image.Transpose();
                break;
            case 6:
                image.Rotate(90);
                break;
            case 7:
                image.Transverse();
                break;
            case 8:
                image.Rotate(270);
                break;
        }
    }

    /// <summary>
    /// Removes every value of the GPS part from an EXIF profile, so the writer leaves the GPS directory out.
    /// </summary>
    /// <param name="exif">The profile to change.</param>
    private static void _RemoveGps(IExifProfile exif)
    {
        var gpsTags = exif.Values
            .Select(value => value.Tag)
            .Where(tag => tag.ToString().StartsWith("GPS", StringComparison.Ordinal))
            .ToList();
        foreach (var tag in gpsTags)
        {
            exif.RemoveValue(tag);
        }
    }

    /// <summary>
    /// Copies the pixels of an image as 8-bit sRGB in blue, green, red, alpha order.
    /// </summary>
    /// <param name="image">The image, which is converted to sRGB in place when needed.</param>
    /// <returns>The pixels.</returns>
    /// <exception cref="InvalidDataException">Thrown when the image has no pixels or they cannot be copied.</exception>
    private static PixelImage _ToPixels(MagickImage image)
    {
        if (image.Width == 0 || image.Height == 0)
        {
            throw new InvalidDataException("The photo has no pixels.");
        }

        if (image.GetColorProfile() is not null)
        {
            // Wide-gamut photos are converted, not just relabelled, so colours stay right in a plain sRGB JPEG; an sRGB
            // profile converts to itself.
            image.TransformColorSpace(ColorProfiles.SRGB);
        }

        if (image.ColorSpace != ColorSpace.sRGB)
        {
            // Grey and CMYK photos become sRGB like every other photo.
            image.ColorSpace = ColorSpace.sRGB;
        }

        var width = (int)image.Width;
        var height = (int)image.Height;
        using var pixels = image.GetPixelsUnsafe();
        var bytes = pixels.ToByteArray(PixelMapping.BGRA);
        if (bytes is null || bytes.Length != (long)width * height * 4)
        {
            throw new InvalidDataException("The pixels of the photo cannot be read.");
        }

        return new PixelImage(width, height, bytes);
    }

    /// <summary>
    /// Builds an image from 8-bit sRGB pixels in blue, green, red, alpha order.
    /// </summary>
    /// <param name="pixels">The pixels.</param>
    /// <returns>A new image the caller disposes.</returns>
    private static MagickImage _FromPixels(PixelImage pixels)
    {
        var settings = new PixelReadSettings((uint)pixels.Width, (uint)pixels.Height, StorageType.Char, PixelMapping.BGRA);
        var image = new MagickImage();
        image.ReadPixels(pixels.Bgra, settings);
        image.ColorSpace = ColorSpace.sRGB;
        return image;
    }

    /// <summary>
    /// Computes the size after shrinking so the long edge fits, never enlarging.
    /// </summary>
    /// <param name="width">The current width.</param>
    /// <param name="height">The current height.</param>
    /// <param name="maxLongEdge">The longest allowed edge, or <see langword="null"/>.</param>
    /// <returns>The size to produce, at least 1 pixel per side.</returns>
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
    /// Computes the grain seed of a photo: FNV-1a 32 bit over the lower-case UTF-8 file name (architecture §8.5).
    /// </summary>
    /// <param name="fileName">The file name of the photo, which may include a folder.</param>
    /// <returns>The seed.</returns>
    private static uint _GrainSeed(string fileName)
    {
        // ColorPipeline does not offer GrainSeed yet, so the documented formula is computed here.
        var bytes = Encoding.UTF8.GetBytes(Path.GetFileName(fileName).ToLowerInvariant());
        var hash = 2166136261u;
        foreach (var b in bytes)
        {
            hash ^= b;
            hash *= 16777619u;
        }

        return hash;
    }
}
