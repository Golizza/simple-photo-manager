using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the main window: the screen that is open, the way back, and the one-line notice shown while a memory
/// card is inserted.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, INavigator, IDisposable
{
    private readonly IVolumeWatcher _volumeWatcher;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ISettingsStore _settings;
    private readonly Stack<Screen> _history = new();

    /// <summary>
    /// The roots of the cards inserted at the last change, used to tell a newly inserted card from one already there.
    /// </summary>
    private readonly HashSet<string> _knownCards = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets a value indicating whether the memory card notice is shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsCardNoticeVisible { get; private set; }

    /// <summary>
    /// Gets the text of the memory card notice, with the drive label; empty when no card is inserted.
    /// </summary>
    [ObservableProperty]
    public partial string CardNotice { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the root folder of the card the notice is about; <see langword="null"/> when no card is inserted.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCardCommand))]
    [NotifyCanExecuteChangedFor(nameof(EjectCardCommand))]
    public partial string? CardRoot { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Nhập" button of the notice, which also says why the button is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string ImportCardHint { get; private set; } = Strings.Shell_ImportCardHint;

    /// <summary>
    /// Gets a value indicating whether the card of the notice is being ejected.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EjectCardCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportCardCommand))]
    public partial bool IsEjecting { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Tháo thẻ" button of the notice, which also says why the button is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string EjectCardHint { get; private set; } = Strings.Shell_EjectCardHint;

    /// <inheritdoc/>
    [ObservableProperty]
    public partial Screen Current { get; private set; } = Screen.Import;

    /// <summary>
    /// Gets a value indicating whether the import screen is the one shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsImportScreen { get; private set; } = true;

    /// <summary>
    /// Gets a value indicating whether the viewing screen is the one shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsViewingScreen { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the editing screen is the one shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsEditingScreen { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Chỉnh" tab, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string EditingTabHint { get; private set; } = Strings.Shell_TabEditingNoPhoto;

    /// <summary>
    /// Gets a value indicating whether the settings screen is the one shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSettingsScreen { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window fills the screen and hides its tabs and notice, because a photo is
    /// shown in full screen.
    /// </summary>
    [ObservableProperty]
    public partial bool IsFullScreen { get; private set; }

    /// <summary>
    /// Gets the short version label of the top bar, such as <c>v1.0.0</c>, taken from the version of the app that
    /// was started; empty when that app carries no version.
    /// </summary>
    public string AppVersionShort { get; } = _ShortVersion(Assembly.GetEntryAssembly()?.GetName().Version);

    /// <summary>
    /// Gets the view model of the import screen.
    /// </summary>
    public ImportViewModel Import { get; }

    /// <summary>
    /// Gets the view model of the viewing screen.
    /// </summary>
    public ViewingViewModel Viewing { get; }

    /// <summary>
    /// Gets the view model of the editing screen.
    /// </summary>
    public EditingViewModel Editing { get; }

    /// <summary>
    /// Gets the view model of the settings screen.
    /// </summary>
    public SettingsViewModel Settings { get; }

    /// <summary>
    /// Creates the view model and starts following memory card changes. The watcher is started by the caller.
    /// </summary>
    /// <param name="volumeWatcher">The watcher that reports inserted memory cards.</param>
    /// <param name="uiDispatcher">The dispatcher used to change properties on the user interface thread.</param>
    /// <param name="import">The view model of the import screen.</param>
    /// <param name="viewing">The view model of the viewing screen.</param>
    /// <param name="editing">The view model of the editing screen.</param>
    /// <param name="settings">The view model of the settings screen.</param>
    /// <param name="settingsStore">Tells whether the import screen opens by itself when a card is inserted.</param>
    public ShellViewModel(
        IVolumeWatcher volumeWatcher,
        IUiDispatcher uiDispatcher,
        ImportViewModel import,
        ViewingViewModel viewing,
        EditingViewModel editing,
        SettingsViewModel settings,
        ISettingsStore settingsStore)
    {
        _volumeWatcher = volumeWatcher;
        _uiDispatcher = uiDispatcher;
        _settings = settingsStore;
        Import = import;
        Viewing = viewing;
        Editing = editing;
        Settings = settings;
        Import.PropertyChanged += _OnImportPropertyChanged;
        Viewing.PropertyChanged += _OnViewingPropertyChanged;
        Viewing.EditRequested += OpenEditing;
        Editing.PropertyChanged += _OnEditingPropertyChanged;
        _volumeWatcher.Changed += _OnVolumesChanged;
        _ShowCards(_volumeWatcher.Current);
        _RememberCards(_volumeWatcher.Current);
    }

    /// <summary>
    /// Stops following memory card changes, the import screen, the viewing screen and the editing screen.
    /// </summary>
    public void Dispose()
    {
        _volumeWatcher.Changed -= _OnVolumesChanged;
        Import.PropertyChanged -= _OnImportPropertyChanged;
        Viewing.PropertyChanged -= _OnViewingPropertyChanged;
        Viewing.EditRequested -= OpenEditing;
        Editing.PropertyChanged -= _OnEditingPropertyChanged;
    }

    /// <inheritdoc/>
    public void OpenImport(string? sourceRoot)
    {
        _Show(Screen.Import);
        Import.OpenSource(sourceRoot);
    }

    /// <inheritdoc/>
    /// <remarks>A path of a photo opens the folder that holds it and shows that photo alone.</remarks>
    public void OpenViewing(string path)
    {
        _Show(Screen.Viewing);
        Viewing.OpenFolder(path);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// When the photo is in the grid of the viewing screen, ← and → on the editing screen follow the order of that
    /// grid; otherwise the editing screen lists the folder itself.
    /// </remarks>
    public void OpenEditing(string photoPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(photoPath);
        Editing.Open(photoPath, _ViewingPhotos(photoPath));
        _Show(Screen.Editing);
    }

    /// <inheritdoc/>
    public void OpenSettings() => _Show(Screen.Settings);

    /// <summary>
    /// Asks whether the app may quit while edits are unsaved.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when no edit is waiting to be saved, or the user chose to quit anyway.
    /// </returns>
    public Task<bool> ConfirmExitAsync() => Editing.ConfirmExitAsync();

    /// <inheritdoc/>
    /// <remarks>
    /// Bound to the Esc key. On the viewing screen it first goes back one step inside the screen: full screen to one
    /// photo, one photo to the grid; only from the grid does it return to the screen before.
    /// </remarks>
    [RelayCommand]
    public void Back()
    {
        if (Current == Screen.Viewing && Viewing.StepBack())
        {
            return;
        }

        if (_history.TryPop(out var previous))
        {
            _SetCurrent(previous);
        }
    }

    /// <summary>
    /// Opens the import screen with the source it had, from the "Nhập" tab.
    /// </summary>
    [RelayCommand]
    private void ShowImport() => OpenImport(null);

    /// <summary>
    /// Opens the viewing screen with the folder it had, from the "Xem" tab.
    /// </summary>
    [RelayCommand]
    private void ShowViewing() => _Show(Screen.Viewing);

    /// <summary>
    /// Opens the editing screen from the "Chỉnh" tab, for the photo of the viewing screen or the photo edited last.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanShowEditing))]
    private void ShowEditing()
    {
        if (Current == Screen.Editing)
        {
            return;
        }

        if ((Viewing.CurrentCell?.Path ?? Editing.PhotoPath) is { } path)
        {
            OpenEditing(path);
        }
    }

    /// <summary>
    /// Opens the settings screen from its button next to the tabs.
    /// </summary>
    [RelayCommand]
    private void ShowSettings() => OpenSettings();

    /// <summary>
    /// Tells whether the "Chỉnh" tab can be used.
    /// </summary>
    /// <returns><see langword="true"/> when a photo was opened on the viewing or the editing screen.</returns>
    private bool _CanShowEditing() => Viewing.CurrentCell is not null || Editing.PhotoPath is not null;

    /// <summary>
    /// Recomputes the state and tooltip of the "Chỉnh" tab.
    /// </summary>
    private void _UpdateEditingTab()
    {
        EditingTabHint = _CanShowEditing() ? Strings.Shell_TabEditingTip : Strings.Shell_TabEditingNoPhoto;
        ShowEditingCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Gets the photos of the viewing grid, in its order, when they hold a photo.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <returns>The photos of the grid, or <see langword="null"/> when the photo is not among them.</returns>
    private List<PhotoItem>? _ViewingPhotos(string photoPath)
    {
        var items = Viewing.Rows.SelectMany(row => row.Cells).Select(cell => cell.Item).ToList();
        return items.Any(item => item.AllPaths.Any(path => _SamePath(path, photoPath))) ? items : null;
    }

    /// <summary>
    /// Shows alone, on the viewing screen, the photo that was being edited, as the editing screen is left for it.
    /// </summary>
    private void _ShowEditedPhoto()
    {
        if (Editing.PhotoPath is not { } path)
        {
            return;
        }

        var cell = Viewing.Rows.SelectMany(row => row.Cells)
            .FirstOrDefault(other => other.Item.AllPaths.Any(item => _SamePath(item, path)));
        if (cell is not null && !(Viewing.IsSingle && ReferenceEquals(Viewing.CurrentCell, cell)))
        {
            Viewing.OpenPhoto(cell);
        }
    }

    /// <summary>
    /// Compares two file paths, ignoring case and the kind of separator.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path.</param>
    /// <returns><see langword="true"/> when both name the same file.</returns>
    private static bool _SamePath(string first, string second) =>
        string.Equals(first.Replace('\\', '/'), second.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Opens the import screen with the card of the notice as the source.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanImportCard))]
    private void ImportCard() => OpenImport(CardRoot);

    /// <summary>
    /// Tells whether the "Nhập" button of the notice can be used.
    /// </summary>
    /// <returns><see langword="true"/> when a card is inserted, no import is running and the card is not being ejected.</returns>
    private bool _CanImportCard() => CardRoot is not null && !Import.IsImporting && !IsEjecting;

    /// <summary>
    /// Ejects the card of the notice: the import screen lets go of its photos first, then the system is asked to
    /// eject it. When the system refuses, the notice says so and the card stays usable.
    /// </summary>
    /// <returns>A task that completes when the system has answered.</returns>
    [RelayCommand(CanExecute = nameof(_CanEjectCard))]
    private async Task EjectCardAsync()
    {
        if (CardRoot is not { } root)
        {
            return;
        }

        var card = _volumeWatcher.Current.FirstOrDefault(
            other => string.Equals(other.RootPath, root, StringComparison.OrdinalIgnoreCase));
        bool ok;
        IsEjecting = true;
        try
        {
            // The import screen may hold the card as its source; let go of it so nothing on the card stays in use.
            Import.ReleaseCard(root);
            ok = await _volumeWatcher.EjectAsync(root);
        }
        finally
        {
            IsEjecting = false;
        }

        // On success the watcher soon reports the card gone, which hides the notice through _ShowCards.
        if (!ok)
        {
            var name = card is not null ? _DisplayName(card) : $"({root.TrimEnd('\\', '/')})";
            CardNotice = string.Format(CultureInfo.CurrentCulture, Strings.Shell_EjectFailed, name);
        }
    }

    /// <summary>
    /// Tells whether the "Tháo thẻ" button of the notice can be used.
    /// </summary>
    /// <returns><see langword="true"/> when a card is inserted, no import runs and no eject is under way.</returns>
    private bool _CanEjectCard() => CardRoot is not null && !Import.IsImporting && !IsEjecting;

    /// <summary>
    /// Opens a screen and remembers the one before it, so <see cref="Back"/> can return to it.
    /// </summary>
    /// <param name="screen">The screen to open.</param>
    private void _Show(Screen screen)
    {
        if (screen == Current)
        {
            return;
        }

        _history.Push(Current);
        _SetCurrent(screen);
    }

    /// <summary>
    /// Changes the open screen and the properties that depend on it.
    /// </summary>
    /// <param name="screen">The screen to show.</param>
    private void _SetCurrent(Screen screen)
    {
        var leftEditing = Current == Screen.Editing && screen != Screen.Editing;
        if (leftEditing)
        {
            // Leaving the photo saves its edit at once.
            Editing.Leave();
        }

        Current = screen;
        IsImportScreen = screen == Screen.Import;
        IsViewingScreen = screen == Screen.Viewing;
        IsEditingScreen = screen == Screen.Editing;
        IsSettingsScreen = screen == Screen.Settings;
        if (IsViewingScreen)
        {
            Viewing.EnsureRootsLoaded();
            if (leftEditing)
            {
                _ShowEditedPhoto();
            }

            // The photos edited meanwhile are drawn again with their new edit once it is written.
            _ = Viewing.RefreshEditedAsync(Editing.TakeChangedPhotos());
        }
        else
        {
            // Full screen belongs to the photo shown alone; another screen is never shown in full screen.
            Viewing.ExitFullScreen();
        }

        IsFullScreen = IsViewingScreen && Viewing.IsFullScreen;
    }

    /// <summary>
    /// Updates the "Nhập" button of the notice when an import starts or ends.
    /// </summary>
    /// <param name="sender">The import view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnImportPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportViewModel.IsImporting))
        {
            ImportCardHint = Import.IsImporting ? Strings.Shell_ImportCardBusy : Strings.Shell_ImportCardHint;
            EjectCardHint = Import.IsImporting ? Strings.Shell_ImportCardBusy : Strings.Shell_EjectCardHint;
            ImportCardCommand.NotifyCanExecuteChanged();
            EjectCardCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>
    /// Follows the full screen state of the viewing screen.
    /// </summary>
    /// <param name="sender">The viewing view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnViewingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewingViewModel.IsFullScreen))
        {
            IsFullScreen = IsViewingScreen && Viewing.IsFullScreen;
        }
        else if (e.PropertyName == nameof(ViewingViewModel.CurrentCell))
        {
            _UpdateEditingTab();
        }
    }

    /// <summary>
    /// Follows the photo of the editing screen, which keeps the "Chỉnh" tab usable.
    /// </summary>
    /// <param name="sender">The editing view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnEditingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditingViewModel.PhotoPath))
        {
            _UpdateEditingTab();
        }
    }

    /// <summary>
    /// Moves to the user interface thread, then shows the cards that are inserted at that moment. When "Tự mở khi cắm
    /// thẻ" is on, a newly inserted card also opens the import screen with that card.
    /// </summary>
    /// <param name="sender">The watcher that raised the event.</param>
    /// <param name="e">Empty event data.</param>
    private void _OnVolumesChanged(object? sender, EventArgs e) =>
        // Read Current inside the posted action so that the latest list wins when changes come quickly.
        _uiDispatcher.Post(() =>
        {
            var cards = _volumeWatcher.Current;
            var inserted = cards.FirstOrDefault(card => !_knownCards.Contains(card.RootPath));
            _RememberCards(cards);
            _ShowCards(cards);
            if (inserted is not null && _settings.Current.OpenOnCardInserted && !Import.IsImporting)
            {
                OpenImport(inserted.RootPath);
            }
        });

    /// <summary>
    /// Remembers which cards are inserted, so the next change can tell which card is new.
    /// </summary>
    /// <param name="cards">The inserted cards.</param>
    private void _RememberCards(IReadOnlyList<RemovableVolume> cards)
    {
        _knownCards.Clear();
        foreach (var card in cards)
        {
            _knownCards.Add(card.RootPath);
        }
    }

    /// <summary>
    /// Updates the notice to match a list of inserted cards.
    /// </summary>
    /// <param name="cards">The inserted cards.</param>
    private void _ShowCards(IReadOnlyList<RemovableVolume> cards)
    {
        if (cards.Count == 0)
        {
            IsCardNoticeVisible = false;
            CardNotice = string.Empty;
            CardRoot = null;
            return;
        }

        var names = string.Join(", ", cards.Select(_DisplayName));
        CardNotice = cards.Count == 1
            ? string.Format(CultureInfo.CurrentCulture, Strings.Shell_CardNoticeOne, names)
            : string.Format(CultureInfo.CurrentCulture, Strings.Shell_CardNoticeMany, cards.Count, names);
        CardRoot = cards[0].RootPath;
        IsCardNoticeVisible = true;
    }

    /// <summary>
    /// Builds the short version label from the first three numbers of a version.
    /// </summary>
    /// <param name="version">The version of the app; <see langword="null"/> when it has none.</param>
    /// <returns>For example <c>"v1.0.0"</c>, or an empty string when <paramref name="version"/> is missing.</returns>
    private static string _ShortVersion(Version? version)
    {
        if (version is null)
        {
            return string.Empty;
        }

        // A version written with two numbers has no build number (-1); show it as 0.
        var number = string.Create(
            CultureInfo.InvariantCulture,
            $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}");
        return string.Format(CultureInfo.CurrentCulture, Strings.Shell_VersionBadge, number);
    }

    /// <summary>
    /// Builds the name shown for a card: its label and drive, or only the drive when it has no label.
    /// </summary>
    /// <param name="card">The card to name.</param>
    /// <returns>For example <c>"NIKON (E:)"</c> or <c>"(E:)"</c>.</returns>
    private static string _DisplayName(RemovableVolume card)
    {
        var drive = card.RootPath.TrimEnd('\\', '/');
        return string.IsNullOrWhiteSpace(card.Label) ? $"({drive})" : $"{card.Label} ({drive})";
    }
}
