using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Stand-in Recycle Bin for operating systems without a real one: nothing can be moved to it, so nothing is ever
/// deleted (docs/architecture.md §5.3).
/// </summary>
internal sealed class EmptyRecycleBin : IRecycleBin
{
    /// <inheritdoc/>
    /// <remarks>Always <see langword="false"/>.</remarks>
    public bool IsAvailable(string path) => false;

    /// <inheritdoc/>
    /// <remarks>Never touches a file.</remarks>
    /// <exception cref="NotSupportedException">Always thrown, since there is no Recycle Bin.</exception>
    public void Send(IReadOnlyList<string> paths) =>
        throw new NotSupportedException("There is no Recycle Bin on this system.");
}
