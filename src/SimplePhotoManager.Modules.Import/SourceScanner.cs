using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Import;

/// <inheritdoc cref="ISourceScanner"/>
internal sealed class SourceScanner : ISourceScanner
{
    private readonly IReadOnlyFiles _files;
    private readonly IMetadataReader _reader;

    /// <summary>
    /// Creates a scanner that lists files and reads their metadata through the given services.
    /// </summary>
    /// <param name="files">The read-only file access used to list and open files.</param>
    /// <param name="reader">The reader that extracts photo metadata from a stream.</param>
    public SourceScanner(IReadOnlyFiles files, IMetadataReader reader)
    {
        _files = files;
        _reader = reader;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<SourceFile>> ScanAsync(string root, CancellationToken ct)
    {
        var result = new List<SourceFile>();
        foreach (var entry in _files.Enumerate(root, recursive: true))
        {
            ct.ThrowIfCancellationRequested();
            var kind = FileKinds.FromPath(entry.Path);
            PhotoMetadata metadata;
            using (var stream = _files.OpenRead(entry.Path))
            {
                metadata = _reader.Read(stream, _FileName(entry.Path));
            }

            result.Add(new SourceFile(entry, kind, metadata));
        }

        return Task.FromResult<IReadOnlyList<SourceFile>>(result);
    }

    /// <summary>
    /// Gets the file name part of a path, accepting both <c>/</c> and <c>\</c> as separators.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The text after the last separator, or the whole path when there is none.</returns>
    private static string _FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
}
