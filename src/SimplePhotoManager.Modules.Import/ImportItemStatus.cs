namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// The state of one file in an import plan.
/// </summary>
public enum ImportItemStatus
{
    /// <summary>The file has not been imported.</summary>
    New,

    /// <summary>The file was imported before and still exists at the target.</summary>
    AlreadyImported,

    /// <summary>The file kind cannot be imported.</summary>
    Unsupported,
}
