namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// The undo and redo history of the edits of one photo.
/// </summary>
public sealed class EditHistory
{
    /// <summary>
    /// The largest number of undo steps kept.
    /// </summary>
    public const int Capacity = 100;

    private readonly List<PhotoEdit> _states;
    private int _index;

    /// <summary>
    /// Creates a history that starts at an edit.
    /// </summary>
    /// <param name="initial">The edit the history starts with.</param>
    public EditHistory(PhotoEdit initial)
    {
        _states = [initial];
        _index = 0;
    }

    /// <summary>
    /// Gets the current edit.
    /// </summary>
    public PhotoEdit Current => _states[_index];

    /// <summary>
    /// Gets a value indicating whether there is a step to undo.
    /// </summary>
    public bool CanUndo => _index > 0;

    /// <summary>
    /// Gets a value indicating whether there is a step to redo.
    /// </summary>
    public bool CanRedo => _index < _states.Count - 1;

    /// <summary>
    /// Adds a new edit after the current one and drops the redo branch. An edit equal to <see cref="Current"/> is ignored.
    /// </summary>
    /// <param name="edit">The new edit.</param>
    public void Push(PhotoEdit edit)
    {
        if (edit == Current)
        {
            return;
        }

        _states.RemoveRange(_index + 1, _states.Count - _index - 1);
        _states.Add(edit);
        // One state more than the capacity is kept, because the oldest state is where the last undo lands.
        if (_states.Count > Capacity + 1)
        {
            _states.RemoveAt(0);
        }

        _index = _states.Count - 1;
    }

    /// <summary>
    /// Goes back one step.
    /// </summary>
    /// <returns>The edit after the step, or <see cref="Current"/> when there is nothing to undo.</returns>
    public PhotoEdit Undo()
    {
        if (CanUndo)
        {
            _index--;
        }

        return Current;
    }

    /// <summary>
    /// Goes forward one step.
    /// </summary>
    /// <returns>The edit after the step, or <see cref="Current"/> when there is nothing to redo.</returns>
    public PhotoEdit Redo()
    {
        if (CanRedo)
        {
            _index++;
        }

        return Current;
    }
}
