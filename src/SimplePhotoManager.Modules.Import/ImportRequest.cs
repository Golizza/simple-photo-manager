namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// The choices the user made for an import.
/// </summary>
/// <param name="CardRoot">The root of the memory card, or <see langword="null"/> when the source is a normal folder.</param>
/// <param name="TargetRoot">The folder to import into.</param>
/// <param name="Template">The folder template for the target paths.</param>
/// <param name="Event">The event name used by the template.</param>
/// <param name="Names">The camera names chosen by the user.</param>
public sealed record ImportRequest(
    string? CardRoot, string TargetRoot, FolderTemplate Template, string Event, CameraNames Names);
