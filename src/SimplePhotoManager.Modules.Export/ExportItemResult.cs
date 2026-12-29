namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// The result of exporting one photo.
/// </summary>
/// <param name="SourcePath">The path of the photo that was exported.</param>
/// <param name="Outcome">How the export ended.</param>
/// <param name="TargetPath">The path of the written file, or <see langword="null"/> when none was written.</param>
/// <param name="Error">The reason of a failure, or <see langword="null"/> when there was none.</param>
public sealed record ExportItemResult(string SourcePath, ExportOutcome Outcome, string? TargetPath, string? Error);
