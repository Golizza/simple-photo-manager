namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Why an image could not be decoded.
/// </summary>
public enum DecodeError
{
    /// <summary>
    /// The image was decoded.
    /// </summary>
    None,

    /// <summary>
    /// The file is damaged or cannot be read.
    /// </summary>
    Corrupt,

    /// <summary>
    /// The RAW file has no preview embedded by the camera.
    /// </summary>
    NoEmbeddedPreview,

    /// <summary>
    /// The format of the file cannot be decoded yet.
    /// </summary>
    NotSupported,
}
