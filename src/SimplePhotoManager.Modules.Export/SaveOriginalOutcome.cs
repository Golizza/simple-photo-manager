namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// How saving an edit into the original photo, or restoring the first original, ended.
/// </summary>
public enum SaveOriginalOutcome
{
    /// <summary>The photo was changed.</summary>
    Saved,

    /// <summary>The edit is the default one, so there was nothing to write.</summary>
    NothingToSave,

    /// <summary>The photo cannot be changed: not a JPEG, on a memory card, in a read-only folder, or no backup.</summary>
    NotAllowed,

    /// <summary>A step failed; the photo and its edit are as before the failed step.</summary>
    Failed,
}
