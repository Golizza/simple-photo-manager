namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// How the export of one photo ended.
/// </summary>
public enum ExportOutcome
{
    /// <summary>The JPEG file was written.</summary>
    Exported,

    /// <summary>The photo could not be exported and nothing was left behind.</summary>
    Failed,

    /// <summary>The export was cancelled before this photo was finished.</summary>
    Cancelled,
}
