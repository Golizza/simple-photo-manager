using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// Applies presets to batches of photos through the edit store.
/// </summary>
/// <remarks>
/// Only the colour adjustments are replaced; the geometry of each photo is kept. The edits that the last batch
/// replaced are kept in memory so the whole batch can be undone once.
/// </remarks>
internal sealed class PresetBatch : IPresetBatch
{
    private readonly IEditStore _store;
    private readonly Lock _gate = new();
    private IReadOnlyList<KeyValuePair<string, PhotoEdit>> _lastBatch = [];
    private bool _canUndo;

    /// <summary>
    /// Creates the batch service.
    /// </summary>
    /// <param name="store">The store that loads and saves the edits of the photos.</param>
    public PresetBatch(IEditStore store)
    {
        _store = store;
    }

    /// <inheritdoc/>
    public bool CanUndo
    {
        get
        {
            lock (_gate)
            {
                return _canUndo;
            }
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="photoPaths"/> or <paramref name="preset"/> is <see langword="null"/>.</exception>
    public BatchResult Apply(IReadOnlyList<string> photoPaths, Preset preset, int percent)
    {
        ArgumentNullException.ThrowIfNull(photoPaths);
        ArgumentNullException.ThrowIfNull(preset);

        var adjustments = PresetScaling.Scale(preset.Settings, percent);
        var previous = new List<KeyValuePair<string, PhotoEdit>>();
        var skipped = 0;
        var failed = 0;

        lock (_gate)
        {
            foreach (var path in photoPaths)
            {
                if (!EditRules.CanEdit(FileKinds.FromPath(path)))
                {
                    skipped++;
                    continue;
                }

                var edit = _store.Load(path);
                if (_TrySave(path, edit with { Adjustments = adjustments }))
                {
                    previous.Add(new(path, edit));
                }
                else
                {
                    failed++;
                }
            }

            _lastBatch = previous;
            _canUndo = previous.Count > 0;
        }

        return new BatchResult(previous.Count, skipped, failed);
    }

    /// <inheritdoc/>
    public void UndoLast()
    {
        lock (_gate)
        {
            if (!_canUndo)
            {
                return;
            }

            foreach (var (path, edit) in _lastBatch)
            {
                // A photo that cannot be restored must not stop the others from being restored.
                _TrySave(path, edit);
            }

            _lastBatch = [];
            _canUndo = false;
        }
    }

    /// <summary>
    /// Saves the edit of a photo, turning a write failure into a result instead of an exception.
    /// </summary>
    /// <param name="path">The path of the photo file.</param>
    /// <param name="edit">The edit to save.</param>
    /// <returns><see langword="true"/> when the edit was saved; <see langword="false"/> when the write failed.</returns>
    private bool _TrySave(string path, PhotoEdit edit)
    {
        try
        {
            _store.Save(path, edit);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
