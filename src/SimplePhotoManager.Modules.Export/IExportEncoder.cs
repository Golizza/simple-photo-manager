using SimplePhotoManager.Modules.Editing;

namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// Turns one photo into an exported JPEG stream.
/// </summary>
public interface IExportEncoder
{
    /// <summary>
    /// Reads a photo, applies the edit, shrinks it and writes a sRGB JPEG with EXIF and <c>Orientation</c> 1.
    /// </summary>
    /// <param name="source">The stream of the photo.</param>
    /// <param name="fileName">The file name of the photo, which seeds the grain.</param>
    /// <param name="target">The stream that receives the JPEG.</param>
    /// <param name="edit">The edit to apply.</param>
    /// <param name="quality">The JPEG quality, from 60 to 100.</param>
    /// <param name="maxLongEdge">The longest allowed edge in pixels, or <see langword="null"/> to keep the size.</param>
    /// <param name="keepGps">Whether the GPS position stays in the EXIF.</param>
    void Encode(Stream source, string fileName, Stream target, PhotoEdit edit, int quality, int? maxLongEdge, bool keepGps);
}
