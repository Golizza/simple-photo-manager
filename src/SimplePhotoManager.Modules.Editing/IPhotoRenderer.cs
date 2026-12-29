using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// Renders a photo with its edits applied.
/// </summary>
public interface IPhotoRenderer
{
    /// <summary>
    /// Applies the geometry edits and then the colour adjustments to a photo.
    /// </summary>
    /// <param name="source">The source photo, which is not modified.</param>
    /// <param name="edit">The edits to apply.</param>
    /// <param name="grainSeed">The seed of the grain pattern.</param>
    /// <returns>A new image with the edits applied.</returns>
    PixelImage Render(PixelImage source, PhotoEdit edit, uint grainSeed);
}
