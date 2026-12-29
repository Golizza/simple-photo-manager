namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// The aspect ratio a crop is locked to.
/// </summary>
public enum CropAspect
{
    /// <summary>
    /// No locked ratio.
    /// </summary>
    Free,

    /// <summary>
    /// The ratio of the photo after quarter turns.
    /// </summary>
    Original,

    /// <summary>
    /// A square, 1:1.
    /// </summary>
    Square,

    /// <summary>
    /// A ratio of 4:5.
    /// </summary>
    Ratio4x5,

    /// <summary>
    /// A ratio of 3:2.
    /// </summary>
    Ratio3x2,

    /// <summary>
    /// A ratio of 16:9.
    /// </summary>
    Ratio16x9,

    /// <summary>
    /// A ratio of 9:16.
    /// </summary>
    Ratio9x16,
}
