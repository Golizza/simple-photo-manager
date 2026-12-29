using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// A file found on the import source together with its kind and metadata.
/// </summary>
/// <param name="Entry">The file as listed by <see cref="IReadOnlyFiles"/>.</param>
/// <param name="Kind">The kind of the file.</param>
/// <param name="Metadata">The metadata read from the file.</param>
public sealed record SourceFile(FileEntry Entry, FileKind Kind, PhotoMetadata Metadata);
