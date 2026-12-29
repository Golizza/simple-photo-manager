using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// One viewable item of a folder: a single photo, or a JPEG with its RAW pair.
/// </summary>
/// <param name="Primary">The file that is shown, the JPEG of a pair.</param>
/// <param name="Kind">The kind of <paramref name="Primary"/>.</param>
/// <param name="PairedRaw">The RAW file paired with <paramref name="Primary"/>, or <see langword="null"/>.</param>
/// <param name="TakenAt">The local capture time.</param>
public sealed record PhotoItem(FileEntry Primary, FileKind Kind, FileEntry? PairedRaw, DateTime TakenAt)
{
    /// <summary>
    /// Gets a value indicating whether a RAW file is paired with the primary file.
    /// </summary>
    public bool IsPair => PairedRaw is not null;

    /// <summary>
    /// Gets the path of the primary file followed by the path of the paired RAW file, if any.
    /// </summary>
    public IReadOnlyList<string> AllPaths =>
        PairedRaw is null ? new[] { Primary.Path } : new[] { Primary.Path, PairedRaw.Path };
}
