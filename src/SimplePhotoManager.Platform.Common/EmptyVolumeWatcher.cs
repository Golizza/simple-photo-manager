using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Stand-in watcher for operating systems without a real one: it never sees a memory card.
/// </summary>
internal sealed class EmptyVolumeWatcher : IVolumeWatcher
{
    /// <inheritdoc/>
    /// <remarks>Always empty.</remarks>
    public IReadOnlyList<RemovableVolume> Current { get; } = [];

    /// <inheritdoc/>
    /// <remarks>Never raised, so handlers are not kept.</remarks>
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <inheritdoc/>
    /// <remarks>Does nothing.</remarks>
    public void Start()
    {
    }

    /// <inheritdoc/>
    /// <remarks>Ejects nothing.</remarks>
    public Task<bool> EjectAsync(string rootPath, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
