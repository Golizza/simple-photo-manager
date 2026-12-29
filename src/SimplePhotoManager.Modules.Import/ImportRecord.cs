namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// A file that was imported before.
/// </summary>
/// <param name="FileName">The original file name.</param>
/// <param name="Length">The size of the file in bytes.</param>
/// <param name="TakenAt">The time the photo was taken, in UTC.</param>
/// <param name="TargetPath">The path the file was copied to.</param>
public sealed record ImportRecord(string FileName, long Length, DateTime TakenAt, string TargetPath);
