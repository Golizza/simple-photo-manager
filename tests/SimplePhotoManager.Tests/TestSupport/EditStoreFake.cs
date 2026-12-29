using SimplePhotoManager.Modules.Editing;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Base of every <see cref="IEditStore"/> fake: every member is virtual and, unless overridden, passes the call to the
/// inner store, or throws when there is none. A new member of the interface is added here only.
/// </summary>
internal class EditStoreFake : IEditStore
{
    private readonly IEditStore? _inner;

    /// <summary>
    /// Initializes the fake around <paramref name="inner"/>.
    /// </summary>
    /// <param name="inner">The store calls go to; <see langword="null"/> when every member is overridden.</param>
    public EditStoreFake(IEditStore? inner = null) => _inner = inner;

    /// <summary>
    /// Gets the store that members not overridden call.
    /// </summary>
    protected IEditStore Inner => _inner ?? throw new NotSupportedException("No inner IEditStore.");

    /// <inheritdoc/>
    public virtual bool CanWrite(string directory) => Inner.CanWrite(directory);

    /// <inheritdoc/>
    public virtual PhotoEdit Load(string photoPath) => Inner.Load(photoPath);

    /// <inheritdoc/>
    public virtual void Save(string photoPath, PhotoEdit edit) => Inner.Save(photoPath, edit);
}
