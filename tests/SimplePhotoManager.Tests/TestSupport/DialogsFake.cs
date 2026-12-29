using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Base of every <see cref="IDialogs"/> fake, and the fake for tests that only need dialogs that never open: every
/// member is virtual, records the call and cancels. A new member of the interface is added here only.
/// </summary>
internal class DialogsFake : IDialogs
{
    private readonly object _lock = new();
    private readonly List<(string Title, string Message, string Label)> _calls = new();

    /// <summary>
    /// Gets the calls made to the members not overridden, in order: title, message and button label (empty when the
    /// dialog has none).
    /// </summary>
    public IReadOnlyList<(string Title, string Message, string Label)> Calls
    {
        get
        {
            lock (_lock)
            {
                return _calls.ToList();
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>Records the call and answers "no".</remarks>
    public virtual Task<bool> ConfirmAsync(string title, string message, string confirmLabel)
    {
        _Record(title, message, confirmLabel);
        return Task.FromResult(false);
    }

    /// <inheritdoc/>
    /// <remarks>Records the call and cancels.</remarks>
    public virtual Task<string?> PickFolderAsync(string? start)
    {
        _Record(string.Empty, start ?? string.Empty, string.Empty);
        return Task.FromResult<string?>(null);
    }

    /// <inheritdoc/>
    /// <remarks>Records the call and cancels.</remarks>
    public virtual Task<string?> PromptAsync(string title, string message, string placeholder, string confirmLabel)
    {
        _Record(title, message, confirmLabel);
        return Task.FromResult<string?>(null);
    }

    /// <summary>
    /// Adds one call to <see cref="Calls"/>.
    /// </summary>
    /// <param name="title">The title of the dialog.</param>
    /// <param name="message">Its message.</param>
    /// <param name="label">Its button label.</param>
    private void _Record(string title, string message, string label)
    {
        lock (_lock)
        {
            _calls.Add((title, message, label));
        }
    }
}
