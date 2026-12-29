namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// The reason an import plan was rejected.
/// </summary>
public enum ImportPlanError
{
    /// <summary>The plan is valid.</summary>
    None,

    /// <summary>The target folder is on a memory card.</summary>
    TargetOnCard,
}
