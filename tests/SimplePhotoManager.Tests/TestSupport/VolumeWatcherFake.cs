using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Base of every <see cref="IVolumeWatcher"/> fake, and the fake for tests that choose which cards are inserted: every
/// member is virtual. A new member of the interface is added here only.
/// </summary>
internal class VolumeWatcherFake : IVolumeWatcher
{
    /// <inheritdoc/>
    public virtual IReadOnlyList<RemovableVolume> Current { get; set; } = [];

    /// <inheritdoc/>
    public virtual event EventHandler? Changed;

    /// <inheritdoc/>
    public virtual void Start()
    {
    }

    /// <summary>
    /// Gets the roots passed to <see cref="EjectAsync"/>, in call order.
    /// </summary>
    public List<string> Ejected { get; } = new();

    /// <summary>
    /// Gets or sets the answer of <see cref="EjectAsync"/>.
    /// </summary>
    public bool EjectResult { get; set; } = true;

    /// <summary>
    /// Gets or sets a source that <see cref="EjectAsync"/> waits for; <see langword="null"/> answers at once.
    /// </summary>
    public TaskCompletionSource<bool>? EjectGate { get; set; }

    /// <summary>
    /// Gets or sets an action run when <see cref="EjectAsync"/> is called, before it answers.
    /// </summary>
    public Action<string>? OnEject { get; set; }

    /// <inheritdoc/>
    public virtual Task<bool> EjectAsync(string rootPath, CancellationToken cancellationToken = default)
    {
        Ejected.Add(rootPath);
        OnEject?.Invoke(rootPath);
        return EjectGate is { } gate ? gate.Task : Task.FromResult(EjectResult);
    }

    /// <summary>
    /// Raises <see cref="Changed"/> on the calling thread, as the real watcher does after a card comes or goes.
    /// </summary>
    public virtual void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc/>
    public virtual void Dispose()
    {
    }
}
