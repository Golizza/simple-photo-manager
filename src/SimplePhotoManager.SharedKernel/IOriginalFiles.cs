namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// The only way to replace the content of an original photo, for "Lưu vào ảnh gốc" and "Khôi phục ảnh gốc"
/// (the one exception to AT-1 and AT-3 in docs/architecture.md §5.2).
/// </summary>
/// <remarks>Every member throws <see cref="IOException"/> for a path on a memory card (AT-2).</remarks>
public interface IOriginalFiles
{
    /// <summary>
    /// Gets the path of the backup of a photo, <c>&lt;folder&gt;/.photo/originals/&lt;file name&gt;</c>.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns>The full path of the backup, which may not exist.</returns>
    /// <exception cref="IOException">Thrown when the photo is on a memory card.</exception>
    string BackupPath(string photoPath);

    /// <summary>
    /// Tells whether the first original of a photo was already kept.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns><see langword="true"/> when the backup exists.</returns>
    /// <exception cref="IOException">Thrown when the photo is on a memory card.</exception>
    bool HasBackup(string photoPath);

    /// <summary>
    /// Copies the photo into its backup through a <c>.spm-part</c> file, compares every byte, then renames it. Does
    /// nothing when the backup exists, so the backup is never overwritten.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <exception cref="IOException">Thrown when the photo is on a memory card, or the copy differs from the photo.</exception>
    void EnsureBackup(string photoPath);

    /// <summary>
    /// Writes the content to a <c>.spm-part</c> file next to the photo, then replaces the photo with it.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <param name="content">The new content of the photo.</param>
    /// <exception cref="IOException">
    /// Thrown when the photo is on a memory card, or has no backup yet, or the file cannot be written.
    /// </exception>
    void Replace(string photoPath, Stream content);

    /// <summary>
    /// Copies the backup into a <c>.spm-part</c> file next to the photo, then replaces the photo with it. The backup
    /// stays.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <exception cref="IOException">Thrown when the photo is on a memory card, or has no backup.</exception>
    void Restore(string photoPath);
}
