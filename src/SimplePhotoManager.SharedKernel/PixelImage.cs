namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// A decoded image in memory: 8-bit sRGB pixels in blue, green, red, alpha order, already turned upright.
/// </summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Bgra">The pixels row by row from the top, 4 bytes per pixel, without padding between rows.</param>
public sealed record PixelImage(int Width, int Height, byte[] Bgra);
