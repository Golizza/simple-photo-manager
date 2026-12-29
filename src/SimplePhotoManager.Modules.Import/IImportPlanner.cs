namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// Builds import plans.
/// </summary>
public interface IImportPlanner
{
    /// <summary>
    /// Plans the import of a group of files.
    /// </summary>
    /// <param name="files">The files found on the source.</param>
    /// <param name="request">The choices of the user.</param>
    /// <returns>The plan, with one item per file.</returns>
    ImportPlan Plan(IReadOnlyList<SourceFile> files, ImportRequest request);
}
