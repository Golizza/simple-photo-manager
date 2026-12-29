namespace SimplePhotoManager.Presentation;

/// <summary>
/// Asks the user something. Questions are shown inside the main window, never as a floating window (UX-1).
/// </summary>
public interface IDialogs
{
    /// <summary>
    /// Asks the user to confirm an action.
    /// </summary>
    /// <param name="title">The short title of the question.</param>
    /// <param name="message">The sentence that explains what will happen.</param>
    /// <param name="confirmLabel">The text of the button that confirms.</param>
    /// <returns><see langword="true"/> when the user confirmed; <see langword="false"/> when the user cancelled.</returns>
    Task<bool> ConfirmAsync(string title, string message, string confirmLabel);

    /// <summary>
    /// Lets the user choose a folder.
    /// </summary>
    /// <param name="start">The folder shown first; <see langword="null"/> lets the system choose.</param>
    /// <returns>The full path of the chosen folder, or <see langword="null"/> when the user cancelled.</returns>
    Task<string?> PickFolderAsync(string? start);

    /// <summary>
    /// Asks the user to type one line of text, such as the path of a network location.
    /// </summary>
    /// <param name="title">The short title of the question.</param>
    /// <param name="message">The sentence that explains what to type.</param>
    /// <param name="placeholder">The example shown in the box while it is empty.</param>
    /// <param name="confirmLabel">The text of the button that confirms.</param>
    /// <returns>The typed text, or <see langword="null"/> when the user cancelled.</returns>
    Task<string?> PromptAsync(string title, string message, string placeholder, string confirmLabel);
}
