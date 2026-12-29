using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// Puts an image on the clipboard of the system, so it can be pasted into other programs. Writes nothing to disk.
/// </summary>
public interface IImageClipboard
{
    /// <summary>
    /// Puts an image on the clipboard.
    /// </summary>
    /// <param name="image">The image to copy.</param>
    /// <returns><see langword="true"/> when the image is on the clipboard; <see langword="false"/> when it could not be written.</returns>
    Task<bool> SetImageAsync(PixelImage image);
}
