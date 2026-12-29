using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// An <see cref="IUiDispatcher"/> that runs every action at once on the calling thread.
/// </summary>
internal sealed class InlineDispatcher : IUiDispatcher
{
    /// <inheritdoc/>
    public void Post(Action action) => action();
}
