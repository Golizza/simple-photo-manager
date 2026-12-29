namespace SimplePhotoManager.Presentation;

/// <summary>
/// Runs work on the user interface thread, so that view models change their properties there.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>
    /// Queues an action to run on the user interface thread and returns without waiting for it.
    /// </summary>
    /// <param name="action">The action to run.</param>
    void Post(Action action);
}
