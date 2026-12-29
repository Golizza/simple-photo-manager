using Avalonia.Controls;

namespace SimplePhotoManager.App;

/// <summary>
/// The box that edits a folder template, shown over the import screen inside the window.
/// </summary>
internal sealed partial class TemplateEditorView : UserControl
{
    /// <summary>
    /// Creates the view from its markup.
    /// </summary>
    public TemplateEditorView() => InitializeComponent();
}
