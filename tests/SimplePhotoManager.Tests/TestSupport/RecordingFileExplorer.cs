using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using SimplePhotoManager.Tests.Platform;
using Xunit;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// An <see cref="IFileExplorer"/> that records every call and answers with a set result.
/// </summary>
internal class RecordingFileExplorer : IFileExplorer
{
    /// <summary>
    /// Gets the paths that were passed to <see cref="Show"/>, in order.
    /// </summary>
    public List<string> Shown { get; } = new();

    /// <summary>
    /// Gets or sets the answer of <see cref="Show"/>.
    /// </summary>
    public bool Result { get; set; } = true;

    /// <inheritdoc/>
    public bool Show(string path)
    {
        Shown.Add(path);
        return Result;
    }

    /// <summary>
    /// Gets the paths that were passed to <see cref="OpenWithAsync"/>, in order.
    /// </summary>
    public List<string> OpenedWith { get; } = new();

    /// <summary>
    /// Gets or sets the answer of <see cref="OpenWithAsync"/>.
    /// </summary>
    public bool OpenWithResult { get; set; } = true;

    /// <inheritdoc/>
    public virtual Task<bool> OpenWithAsync(string path)
    {
        OpenedWith.Add(path);
        return Task.FromResult(OpenWithResult);
    }
}
