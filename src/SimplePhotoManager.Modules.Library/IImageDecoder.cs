namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Turns an image file into upright sRGB pixels.
/// </summary>
public interface IImageDecoder
{
    /// <summary>
    /// Decodes an image file, optionally shrinking it.
    /// </summary>
    /// <param name="path">The full path of the image file.</param>
    /// <param name="maxLongEdge">
    /// The largest allowed long edge in pixels; a smaller image is not enlarged. <see langword="null"/> keeps the full size.
    /// </param>
    /// <param name="ct">Cancels the decoding.</param>
    /// <returns>The upright image, or the reason it could not be decoded.</returns>
    Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct);
}
