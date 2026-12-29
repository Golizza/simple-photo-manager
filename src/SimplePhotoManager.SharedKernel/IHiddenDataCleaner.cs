namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Counts and deletes the hidden data that the app keeps next to photos. It is the only place that deletes data in
/// <c>.photo</c> folders and saved originals.
/// </summary>
public interface IHiddenDataCleaner
{
    /// <summary>
    /// Counts the hidden data in every remembered folder without changing anything.
    /// </summary>
    /// <param name="ct">Cancels the counting.</param>
    /// <returns>The counts.</returns>
    HiddenDataSummary Measure(CancellationToken ct);

    /// <summary>
    /// Deletes the hidden data in every remembered folder that is not on a memory card.
    /// </summary>
    /// <param name="progress">Receives the number of files deleted so far; may be <see langword="null"/>.</param>
    /// <param name="ct">Stops the deleting after the file being deleted.</param>
    /// <returns>The counts of what was deleted, and how many items were skipped.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled.</exception>
    HiddenDataSummary Clean(IProgress<int>? progress, CancellationToken ct);
}
