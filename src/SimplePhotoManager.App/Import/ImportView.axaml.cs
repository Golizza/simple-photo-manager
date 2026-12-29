using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.App;

/// <summary>
/// The import screen: source, target folder, template, event and the grid of files grouped by day.
/// </summary>
internal sealed partial class ImportView : UserControl
{
    /// <summary>
    /// Creates the view from its markup.
    /// </summary>
    public ImportView() => InitializeComponent();

    /// <summary>
    /// Tells the view model whether a cell is on screen, so only visible cells decode their thumbnail.
    /// </summary>
    /// <param name="sender">The border of the cell.</param>
    /// <param name="e">The part of the cell that the scroll viewer shows.</param>
    private void OnCellViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        if (sender is not Control { DataContext: ImportPhotoCell cell } control || DataContext is not ImportViewModel viewModel)
        {
            return;
        }

        var viewport = e.EffectiveViewport;
        var visible = viewport.Width > 0 && viewport.Height > 0 && viewport.Intersects(new Rect(control.Bounds.Size));
        if (visible)
        {
            viewModel.ShowCell(cell);
        }
        else
        {
            viewModel.HideCell(cell);
        }
    }
}
