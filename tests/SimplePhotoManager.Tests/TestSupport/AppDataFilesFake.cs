using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Base of every <see cref="IAppDataFiles"/> fake: every member is virtual and, unless overridden, passes the call to
/// the inner implementation, or throws when there is none. A new member of the interface is added here only.
/// </summary>
internal class AppDataFilesFake : IAppDataFiles
{
    private readonly IAppDataFiles? _inner;

    /// <summary>
    /// Initializes the fake around <paramref name="inner"/>.
    /// </summary>
    /// <param name="inner">The implementation calls go to; <see langword="null"/> when every member is overridden.</param>
    public AppDataFilesFake(IAppDataFiles? inner = null) => _inner = inner;

    /// <summary>
    /// Gets the implementation that members not overridden call.
    /// </summary>
    protected IAppDataFiles Inner => _inner ?? throw new NotSupportedException("No inner IAppDataFiles.");

    /// <inheritdoc/>
    public virtual string? ReadText(string path) => Inner.ReadText(path);

    /// <inheritdoc/>
    public virtual bool CanWrite(string directory) => Inner.CanWrite(directory);

    /// <inheritdoc/>
    public virtual void WriteText(string path, string content) => Inner.WriteText(path, content);
}
