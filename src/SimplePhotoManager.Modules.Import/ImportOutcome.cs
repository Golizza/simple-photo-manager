namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// What happened to one file of an import plan.
/// </summary>
public enum ImportOutcome
{
    /// <summary>The file was copied and verified.</summary>
    Imported,

    /// <summary>An identical file is already at the target.</summary>
    AlreadyThere,

    /// <summary>The file could not be copied correctly.</summary>
    Failed,

    /// <summary>The file kind cannot be imported.</summary>
    Unsupported,

    /// <summary>The file was not selected.</summary>
    NotSelected,

    /// <summary>The import was cancelled before the file was copied.</summary>
    Cancelled,
}
