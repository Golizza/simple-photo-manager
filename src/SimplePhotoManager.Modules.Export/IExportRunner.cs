namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// Exports edited photos as JPEG files.
/// </summary>
public interface IExportRunner
{
    /// <summary>
    /// Exports the photos and gives one result per photo, in the order of the input.
    /// </summary>
    /// <param name="photoPaths">The photos to export.</param>
    /// <param name="options">The choices of the user.</param>
    /// <param name="progress">Receives progress reports, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the export; finished photos are kept and the rest are cancelled.</param>
    /// <returns>The result of each photo, in the order of <paramref name="photoPaths"/>.</returns>
    Task<IReadOnlyList<ExportItemResult>> RunAsync(
        IReadOnlyList<string> photoPaths, ExportOptions options, IProgress<ExportProgress>? progress, CancellationToken ct);
}
