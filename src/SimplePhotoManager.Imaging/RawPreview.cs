namespace SimplePhotoManager.Imaging;

/// <summary>
/// A JPEG preview found inside a RAW file.
/// </summary>
/// <param name="Offset">The position of the start marker of the JPEG stream in the file.</param>
/// <param name="Width">The width written in the frame header of the stream.</param>
/// <param name="Height">The height written in the frame header of the stream.</param>
internal readonly record struct RawPreview(int Offset, int Width, int Height);
