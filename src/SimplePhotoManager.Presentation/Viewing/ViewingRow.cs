namespace SimplePhotoManager.Presentation;

/// <summary>
/// One row of the grid of the viewing screen. The grid is a list of rows so that only the rows on screen are built.
/// </summary>
public sealed class ViewingRow
{
    /// <summary>
    /// Creates a row.
    /// </summary>
    /// <param name="cells">The cells of the row, left to right.</param>
    /// <param name="height">The height of the row in pixels, gap included.</param>
    internal ViewingRow(IReadOnlyList<ViewingPhotoCell> cells, double height)
    {
        Cells = cells;
        Height = height;
    }

    /// <summary>
    /// Gets the cells of the row, left to right.
    /// </summary>
    public IReadOnlyList<ViewingPhotoCell> Cells { get; }

    /// <summary>
    /// Gets the height of the row in pixels, gap included.
    /// </summary>
    public double Height { get; }
}
