using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Stand-in for operating systems where the app cannot open the file manager yet.
/// </summary>
internal sealed class EmptyFileExplorer : IFileExplorer
{
    /// <inheritdoc/>
    /// <remarks>Opens nothing and always answers <see langword="false"/>.</remarks>
    public bool Show(string path) => false;

    /// <inheritdoc/>
    /// <remarks>Opens nothing and always answers <see langword="false"/>.</remarks>
    public Task<bool> OpenWithAsync(string path) => Task.FromResult(false);
}
