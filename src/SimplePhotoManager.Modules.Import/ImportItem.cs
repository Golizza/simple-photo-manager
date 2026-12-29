namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// One file in an import plan.
/// </summary>
/// <param name="Source">The source file.</param>
/// <param name="Status">The state of the file.</param>
/// <param name="TargetPath">The planned target path, or <see langword="null"/> when the file is unsupported.</param>
/// <param name="UsedFileDate">Whether the file date was used because the photo has no taken time.</param>
/// <param name="SelectedByDefault">Whether the file is selected for import by default.</param>
public sealed record ImportItem(
    SourceFile Source, ImportItemStatus Status, string? TargetPath, bool UsedFileDate, bool SelectedByDefault);
