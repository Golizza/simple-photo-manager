namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// The result of a preset catalog operation.
/// </summary>
public enum PresetError
{
    /// <summary>The operation succeeded.</summary>
    None,

    /// <summary>The name is empty after trimming.</summary>
    EmptyName,

    /// <summary>The name is longer than 40 characters.</summary>
    NameTooLong,

    /// <summary>Another preset already has the name.</summary>
    DuplicateName,

    /// <summary>No editable preset has the identifier.</summary>
    NotFound,

    /// <summary>The imported text is not a valid preset file.</summary>
    InvalidFile,
}
