using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Import;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the box that edits a folder template inside the import screen: the levels and their fields, and the real
/// paths of the first files of the source under the edited template.
/// </summary>
/// <remarks>
/// Paths come from <see cref="FolderPathBuilder"/> and <see cref="CameraNames"/>, the same as the import planner.
/// Templates are saved through <see cref="ISettingsStore"/>.
/// </remarks>
public sealed partial class TemplateEditorViewModel : ObservableObject
{
    private const string _Space = " ";

    private static readonly TemplateToken[] _choices =
    [
        new TemplateToken(TemplateTokenKind.Camera),
        new TemplateToken(TemplateTokenKind.Make),
        new TemplateToken(TemplateTokenKind.Year),
        new TemplateToken(TemplateTokenKind.Month),
        new TemplateToken(TemplateTokenKind.Day),
        new TemplateToken(TemplateTokenKind.Kind),
        new TemplateToken(TemplateTokenKind.Event),
        new TemplateToken(TemplateTokenKind.Text, "-"),
        new TemplateToken(TemplateTokenKind.Text, "_"),
        new TemplateToken(TemplateTokenKind.Text, _Space),
    ];

    private readonly ISettingsStore _settings;
    private readonly IReadOnlyList<TemplatePreviewFile> _files;
    private readonly string? _targetRoot;
    private readonly Action<TemplateEditorViewModel> _closed;

    /// <summary>
    /// Creates the editor with the levels of the template in use.
    /// </summary>
    /// <param name="settings">Gives the saved templates and the camera names, and saves the edited template.</param>
    /// <param name="files">The first files that will be imported from the source, at most three, in grid order.</param>
    /// <param name="targetRoot">The target folder, or <see langword="null"/> when none is chosen yet.</param>
    /// <param name="eventName">The event name typed on the import screen.</param>
    /// <param name="closed">Called once when the editor closes, whether the template was saved or not.</param>
    internal TemplateEditorViewModel(
        ISettingsStore settings,
        IReadOnlyList<TemplatePreviewFile> files,
        string? targetRoot,
        string eventName,
        Action<TemplateEditorViewModel> closed)
    {
        _settings = settings;
        _files = files;
        _targetRoot = targetRoot;
        _closed = closed;
        EventName = eventName;

        foreach (var level in _ActiveTemplate(settings.Current).Levels)
        {
            var item = _NewLevel();
            foreach (var token in level)
            {
                item.Tokens.Add(_NewChip(token));
            }

            Levels.Add(item);
        }

        if (Levels.Count == 0)
        {
            Levels.Add(_NewLevel());
        }

        _Update();
    }

    /// <summary>
    /// Gets the folder levels of the edited template, top level first.
    /// </summary>
    public ObservableCollection<TemplateLevelItem> Levels { get; } = [];

    /// <summary>
    /// Gets the real paths of the first files of the source under the edited template, one per item.
    /// </summary>
    public ObservableCollection<string> ExamplePaths { get; } = [];

    /// <summary>
    /// Gets or sets the event name that fills the <c>{sự kiện}</c> field in the example paths.
    /// </summary>
    [ObservableProperty]
    public partial string EventName { get; set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the edited template has a <c>{sự kiện}</c> field, so the event box is shown.
    /// </summary>
    [ObservableProperty]
    public partial bool HasEvent { get; private set; }

    /// <summary>
    /// Gets the edited template written as text, for example <c>{camera}/{year}/{year}-{month}-{day}</c>.
    /// </summary>
    [ObservableProperty]
    public partial string TemplateText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the heading above the example paths, which also says how many files there are.
    /// </summary>
    [ObservableProperty]
    public partial string ExamplesTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether there is at least one example path.
    /// </summary>
    [ObservableProperty]
    public partial bool HasExamples { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Thêm cấp" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string AddLevelHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Lưu" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SaveHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Lưu thành mẫu mới" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SaveAsNewHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the last message for the user, such as a failure to save. Empty when there is none.
    /// </summary>
    [ObservableProperty]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Adds an empty level at the bottom of the template.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanAddLevel))]
    private void AddLevel()
    {
        if (!_CanAddLevel())
        {
            return;
        }

        var level = _NewLevel();
        level.IsAdding = true;
        Levels.Add(level);
        _Update();
    }

    /// <summary>
    /// Replaces the template in use with the edited template, saves the settings and closes the editor.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanSave))]
    private void Save()
    {
        if (!_CanSave())
        {
            return;
        }

        var current = _settings.Current;
        var templates = current.Templates.ToList();
        var template = _BuildTemplate();
        int active;
        if (templates.Count == 0)
        {
            templates.Add(template);
            active = 0;
        }
        else
        {
            active = _ActiveIndex(current);
            templates[active] = template;
        }

        if (_TrySave(current with { Templates = templates, ActiveTemplate = active }))
        {
            _closed(this);
        }
    }

    /// <summary>
    /// Adds the edited template as a new saved template, makes it the one in use and closes the editor.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanSaveAsNew))]
    private void SaveAsNew()
    {
        if (!_CanSaveAsNew())
        {
            return;
        }

        var current = _settings.Current;
        var templates = current.Templates.ToList();
        templates.Add(_BuildTemplate());
        if (_TrySave(current with { Templates = templates, ActiveTemplate = templates.Count - 1 }))
        {
            _closed(this);
        }
    }

    /// <summary>
    /// Closes the editor without saving.
    /// </summary>
    [RelayCommand]
    private void Cancel() => _closed(this);

    /// <summary>
    /// Tells whether another level can be added.
    /// </summary>
    /// <returns><see langword="true"/> while the template has fewer than <see cref="FolderTemplate.MaxLevels"/> levels.</returns>
    private bool _CanAddLevel() => Levels.Count < FolderTemplate.MaxLevels;

    /// <summary>
    /// Tells whether the edited template can replace the template in use.
    /// </summary>
    /// <returns><see langword="true"/> when the template has at least one field.</returns>
    private bool _CanSave() => _HasTokens();

    /// <summary>
    /// Tells whether the edited template can be saved as a new template.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the template has at least one field and fewer than
    /// <see cref="FolderTemplate.MaxSaved"/> templates are saved.
    /// </returns>
    private bool _CanSaveAsNew() => _HasTokens() && _settings.Current.Templates.Count < FolderTemplate.MaxSaved;

    /// <summary>
    /// Tells whether any level has a field or text.
    /// </summary>
    /// <returns><see langword="true"/> when the edited template is not empty.</returns>
    private bool _HasTokens() => Levels.Any(level => level.Tokens.Count > 0);

    /// <summary>
    /// Recomputes the example paths when the event name changes.
    /// </summary>
    /// <param name="value">The new event name.</param>
    partial void OnEventNameChanged(string value) => _UpdateExamples();

    /// <summary>
    /// Creates an empty level wired to this editor.
    /// </summary>
    /// <returns>The new level.</returns>
    private TemplateLevelItem _NewLevel() =>
        new(_choices.Select(token => (_ChoiceLabel(token), token)).ToList(), _OnAddToken, _OnRemoveLevel);

    /// <summary>
    /// Creates the chip of a field wired to this editor.
    /// </summary>
    /// <param name="token">The field or text.</param>
    /// <returns>The new chip.</returns>
    private TemplateChip _NewChip(TemplateToken token) => new(token, _Label(token), _OnMoveToken, _OnRemoveToken);

    /// <summary>
    /// Adds a field or text at the end of a level.
    /// </summary>
    /// <param name="level">The level that receives the field.</param>
    /// <param name="token">The field or text.</param>
    private void _OnAddToken(TemplateLevelItem level, TemplateToken token)
    {
        level.Tokens.Add(_NewChip(token));
        _Update();
    }

    /// <summary>
    /// Takes a level out of the template, keeping at least one level.
    /// </summary>
    /// <param name="level">The level to remove.</param>
    private void _OnRemoveLevel(TemplateLevelItem level)
    {
        if (Levels.Count > 1 && Levels.Remove(level))
        {
            _Update();
        }
    }

    /// <summary>
    /// Moves a chip one place left or right within its level.
    /// </summary>
    /// <param name="chip">The chip to move.</param>
    /// <param name="offset">-1 for left, +1 for right.</param>
    private void _OnMoveToken(TemplateChip chip, int offset)
    {
        if (_LevelOf(chip) is not { } level)
        {
            return;
        }

        var index = level.Tokens.IndexOf(chip);
        var target = index + offset;
        if (target < 0 || target >= level.Tokens.Count)
        {
            return;
        }

        level.Tokens.Move(index, target);
        _Update();
    }

    /// <summary>
    /// Takes a chip out of its level.
    /// </summary>
    /// <param name="chip">The chip to remove.</param>
    private void _OnRemoveToken(TemplateChip chip)
    {
        if (_LevelOf(chip) is { } level)
        {
            level.Tokens.Remove(chip);
            _Update();
        }
    }

    /// <summary>
    /// Finds the level that holds a chip.
    /// </summary>
    /// <param name="chip">The chip to look for.</param>
    /// <returns>The level, or <see langword="null"/> when the chip was already removed.</returns>
    private TemplateLevelItem? _LevelOf(TemplateChip chip) => Levels.FirstOrDefault(level => level.Tokens.Contains(chip));

    /// <summary>
    /// Recomputes every heading, button state, hint and example path after the template changed.
    /// </summary>
    private void _Update()
    {
        var canRemove = Levels.Count > 1;
        for (var i = 0; i < Levels.Count; i++)
        {
            var level = Levels[i];
            level.Title = string.Format(CultureInfo.CurrentCulture, Strings.Template_LevelTitle, i + 1);
            level.CanRemove = canRemove;
            level.RemoveHint = canRemove ? Strings.Template_RemoveLevelHint : Strings.Template_LastLevelReason;
            for (var j = 0; j < level.Tokens.Count; j++)
            {
                level.Tokens[j].CanMoveLeft = j > 0;
                level.Tokens[j].CanMoveRight = j < level.Tokens.Count - 1;
            }
        }

        var template = _BuildTemplate();
        TemplateText = template.Format();
        HasEvent = template.Levels.Any(level => level.Any(token => token.Kind == TemplateTokenKind.Event));

        var hasTokens = _HasTokens();
        AddLevelHint = _CanAddLevel()
            ? Strings.Template_AddLevelHint
            : string.Format(CultureInfo.CurrentCulture, Strings.Template_MaxLevelsReason, FolderTemplate.MaxLevels);
        SaveHint = hasTokens ? Strings.Template_SaveHint : Strings.Template_EmptyReason;
        SaveAsNewHint = !hasTokens ? Strings.Template_EmptyReason
            : _settings.Current.Templates.Count >= FolderTemplate.MaxSaved
                ? string.Format(CultureInfo.CurrentCulture, Strings.Template_MaxSavedReason, FolderTemplate.MaxSaved)
            : Strings.Template_SaveAsNewHint;

        AddLevelCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        SaveAsNewCommand.NotifyCanExecuteChanged();

        _UpdateExamples();
    }

    /// <summary>
    /// Recomputes the example paths and their heading from the edited template and the event name.
    /// </summary>
    private void _UpdateExamples()
    {
        var template = _BuildTemplate();
        var names = new CameraNames(_settings.Current.CameraAliases);
        ExamplePaths.Clear();
        foreach (var file in _files)
        {
            var values = new TemplateValues(names.Resolve(file.Model), file.Make ?? "", file.TakenAt, file.Kind, EventName);
            ExamplePaths.Add(_FullPath(FolderPathBuilder.Build(template, values), file.FileName));
        }

        HasExamples = ExamplePaths.Count > 0;
        var eventText = EventName.Length > 0 ? EventName : Strings.Template_EventEmpty;
        ExamplesTitle = (HasExamples, HasEvent) switch
        {
            (true, true) => string.Format(
                CultureInfo.CurrentCulture, Strings.Template_ExamplesTitleWithEvent, ExamplePaths.Count, eventText),
            (true, false) => string.Format(CultureInfo.CurrentCulture, Strings.Template_ExamplesTitle, ExamplePaths.Count),
            (false, true) => string.Format(CultureInfo.CurrentCulture, Strings.Template_NoExamplesWithEvent, eventText),
            (false, false) => Strings.Template_NoExamples,
        };
    }

    /// <summary>
    /// Joins the target folder, the folder built from the template and the file name, as the user sees paths.
    /// </summary>
    /// <param name="folder">The relative folder from <see cref="FolderPathBuilder.Build"/>, separated by <c>/</c>.</param>
    /// <param name="fileName">The file name.</param>
    /// <returns>The path with the separator of the computer.</returns>
    private string _FullPath(string folder, string fileName)
    {
        var parts = new List<string>(3);
        if (_targetRoot is { Length: > 0 } root)
        {
            parts.Add(root.TrimEnd('/', '\\'));
        }

        if (folder.Length > 0)
        {
            parts.Add(folder);
        }

        parts.Add(fileName);
        return string.Join("/", parts).Replace('/', Path.DirectorySeparatorChar);
    }

    /// <summary>
    /// Builds the template from the levels, leaving out levels that have no field.
    /// </summary>
    /// <returns>The edited template.</returns>
    private FolderTemplate _BuildTemplate() => new()
    {
        Levels = Levels
            .Where(level => level.Tokens.Count > 0)
            .Select(level => (IReadOnlyList<TemplateToken>)level.Tokens.Select(chip => chip.Token).ToList())
            .ToList(),
    };

    /// <summary>
    /// Saves new settings and reports a failure to the user.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    /// <returns><see langword="true"/> when the settings were saved.</returns>
    private bool _TrySave(AppSettings settings)
    {
        try
        {
            _settings.Save(settings);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusMessage = string.Format(CultureInfo.CurrentCulture, Strings.Template_SaveFailed, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// Gets the template in use, or the default template when none is saved.
    /// </summary>
    /// <param name="settings">The settings to read.</param>
    /// <returns>The template in use.</returns>
    private static FolderTemplate _ActiveTemplate(AppSettings settings) =>
        settings.Templates.Count == 0 ? FolderTemplate.Default : settings.Templates[_ActiveIndex(settings)];

    /// <summary>
    /// Gets the position of the template in use, falling back to the first one when the saved position is out of range.
    /// </summary>
    /// <param name="settings">The settings to read.</param>
    /// <returns>A valid position in <see cref="AppSettings.Templates"/>; 0 when the list is empty.</returns>
    private static int _ActiveIndex(AppSettings settings) =>
        settings.ActiveTemplate >= 0 && settings.ActiveTemplate < settings.Templates.Count ? settings.ActiveTemplate : 0;

    /// <summary>
    /// Gets the text shown on the chip of a field.
    /// </summary>
    /// <param name="token">The field or text.</param>
    /// <returns>The field code in braces, the words for a space, or the text in quotes.</returns>
    private static string _Label(TemplateToken token)
    {
        if (token.Kind != TemplateTokenKind.Text)
        {
            return _Code(token);
        }

        return token.Text == _Space ? Strings.Template_Space : $"\"{token.Text}\"";
    }

    /// <summary>
    /// Gets the text of the button that adds a field or text in the "add field" panel.
    /// </summary>
    /// <param name="token">The field or text offered.</param>
    /// <returns>The field code in braces, the words for a space, or the text with the word for text.</returns>
    private static string _ChoiceLabel(TemplateToken token)
    {
        if (token.Kind != TemplateTokenKind.Text)
        {
            return _Code(token);
        }

        return token.Text == _Space
            ? Strings.Template_Space
            : string.Format(CultureInfo.CurrentCulture, Strings.Template_TextChoice, token.Text);
    }

    /// <summary>
    /// Gets the code of a field as the template writes it, such as <c>{year}</c>.
    /// </summary>
    /// <param name="token">A field that is not text.</param>
    /// <returns>The code written by <see cref="FolderTemplate.Format"/>, which never follows the language.</returns>
    private static string _Code(TemplateToken token) => new FolderTemplate { Levels = [[token]] }.Format();
}
