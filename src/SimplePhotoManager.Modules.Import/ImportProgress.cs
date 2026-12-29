namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// How far an import has come.
/// </summary>
/// <param name="DoneFiles">The number of files handled so far.</param>
/// <param name="TotalFiles">The number of files to handle.</param>
/// <param name="DoneBytes">The number of bytes handled so far.</param>
/// <param name="TotalBytes">The number of bytes to handle.</param>
public sealed record ImportProgress(int DoneFiles, int TotalFiles, long DoneBytes, long TotalBytes);
