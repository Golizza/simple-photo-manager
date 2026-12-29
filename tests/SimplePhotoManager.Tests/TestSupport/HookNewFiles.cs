using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// An <see cref="INewFiles"/> that counts calls and can fake the free space or wrap part streams.
/// </summary>
internal sealed class HookNewFiles : INewFiles
{
    private readonly INewFiles _inner;

    /// <summary>
    /// Creates the wrapper.
    /// </summary>
    /// <param name="inner">The real new-file access.</param>
    public HookNewFiles(INewFiles inner) => _inner = inner;

    /// <summary>
    /// Gets or sets the free space to report, or <see langword="null"/> to ask the real service.
    /// </summary>
    public long? FreeBytes { get; set; }

    /// <summary>
    /// Gets or sets a function that wraps the part stream of a final path.
    /// </summary>
    public Func<string, Stream, Stream>? WrapPart { get; set; }

    /// <summary>
    /// Gets how many times <see cref="CreatePart"/> was called.
    /// </summary>
    public int CreatePartCalls { get; private set; }

    /// <inheritdoc/>
    public long GetFreeBytes(string directory) => FreeBytes ?? _inner.GetFreeBytes(directory);

    /// <inheritdoc/>
    public Stream CreatePart(string finalPath)
    {
        CreatePartCalls++;
        var stream = _inner.CreatePart(finalPath);
        return WrapPart is null ? stream : WrapPart(finalPath, stream);
    }

    /// <inheritdoc/>
    public void CommitPart(string finalPath, DateTime? lastWriteTimeUtc) => _inner.CommitPart(finalPath, lastWriteTimeUtc);

    /// <inheritdoc/>
    public void DiscardPart(string finalPath) => _inner.DiscardPart(finalPath);
}
