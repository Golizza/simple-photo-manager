using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// The outcome of decoding one image file.
/// </summary>
/// <param name="Image">The decoded image, or <see langword="null"/> when decoding failed.</param>
/// <param name="Error">Why decoding failed, or <see cref="DecodeError.None"/> when <paramref name="Image"/> is set.</param>
public sealed record DecodeResult(PixelImage? Image, DecodeError Error);
