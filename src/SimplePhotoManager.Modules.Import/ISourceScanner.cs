namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// Scans an import source for files.
/// </summary>
public interface ISourceScanner
{
    /// <summary>
    /// Scans a folder and all its sub-folders.
    /// </summary>
    /// <param name="root">The folder to scan.</param>
    /// <param name="ct">A token to cancel the scan.</param>
    /// <returns>Every file found, including unsupported ones.</returns>
    Task<IReadOnlyList<SourceFile>> ScanAsync(string root, CancellationToken ct);
}
