using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Import;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One folder level of the template editor: its fields, the panel that adds fields and the button that removes it.
/// </summary>
public sealed partial class TemplateLevelItem : ObservableObject
{
    private const int _MaxTextLength = 30;
    private const string _ForbiddenTextCharacters = "\\/:*?\"<>|{}";

    private readonly Action<TemplateLevelItem, TemplateToken> _addToken;
    private readonly Action<TemplateLevelItem> _remove;

    /// <summary>
    /// Creates an empty level.
    /// </summary>
    /// <param name="choices">The fields and texts the "Thêm ô" panel offers, with their labels.</param>
    /// <param name="addToken">Called to add a field or text at the end of the level.</param>
    /// <param name="remove">Called to take the level out of the template.</param>
    internal TemplateLevelItem(
        IReadOnlyList<(string Label, TemplateToken Token)> choices,
        Action<TemplateLevelItem, TemplateToken> addToken,
        Action<TemplateLevelItem> remove)
    {
        _addToken = addToken;
        _remove = remove;
        Choices = choices
            .Select(choice => new TemplateTokenChoice(choice.Label, new RelayCommand(() => _Add(choice.Token))))
            .ToList();
    }

    /// <summary>
    /// Gets the fields and texts of the level, in order.
    /// </summary>
    public ObservableCollection<TemplateChip> Tokens { get; } = [];

    /// <summary>
    /// Gets the buttons of the "Thêm ô" panel.
    /// </summary>
    public IReadOnlyList<TemplateTokenChoice> Choices { get; }

    /// <summary>
    /// Gets the heading of the level, for example "Cấp 2".
    /// </summary>
    [ObservableProperty]
    public partial string Title { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the "Thêm ô" panel is open.
    /// </summary>
    [ObservableProperty]
    public partial bool IsAdding { get; set; }

    /// <summary>
    /// Gets or sets the text the user types to add as a piece of text.
    /// </summary>
    [ObservableProperty]
    public partial string FreeText { get; set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Thêm chữ" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string AddTextHint { get; private set; } = Strings.Template_TypeTextFirst;

    /// <summary>
    /// Gets a value indicating whether the level can be removed, that is, it is not the only level.
    /// </summary>
    [ObservableProperty]
    public partial bool CanRemove { get; internal set; }

    /// <summary>
    /// Gets the tooltip of the button that removes the level, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string RemoveHint { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the maximum number of characters of a piece of text.
    /// </summary>
    public int MaxTextLength => _MaxTextLength;

    /// <summary>
    /// Adds the typed text at the end of the level.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanAddText))]
    private void AddText()
    {
        if (!_CanAddText())
        {
            return;
        }

        var text = FreeText;
        FreeText = string.Empty;
        _Add(new TemplateToken(TemplateTokenKind.Text, text));
    }

    /// <summary>
    /// Takes the level out of the template.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove() => _remove(this);

    /// <summary>
    /// Tells whether the typed text can be added.
    /// </summary>
    /// <returns><see langword="true"/> when the text is not empty and has no forbidden character.</returns>
    private bool _CanAddText() => _TextProblem(FreeText) is null;

    /// <summary>
    /// Adds a field or text and closes the "Thêm ô" panel.
    /// </summary>
    /// <param name="token">The field or text to add.</param>
    private void _Add(TemplateToken token)
    {
        IsAdding = false;
        _addToken(this, token);
    }

    /// <summary>
    /// Updates the hint and the state of the "Thêm chữ" button.
    /// </summary>
    /// <param name="value">The new text.</param>
    partial void OnFreeTextChanged(string value)
    {
        AddTextHint = _TextProblem(value) ?? Strings.Template_AddTextHint;
        AddTextCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Enables or disables the button that removes the level.
    /// </summary>
    /// <param name="value">The new state.</param>
    partial void OnCanRemoveChanged(bool value) => RemoveCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// Finds why a typed text cannot be added.
    /// </summary>
    /// <param name="text">The typed text.</param>
    /// <returns>The reason for the user, or <see langword="null"/> when the text can be added.</returns>
    /// <remarks>
    /// A slash would split the level and braces would be read back as a field, so the saved template would change;
    /// the other characters are not allowed in Windows folder names.
    /// </remarks>
    private static string? _TextProblem(string text)
    {
        if (text.Length == 0)
        {
            return Strings.Template_TypeTextFirst;
        }

        if (text.Length > _MaxTextLength)
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.Template_TextTooLong, _MaxTextLength);
        }

        return text.IndexOfAny(_ForbiddenTextCharacters.ToCharArray()) >= 0
            ? Strings.Template_TextForbidden
            : null;
    }
}
