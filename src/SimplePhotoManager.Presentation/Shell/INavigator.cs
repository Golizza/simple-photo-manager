namespace SimplePhotoManager.Presentation;

/// <summary>
/// Moves between the screens of the main window.
/// </summary>
public interface INavigator
{
    /// <summary>
    /// Gets the screen that is open.
    /// </summary>
    Screen Current { get; }

    /// <summary>
    /// Opens the import screen.
    /// </summary>
    /// <param name="sourceRoot">
    /// The memory card or folder to import from; <see langword="null"/> keeps the source chosen before.
    /// </param>
    void OpenImport(string? sourceRoot);

    /// <summary>
    /// Opens the viewing screen.
    /// </summary>
    /// <param name="path">The photo or folder to show.</param>
    void OpenViewing(string path);

    /// <summary>
    /// Opens the editing screen.
    /// </summary>
    /// <param name="photoPath">The photo to edit.</param>
    void OpenEditing(string photoPath);

    /// <summary>
    /// Opens the settings screen.
    /// </summary>
    void OpenSettings();

    /// <summary>
    /// Goes back to the screen that was open before; does nothing when there is none.
    /// </summary>
    void Back();
}
