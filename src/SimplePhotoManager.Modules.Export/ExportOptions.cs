namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// The choices of the user for exporting photos as JPEG files.
/// </summary>
public sealed record ExportOptions
{
    /// <summary>
    /// Gets the JPEG quality, from 60 to 100.
    /// </summary>
    public int Quality { get; init; } = 90;

    /// <summary>
    /// Gets how large the exported photos are.
    /// </summary>
    public ExportSize Size { get; init; } = ExportSize.Original;

    /// <summary>
    /// Gets the folder that receives the exported files; <see langword="null"/> means a sub-folder named "Xuat"
    /// next to each photo.
    /// </summary>
    public string? TargetDirectory { get; init; }

    /// <summary>
    /// Gets a value indicating whether the GPS position is kept in the exported files.
    /// </summary>
    public bool KeepGps { get; init; } = true;
}
