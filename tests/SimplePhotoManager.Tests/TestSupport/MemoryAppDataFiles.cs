using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// An <see cref="IAppDataFiles"/> that keeps files in memory and remembers every write.
/// </summary>
internal sealed class MemoryAppDataFiles : AppDataFilesFake
{
    /// <summary>
    /// Gets the files by path, with <c>/</c> as separator.
    /// </summary>
    public Dictionary<string, string> Files { get; } = new();

    /// <summary>
    /// Gets every write in order.
    /// </summary>
    public List<(string Path, string Content)> Writes { get; } = new();

    /// <inheritdoc/>
    public override string? ReadText(string path) => Files.TryGetValue(path.Replace('\\', '/'), out var text) ? text : null;

    /// <inheritdoc/>
    public override bool CanWrite(string directory) => true;

    /// <inheritdoc/>
    public override void WriteText(string path, string content)
    {
        var key = path.Replace('\\', '/');
        Writes.Add((key, content));
        Files[key] = content;
    }
}
