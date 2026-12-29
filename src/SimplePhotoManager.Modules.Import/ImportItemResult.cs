namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// The result for one file of an import plan.
/// </summary>
/// <param name="Item">The planned item.</param>
/// <param name="Outcome">What happened to the item.</param>
/// <param name="TargetPath">The path of the file at the target, or <see langword="null"/> when there is none.</param>
/// <param name="Error">The reason the copy failed, or <see langword="null"/>.</param>
public sealed record ImportItemResult(ImportItem Item, ImportOutcome Outcome, string? TargetPath, string? Error);
