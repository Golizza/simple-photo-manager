namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// How far an export has come.
/// </summary>
/// <param name="Done">The number of photos that are finished.</param>
/// <param name="Total">The number of photos in the export.</param>
public sealed record ExportProgress(int Done, int Total);
