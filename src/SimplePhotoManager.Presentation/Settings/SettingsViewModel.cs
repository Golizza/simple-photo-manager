using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the settings screen: default target folder, folder templates, camera names, export choices, default app,
/// opening the import screen when a card is inserted, the appearance and the language.
/// </summary>
/// <remarks>
/// There is no "Lưu" button: every change is saved at once through <see cref="ISettingsStore"/>, and the other screens
/// follow <see cref="ISettingsStore.Changed"/>.
/// </remarks>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private const int _MinQuality = 60;
    private const int _MaxQuality = 100;

    /// <summary>
    /// The languages that can be chosen, in the order of the list on the screen; <c>"auto"</c> follows Windows.
    /// </summary>
    private static readonly string[] _languages = ["auto", "vi", "en"];

    /// <summary>
    /// The appearances that can be chosen, in the order of the list on the screen.
    /// </summary>
    private static readonly string[] _themes = ["default-light", "default-dark", "windows11-light", "windows11-dark"];

    private readonly ISettingsStore _settings;
    private readonly IDialogs _dialogs;
    private readonly IDefaultAppSettings _defaultApps;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly TimeProvider _timeProvider;
    private bool _applying;

    /// <summary>
    /// Creates the view model with the saved settings and starts following changes made elsewhere.
    /// </summary>
    /// <param name="settings">Keeps the settings and saves every change.</param>
    /// <param name="dialogs">Lets the user choose the target folder.</param>
    /// <param name="defaultApps">Opens the default apps page of the system.</param>
    /// <param name="uiDispatcher">Moves change notices coming from other threads to the user interface thread.</param>
    /// <param name="timeProvider">Gives the local date used in the example path of the template editor.</param>
    public SettingsViewModel(
        ISettingsStore settings,
        IDialogs dialogs,
        IDefaultAppSettings defaultApps,
        IUiDispatcher uiDispatcher,
        TimeProvider timeProvider)
    {
        _settings = settings;
        _dialogs = dialogs;
        _defaultApps = defaultApps;
        _uiDispatcher = uiDispatcher;
        _timeProvider = timeProvider;
        _ApplySettings();
        _settings.Changed += _OnSettingsChanged;
    }

    /// <summary>
    /// Creates the view model like the five-parameter constructor and adds the hidden data block.
    /// </summary>
    /// <param name="settings">Keeps the settings and saves every change.</param>
    /// <param name="dialogs">Lets the user choose the target folder.</param>
    /// <param name="defaultApps">Opens the default apps page of the system.</param>
    /// <param name="uiDispatcher">Moves change notices coming from other threads to the user interface thread.</param>
    /// <param name="timeProvider">Gives the local date used in the example path of the template editor.</param>
    /// <param name="hiddenData">The block that counts and deletes the hidden data next to photos.</param>
    public SettingsViewModel(
        ISettingsStore settings,
        IDialogs dialogs,
        IDefaultAppSettings defaultApps,
        IUiDispatcher uiDispatcher,
        TimeProvider timeProvider,
        HiddenDataViewModel hiddenData)
        : this(settings, dialogs, defaultApps, uiDispatcher, timeProvider)
    {
        HiddenData = hiddenData;
    }

    /// <summary>
    /// Gets the hidden data block, or <see langword="null"/> when the view model was made without it.
    /// </summary>
    public HiddenDataViewModel? HiddenData { get; }

    /// <summary>
    /// Gets the default target folder, or a sentence saying none is chosen.
    /// </summary>
    [ObservableProperty]
    public partial string TargetText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the line under "Mẫu folder": how many templates are saved and which one is in use.
    /// </summary>
    [ObservableProperty]
    public partial string TemplateSummary { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the template editor shown over the screen, or <see langword="null"/> when it is closed.
    /// </summary>
    [ObservableProperty]
    public partial TemplateEditorViewModel? TemplateEditor { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the template editor is open.
    /// </summary>
    [ObservableProperty]
    public partial bool IsTemplateEditorOpen { get; private set; }

    /// <summary>
    /// Gets the names given to camera models, sorted by model.
    /// </summary>
    public ObservableCollection<SettingsCameraAlias> CameraAliases { get; } = [];

    /// <summary>
    /// Gets a value indicating whether no camera has a name yet.
    /// </summary>
    [ObservableProperty]
    public partial bool HasNoCameraAliases { get; private set; } = true;

    /// <summary>
    /// Gets or sets the camera model typed in the row that adds a name.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCameraCommand))]
    public partial string NewCameraModel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name typed in the row that adds a name.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCameraCommand))]
    public partial string NewCameraName { get; set; } = string.Empty;

    /// <summary>
    /// Gets the shared folders of a NAS added to the folder tree, as kept in <see cref="AppSettings.NetworkLocations"/>.
    /// </summary>
    public ObservableCollection<string> NetworkLocations { get; } = [];

    /// <summary>
    /// Gets a value indicating whether no network location is saved yet.
    /// </summary>
    [ObservableProperty]
    public partial bool HasNoNetworkLocations { get; private set; } = true;

    /// <summary>
    /// Gets or sets the JPEG quality of exports, from 60 to 100.
    /// </summary>
    [ObservableProperty]
    public partial decimal? ExportQuality { get; set; } = 90;

    /// <summary>
    /// Gets or sets the long edge of exports: 0 original, 1 for 4096 px, 2 for 2048 px, 3 for 1080 px.
    /// </summary>
    [ObservableProperty]
    public partial int ExportSizeIndex { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether exports keep the GPS position.
    /// </summary>
    [ObservableProperty]
    public partial bool ExportKeepGps { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the app moves to the import screen when a card is inserted while it is
    /// open; off by default.
    /// </summary>
    [ObservableProperty]
    public partial bool OpenOnCardInserted { get; set; }

    /// <summary>
    /// Gets or sets the chosen language: 0 follows Windows, 1 is Vietnamese.
    /// </summary>
    [ObservableProperty]
    public partial int LanguageIndex { get; set; }

    /// <summary>
    /// Gets or sets the chosen appearance: 0 default light, 1 default dark, 2 Windows 11 light, 3 Windows 11 dark;
    /// -1 while none was ever chosen.
    /// </summary>
    [ObservableProperty]
    public partial int ThemeIndex { get; set; } = -1;

    /// <summary>
    /// Gets the sentence shown when a change could not be saved; empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusMessage))]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="StatusMessage"/> is shown.
    /// </summary>
    public bool HasStatusMessage => StatusMessage.Length > 0;

    /// <summary>
    /// Gets the version of the running app as written by <c>bin/build.sh</c>, such as <c>1.0.0-dev.123+abc1234</c>,
    /// or <c>"?"</c> when the app carries none.
    /// </summary>
    public string AppVersion { get; } =
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "?";

    /// <summary>
    /// Gets the version line shown at the end of the screen.
    /// </summary>
    public string VersionText => string.Format(CultureInfo.CurrentCulture, Strings.Settings_Version, AppVersion);

    /// <summary>
    /// Stops following settings changes.
    /// </summary>
    public void Dispose() => _settings.Changed -= _OnSettingsChanged;

    /// <summary>
    /// Lets the user choose the default target folder and saves it at once.
    /// </summary>
    /// <returns>A task that completes when the folder is chosen and saved, or the user cancelled.</returns>
    [RelayCommand]
    private async Task PickTargetAsync()
    {
        var path = await _dialogs.PickFolderAsync(_settings.Current.TargetRoot);
        if (!string.IsNullOrEmpty(path))
        {
            _Save(_settings.Current with { TargetRoot = path });
        }
    }

    /// <summary>
    /// Opens the template editor over the screen with the template in use and one example photo.
    /// </summary>
    [RelayCommand]
    private void EditTemplate()
    {
        if (TemplateEditor is not null)
        {
            return;
        }

        var settings = _settings.Current;
        TemplateEditor = new TemplateEditorViewModel(
            _settings, _ExampleFiles(settings), settings.TargetRoot, string.Empty, _OnTemplateEditorClosed);
        IsTemplateEditorOpen = true;
    }

    /// <summary>
    /// Opens the default apps page of the system, where the user confirms this app.
    /// </summary>
    [RelayCommand]
    private void OpenDefaultApps() => _defaultApps.OpenSettingsPage();

    /// <summary>
    /// Gives a name to the typed camera model, or replaces the name it had.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanAddCamera))]
    private void AddCamera()
    {
        if (!_CanAddCamera())
        {
            return;
        }

        var aliases = new Dictionary<string, string>(_settings.Current.CameraAliases, StringComparer.Ordinal)
        {
            [NewCameraModel.Trim()] = NewCameraName.Trim(),
        };
        if (_Save(_settings.Current with { CameraAliases = aliases }))
        {
            NewCameraModel = string.Empty;
            NewCameraName = string.Empty;
        }
    }

    /// <summary>
    /// Asks for the path of a shared folder of a NAS and keeps it, so the folder tree shows it; a path that is not of
    /// the form <c>\\server\folder</c> is refused with a message. No password is asked or kept: Windows signs in.
    /// </summary>
    /// <returns>A task that completes when the location is saved, or the user cancelled, or the path was wrong.</returns>
    [RelayCommand]
    private async Task AddNetworkLocationAsync()
    {
        var text = await _dialogs.PromptAsync(
            Strings.Settings_NetworkTitle, Strings.Settings_NetworkNote, Strings.Settings_NetworkPrompt, Strings.Settings_NetworkAdd);
        if (text is null)
        {
            return;
        }

        if (!NetworkPath.TryNormalize(text, out var path))
        {
            StatusMessage = Strings.Settings_NetworkInvalid;
            return;
        }

        var current = _settings.Current;
        if (current.NetworkLocations.Any(saved => NetworkPath.Same(saved, path)))
        {
            StatusMessage = string.Empty;
            return;
        }

        _Save(current with { NetworkLocations = [.. current.NetworkLocations, path] });
    }

    /// <summary>
    /// Takes a network location out of the list; nothing is deleted on the NAS.
    /// </summary>
    /// <param name="path">The network path to take out.</param>
    [RelayCommand]
    private void RemoveNetworkLocation(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var current = _settings.Current;
        var kept = current.NetworkLocations.Where(saved => !NetworkPath.Same(saved, path)).ToList();
        if (kept.Count != current.NetworkLocations.Count)
        {
            _Save(current with { NetworkLocations = kept });
        }
    }

    /// <summary>
    /// Tells whether the typed model and name can be added.
    /// </summary>
    /// <returns><see langword="true"/> when both the model and the name are typed.</returns>
    private bool _CanAddCamera() =>
        !string.IsNullOrWhiteSpace(NewCameraModel) && !string.IsNullOrWhiteSpace(NewCameraName);

    /// <summary>
    /// Saves the new quality of exports.
    /// </summary>
    /// <param name="value">The new quality; <see langword="null"/> while the box is empty.</param>
    partial void OnExportQualityChanged(decimal? value)
    {
        if (_applying || value is not { } quality)
        {
            return;
        }

        var clamped = (int)Math.Clamp(Math.Round(quality, MidpointRounding.AwayFromZero), _MinQuality, _MaxQuality);
        _SaveExport(_settings.Current.Export with { Quality = clamped });
    }

    /// <summary>
    /// Saves the new long edge of exports.
    /// </summary>
    /// <param name="value">The new position in the list of sizes.</param>
    partial void OnExportSizeIndexChanged(int value)
    {
        // The list box reports -1 while its items are being replaced; that is not a choice of the user.
        if (_applying || value < 0)
        {
            return;
        }

        var size = value switch
        {
            1 => ExportSize.Edge4096,
            2 => ExportSize.Edge2048,
            3 => ExportSize.Edge1080,
            _ => ExportSize.Original,
        };
        _SaveExport(_settings.Current.Export with { Size = size });
    }

    /// <summary>
    /// Saves whether exports keep the GPS position.
    /// </summary>
    /// <param name="value">The new choice.</param>
    partial void OnExportKeepGpsChanged(bool value)
    {
        if (!_applying)
        {
            _SaveExport(_settings.Current.Export with { KeepGps = value });
        }
    }

    /// <summary>
    /// Saves whether the import screen opens by itself when a card is inserted.
    /// </summary>
    /// <param name="value">The new choice.</param>
    partial void OnOpenOnCardInsertedChanged(bool value)
    {
        if (!_applying && value != _settings.Current.OpenOnCardInserted)
        {
            _Save(_settings.Current with { OpenOnCardInserted = value });
        }
    }

    /// <summary>
    /// Saves the chosen language; it applies the next time the app opens.
    /// </summary>
    /// <param name="value">The new position in the list of languages.</param>
    partial void OnLanguageIndexChanged(int value)
    {
        if (_applying || value < 0 || value >= _languages.Length)
        {
            return;
        }

        var language = _languages[value];
        if (!string.Equals(language, _settings.Current.Language, StringComparison.OrdinalIgnoreCase))
        {
            _Save(_settings.Current with { Language = language });
        }
    }

    /// <summary>
    /// Saves the chosen appearance; the app applies it at once.
    /// </summary>
    /// <param name="value">The new position in the list of appearances.</param>
    partial void OnThemeIndexChanged(int value)
    {
        // The list box reports -1 while nothing is chosen; that never clears a saved choice.
        if (_applying || value < 0 || value >= _themes.Length)
        {
            return;
        }

        var theme = _themes[value];
        if (!string.Equals(theme, _settings.Current.Theme, StringComparison.Ordinal))
        {
            _Save(_settings.Current with { Theme = theme });
        }
    }

    /// <summary>
    /// Saves new export choices unless they did not change.
    /// </summary>
    /// <param name="export">The new export choices.</param>
    private void _SaveExport(ExportOptions export)
    {
        if (export != _settings.Current.Export)
        {
            _Save(_settings.Current with { Export = export });
        }
    }

    /// <summary>
    /// Saves the name of a camera after the user changed it; an empty name removes it.
    /// </summary>
    /// <param name="row">The row that changed.</param>
    private void _OnCameraRenamed(SettingsCameraAlias row)
    {
        if (_applying)
        {
            return;
        }

        var name = row.Name.Trim();
        var aliases = new Dictionary<string, string>(_settings.Current.CameraAliases, StringComparer.Ordinal);
        if (name.Length == 0)
        {
            aliases.Remove(row.Model);
        }
        else if (aliases.TryGetValue(row.Model, out var old) && old == name)
        {
            return;
        }
        else
        {
            aliases[row.Model] = name;
        }

        _Save(_settings.Current with { CameraAliases = aliases });
    }

    /// <summary>
    /// Removes the name of a camera.
    /// </summary>
    /// <param name="row">The row to remove.</param>
    private void _OnCameraRemoved(SettingsCameraAlias row)
    {
        var aliases = new Dictionary<string, string>(_settings.Current.CameraAliases, StringComparer.Ordinal);
        if (aliases.Remove(row.Model))
        {
            _Save(_settings.Current with { CameraAliases = aliases });
        }
    }

    /// <summary>
    /// Hides the template editor and shows the template that is now in use.
    /// </summary>
    /// <param name="editor">The editor that closed.</param>
    private void _OnTemplateEditorClosed(TemplateEditorViewModel editor)
    {
        if (!ReferenceEquals(editor, TemplateEditor))
        {
            return;
        }

        TemplateEditor = null;
        IsTemplateEditorOpen = false;
        _ApplySettings();
    }

    /// <summary>
    /// Builds the example photo of the template editor, since the settings screen has no source to take files from.
    /// </summary>
    /// <param name="settings">The settings in use.</param>
    /// <returns>One photo taken now, by the first named camera or by the example camera of the requirement.</returns>
    private List<TemplatePreviewFile> _ExampleFiles(AppSettings settings)
    {
        var model = settings.CameraAliases.Keys.Order(StringComparer.Ordinal).FirstOrDefault() ?? "ILCE-7C";
        var now = _timeProvider.GetLocalNow().DateTime;
        var takenAt = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Unspecified);
        return [new TemplatePreviewFile("DSC01234.JPG", model, null, takenAt, FileKind.Jpeg)];
    }

    /// <summary>
    /// Saves new settings and reports a failure on the screen.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    /// <returns><see langword="true"/> when the settings were saved.</returns>
    private bool _Save(AppSettings settings)
    {
        try
        {
            _settings.Save(settings);
            StatusMessage = string.Empty;
            _ApplySettings();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusMessage = string.Format(CultureInfo.CurrentCulture, Strings.Settings_SaveFailed, ex.Message);
            // Show again what is really saved, so the screen never pretends a change was kept.
            _ApplySettings();
            return false;
        }
    }

    /// <summary>
    /// Copies the saved settings into the screen without saving them again.
    /// </summary>
    private void _ApplySettings()
    {
        var settings = _settings.Current;
        _applying = true;
        try
        {
            TargetText = string.IsNullOrEmpty(settings.TargetRoot) ? Strings.Settings_NoTarget : settings.TargetRoot;

            var templates = settings.Templates;
            var active = templates.Count == 0
                ? FolderTemplate.Default
                : templates[Math.Clamp(settings.ActiveTemplate, 0, templates.Count - 1)];
            TemplateSummary = string.Format(
                CultureInfo.CurrentCulture,
                Strings.Settings_TemplateSummary,
                templates.Count,
                FolderTemplate.MaxSaved,
                active.Format());

            _ApplyCameraAliases(settings.CameraAliases);
            _ApplyNetworkLocations(settings.NetworkLocations);

            var export = settings.Export;
            ExportQuality = Math.Clamp(export.Quality, _MinQuality, _MaxQuality);
            ExportSizeIndex = export.Size switch
            {
                ExportSize.Edge4096 => 1,
                ExportSize.Edge2048 => 2,
                ExportSize.Edge1080 => 3,
                _ => 0,
            };
            ExportKeepGps = export.KeepGps;
            OpenOnCardInserted = settings.OpenOnCardInserted;

            var language = Array.FindIndex(
                _languages, code => string.Equals(code, settings.Language, StringComparison.OrdinalIgnoreCase));
            LanguageIndex = language < 0 ? 0 : language;

            ThemeIndex = Array.FindIndex(_themes, code => string.Equals(code, settings.Theme, StringComparison.Ordinal));
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>
    /// Replaces the camera rows when the saved names differ from them, so a row being typed in is not rebuilt.
    /// </summary>
    /// <param name="aliases">The saved camera names.</param>
    private void _ApplyCameraAliases(IReadOnlyDictionary<string, string> aliases)
    {
        var sorted = aliases.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
        var same = sorted.Count == CameraAliases.Count
                   && sorted.Zip(CameraAliases).All(pair =>
                       pair.First.Key == pair.Second.Model && pair.First.Value == pair.Second.Name.Trim());
        if (!same)
        {
            CameraAliases.Clear();
            foreach (var (model, name) in sorted)
            {
                CameraAliases.Add(new SettingsCameraAlias(model, name, _OnCameraRenamed, _OnCameraRemoved));
            }
        }

        HasNoCameraAliases = CameraAliases.Count == 0;
    }

    /// <summary>
    /// Replaces the network location rows when the saved ones differ from them.
    /// </summary>
    /// <param name="locations">The saved network locations.</param>
    private void _ApplyNetworkLocations(IReadOnlyList<string> locations)
    {
        if (!locations.SequenceEqual(NetworkLocations, StringComparer.Ordinal))
        {
            NetworkLocations.Clear();
            foreach (var location in locations)
            {
                NetworkLocations.Add(location);
            }
        }

        HasNoNetworkLocations = NetworkLocations.Count == 0;
    }

    /// <summary>
    /// Follows settings changed elsewhere, such as the target folder chosen on the import screen.
    /// </summary>
    /// <param name="sender">The settings store.</param>
    /// <param name="e">Empty event data.</param>
    private void _OnSettingsChanged(object? sender, EventArgs e) => _uiDispatcher.Post(_ApplySettings);
}
