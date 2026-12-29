using SimplePhotoManager.Modules.Library;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Base of every <see cref="IImageDecoder"/> fake: every member is virtual. The fakes share no behavior, so a member
/// that is not overridden throws. A new member of the interface is added here only.
/// </summary>
internal class ImageDecoderFake : IImageDecoder
{
    /// <inheritdoc/>
    public virtual Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct) =>
        throw new NotSupportedException(nameof(DecodeAsync));
}
