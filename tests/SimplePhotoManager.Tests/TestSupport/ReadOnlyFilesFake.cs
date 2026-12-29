using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Base of every <see cref="IReadOnlyFiles"/> fake: each member is virtual and, unless overridden, passes the call to
/// an inner implementation, by default the real one from <c>AddCommonPlatform()</c>. A new member of the interface is
/// added here only.
/// </summary>
internal class ReadOnlyFilesFake : IReadOnlyFiles
{
    private static readonly Lazy<IReadOnlyFiles> _Real = new(() =>
        new ServiceCollection().AddCommonPlatform().BuildServiceProvider().GetRequiredService<IReadOnlyFiles>());

    /// <summary>
    /// Initializes the fake around <paramref name="inner"/>.
    /// </summary>
    /// <param name="inner">The implementation calls go to; the real one when <see langword="null"/>.</param>
    public ReadOnlyFilesFake(IReadOnlyFiles? inner = null) => Inner = inner ?? _Real.Value;

    /// <summary>
    /// Gets the implementation that members not overridden call.
    /// </summary>
    protected IReadOnlyFiles Inner { get; }

    /// <inheritdoc/>
    public virtual bool FileExists(string path) => Inner.FileExists(path);

    /// <inheritdoc/>
    public virtual bool DirectoryExists(string path) => Inner.DirectoryExists(path);

    /// <inheritdoc/>
    public virtual IEnumerable<FileEntry> Enumerate(string directory, bool recursive) => Inner.Enumerate(directory, recursive);

    /// <inheritdoc/>
    public virtual IEnumerable<string> EnumerateDirectories(string directory) => Inner.EnumerateDirectories(directory);

    /// <inheritdoc/>
    public virtual IReadOnlyList<string> GetRoots() => Inner.GetRoots();

    /// <inheritdoc/>
    public virtual string GetVolumeLabel(string root) => Inner.GetVolumeLabel(root);

    /// <inheritdoc/>
    public virtual bool IsNetworkPath(string path) => Inner.IsNetworkPath(path);

    /// <inheritdoc/>
    public virtual bool CanReach(string path, TimeSpan timeout) => Inner.CanReach(path, timeout);

    /// <inheritdoc/>
    public virtual Stream OpenRead(string path) => Inner.OpenRead(path);
}
