namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Watches for memory cards being inserted and removed.
/// </summary>
public interface IVolumeWatcher : IDisposable
{
    /// <summary>
    /// Gets the memory cards that are inserted now: removable drives with a DCIM folder at their root.
    /// </summary>
    IReadOnlyList<RemovableVolume> Current { get; }

    /// <summary>
    /// Occurs when <see cref="Current"/> changes. It may be raised on a background thread.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>
    /// Starts watching; <see cref="Changed"/> is raised from then on.
    /// </summary>
    void Start();

    /// <summary>
    /// Asks the operating system to eject a card, like "Safely remove".
    /// </summary>
    /// <param name="rootPath">The root folder of the card to eject.</param>
    /// <param name="cancellationToken">A token that cancels the wait.</param>
    /// <returns>A task whose value is <see langword="true"/> when the card was ejected, or <see langword="false"/> when the system refused.</returns>
    Task<bool> EjectAsync(string rootPath, CancellationToken cancellationToken = default);
}
