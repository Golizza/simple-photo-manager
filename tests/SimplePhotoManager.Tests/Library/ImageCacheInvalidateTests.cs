using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Library;

/// <summary>
/// An <see cref="IImageDecoder"/> that answers with a tiny image and counts the calls.
/// </summary>
internal sealed class CountingDecoder : ImageDecoderFake
{
    private int _calls;

    /// <summary>
    /// Gets the number of times the decoder was asked to decode.
    /// </summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <inheritdoc/>
    public override Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(new DecodeResult(new PixelImage(2, 2, new byte[16]), DecodeError.None));
    }
}

public sealed class ImageCacheInvalidateTests
{
    [Fact]
    public async Task test_TC_3_10_17_invalidate_decodes_again()
    {
        var decoder = new CountingDecoder();
        var cache = new ImageCache(decoder, 64L * 1024 * 1024);
        const string path = "/photos/A.jpg";

        await cache.GetAsync(path, null, TestContext.Current.CancellationToken);
        Assert.Equal(1, decoder.Calls);
        cache.Invalidate(path);
        await cache.GetAsync(path, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, decoder.Calls);
    }

    [Fact]
    public async Task Invalidate_leaves_other_files_in_memory()
    {
        var decoder = new CountingDecoder();
        var cache = new ImageCache(decoder, 64L * 1024 * 1024);
        await cache.GetAsync("/photos/A.jpg", null, TestContext.Current.CancellationToken);
        await cache.GetAsync("/photos/B.jpg", null, TestContext.Current.CancellationToken);

        cache.Invalidate("/photos/A.jpg");
        await cache.GetAsync("/photos/B.jpg", null, TestContext.Current.CancellationToken);

        Assert.Equal(2, decoder.Calls);
    }
}
