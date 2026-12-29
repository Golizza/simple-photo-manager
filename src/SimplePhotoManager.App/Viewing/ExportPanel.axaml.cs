using Avalonia.Controls;

namespace SimplePhotoManager.App;

/// <summary>
/// The export box and the strip of the export running in the background, laid over the viewing and editing screens.
/// </summary>
/// <remarks>Everything is bound to <see cref="Presentation.ExportViewModel"/>; there is no code behind.</remarks>
internal sealed partial class ExportPanel : UserControl
{
    /// <summary>
    /// Creates the panel from its markup.
    /// </summary>
    public ExportPanel()
    {
        InitializeComponent();
    }
}
