namespace SimplePhotoManager.Presentation;

/// <summary>
/// The screens shown inside the main window.
/// </summary>
public enum Screen
{
    /// <summary>Copies photos from a memory card or a folder.</summary>
    Import,

    /// <summary>Browses folders and looks at photos.</summary>
    Viewing,

    /// <summary>Edits one photo.</summary>
    Editing,

    /// <summary>Changes the settings of the app.</summary>
    Settings,
}
