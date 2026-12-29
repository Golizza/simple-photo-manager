using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Import;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One field or piece of text inside a level of the template editor, with buttons to move or remove it.
/// </summary>
public sealed partial class TemplateChip : ObservableObject
{
    private readonly Action<TemplateChip, int> _move;
    private readonly Action<TemplateChip> _remove;

    /// <summary>
    /// Creates the chip of one field.
    /// </summary>
    /// <param name="token">The field or text of the template.</param>
    /// <param name="label">The text shown on the chip, for example <c>{năm}</c>.</param>
    /// <param name="move">Called with -1 to move the chip one place left, or +1 to move it one place right.</param>
    /// <param name="remove">Called to take the chip out of its level.</param>
    internal TemplateChip(TemplateToken token, string label, Action<TemplateChip, int> move, Action<TemplateChip> remove)
    {
        Token = token;
        Label = label;
        _move = move;
        _remove = remove;
    }

    /// <summary>
    /// Gets the text shown on the chip.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets a value indicating whether the chip is not the first of its level, so it can move left.
    /// </summary>
    [ObservableProperty]
    public partial bool CanMoveLeft { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the chip is not the last of its level, so it can move right.
    /// </summary>
    [ObservableProperty]
    public partial bool CanMoveRight { get; internal set; }

    /// <summary>
    /// Gets the field or text of the template.
    /// </summary>
    internal TemplateToken Token { get; }

    /// <summary>
    /// Moves the chip one place to the left within its level.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMoveLeft))]
    private void MoveLeft() => _move(this, -1);

    /// <summary>
    /// Moves the chip one place to the right within its level.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMoveRight))]
    private void MoveRight() => _move(this, 1);

    /// <summary>
    /// Takes the chip out of its level.
    /// </summary>
    [RelayCommand]
    private void Remove() => _remove(this);

    /// <summary>
    /// Enables or disables the left button.
    /// </summary>
    /// <param name="value">The new state.</param>
    partial void OnCanMoveLeftChanged(bool value) => MoveLeftCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// Enables or disables the right button.
    /// </summary>
    /// <param name="value">The new state.</param>
    partial void OnCanMoveRightChanged(bool value) => MoveRightCommand.NotifyCanExecuteChanged();
}
