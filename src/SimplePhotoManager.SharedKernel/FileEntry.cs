namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Describes one file found by <see cref="IReadOnlyFiles"/>.
/// </summary>
/// <param name="Path">The full path of the file.</param>
/// <param name="Length">The size of the file in bytes.</param>
/// <param name="LastWriteTimeUtc">The last write time of the file, in UTC.</param>
public sealed record FileEntry(string Path, long Length, DateTime LastWriteTimeUtc);
