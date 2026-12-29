using Avalonia.Threading;
using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.App.Composition;

/// <summary>
/// Runs work on the Avalonia user interface thread.
/// </summary>
internal sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    /// <inheritdoc/>
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
