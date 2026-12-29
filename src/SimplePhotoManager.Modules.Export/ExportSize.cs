namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// How large an exported photo is: the original size or a fixed length of the long edge.
/// </summary>
public enum ExportSize
{
    /// <summary>Keeps the size of the edited photo.</summary>
    Original,

    /// <summary>Shrinks the long edge to 4096 pixels.</summary>
    Edge4096,

    /// <summary>Shrinks the long edge to 2048 pixels.</summary>
    Edge2048,

    /// <summary>Shrinks the long edge to 1080 pixels.</summary>
    Edge1080,
}
