namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// What the app keeps in the <c>.photo</c> folders next to photos, or how much of it was deleted.
/// </summary>
/// <param name="Folders">The number of photo folders that hold hidden data.</param>
/// <param name="Edits">The number of edit files.</param>
/// <param name="Picks">The number of Pick files.</param>
/// <param name="Originals">The number of saved originals.</param>
/// <param name="Bytes">The total size of all these files in bytes.</param>
/// <param name="Skipped">The number of items left alone, such as folders on a memory card or files in use.</param>
public sealed record HiddenDataSummary(int Folders, int Edits, int Picks, int Originals, long Bytes, int Skipped);
