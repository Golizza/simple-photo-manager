using SimplePhotoManager.Modules.Library;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Base of every <see cref="IPhotoFolder"/> fake: every member is virtual. The fakes share no behavior, so a member
/// that is not overridden throws. A new member of the interface is added here only.
/// </summary>
internal class PhotoFolderFake : IPhotoFolder
{
    /// <inheritdoc/>
    public virtual Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct) =>
        throw new NotSupportedException(nameof(ListAsync));

    /// <inheritdoc/>
    public virtual IReadOnlyList<string> ListRoots() => throw new NotSupportedException(nameof(ListRoots));

    /// <inheritdoc/>
    public virtual IReadOnlyList<string> ListSubfolders(string directory) =>
        throw new NotSupportedException(nameof(ListSubfolders));
}
