namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// Copies the selected files of an import plan and checks every copy.
/// </summary>
public interface IImportRunner
{
    /// <summary>
    /// Runs an import plan.
    /// </summary>
    /// <param name="plan">The plan to run.</param>
    /// <param name="selectedPaths">The source paths of the files the user selected.</param>
    /// <param name="progress">Receives progress after each selected file, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the import.</param>
    /// <returns>One result per planned item, in plan order.</returns>
    Task<ImportResult> RunAsync(
        ImportPlan plan, IReadOnlySet<string> selectedPaths, IProgress<ImportProgress>? progress, CancellationToken ct);
}
