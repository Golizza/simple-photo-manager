using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// An <see cref="IImageClipboard"/> that keeps every image it receives and answers with a set result.
/// </summary>
internal sealed class ImageClipboardFake : IImageClipboard
{
    /// <summary>
    /// Gets the images that were passed to <see cref="SetImageAsync"/>, in order.
    /// </summary>
    public List<PixelImage> Images { get; } = new();

    /// <summary>
    /// Gets or sets the answer of <see cref="SetImageAsync"/>.
    /// </summary>
    public bool Result { get; set; } = true;

    /// <inheritdoc/>
    public Task<bool> SetImageAsync(PixelImage image)
    {
        Images.Add(image);
        return Task.FromResult(Result);
    }
}
