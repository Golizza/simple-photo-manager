using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Import;

public sealed record TemplateValues(string Camera, string Make, DateTime TakenAt, FileKind Kind, string Event);
