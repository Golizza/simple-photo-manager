using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// What the template editor needs to know about one source file to show where it will be copied.
/// </summary>
/// <param name="FileName">The file name, kept as it is on the card.</param>
/// <param name="Model">The camera model written in the photo, or <see langword="null"/> when there is none.</param>
/// <param name="Make">The camera maker written in the photo, or <see langword="null"/> when there is none.</param>
/// <param name="TakenAt">The local shooting time, chosen the same way the import planner chooses it.</param>
/// <param name="Kind">The kind of the file.</param>
internal sealed record TemplatePreviewFile(string FileName, string? Model, string? Make, DateTime TakenAt, FileKind Kind);
