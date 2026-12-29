using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// Stand-in used where no clipboard exists, such as in tests.
/// </summary>
internal sealed class EmptyImageClipboard : IImageClipboard
{
    /// <inheritdoc/>
    /// <remarks>Copies nothing and always answers <see langword="false"/>.</remarks>
    public Task<bool> SetImageAsync(PixelImage image) => Task.FromResult(false);
}
