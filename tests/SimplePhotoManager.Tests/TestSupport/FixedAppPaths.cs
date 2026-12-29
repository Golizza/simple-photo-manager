using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// An <see cref="IAppPaths"/> with a fixed data directory and a settable Pictures folder.
/// </summary>
internal sealed class FixedAppPaths : IAppPaths
{
    /// <inheritdoc/>
    public string DataDirectory => "/data";

    /// <summary>
    /// Gets or sets the Pictures folder; empty by default, like a system that has none.
    /// </summary>
    public string PicturesDirectory { get; set; } = string.Empty;
}
