namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// All edits of one photo: colour adjustments and geometry.
/// </summary>
/// <param name="Adjustments">The colour adjustments.</param>
/// <param name="Geometry">The geometry edits.</param>
public sealed record PhotoEdit(AdjustmentSettings Adjustments, GeometrySettings Geometry)
{
    /// <summary>
    /// Gets the edit that leaves the photo unchanged.
    /// </summary>
    public static PhotoEdit Default { get; } = new(AdjustmentSettings.Default, GeometrySettings.Default);
}
