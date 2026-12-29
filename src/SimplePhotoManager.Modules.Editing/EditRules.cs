using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// The rules about which files can be edited.
/// </summary>
public static class EditRules
{
    /// <summary>
    /// Tells whether a file of a kind can be edited. Only JPEG files can.
    /// </summary>
    /// <param name="kind">The kind of the file.</param>
    /// <returns><see langword="true"/> for <see cref="FileKind.Jpeg"/>; otherwise <see langword="false"/>.</returns>
    public static bool CanEdit(FileKind kind) => kind == FileKind.Jpeg;
}
