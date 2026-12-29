using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the import screen: source, target folder, folder template, event name, the grid of files grouped by
/// shooting day and the main "Nhập N ảnh" button.
/// </summary>
/// <remarks>
/// Business rules stay in the import module: <see cref="ISourceScanner"/> lists the files,
/// <see cref="IImportPlanner"/> decides what is new and where it goes, <see cref="IImportRunner"/> copies.
/// </remarks>
public sealed partial class ImportViewModel : ObservableObject, IDisposable
{
    private const int _MaxPreviewFolders = 3;
    private const int _MaxListedNames = 6;
    private const double _BytesPerGigabyte = 1024d * 1024 * 1024;

    /// <summary>
    /// The code of the event field as templates write it; taken from the module so it never follows the language.
    /// </summary>
    private static readonly string _EventCode =
        new FolderTemplate { Levels = [[new TemplateToken(TemplateTokenKind.Event)]] }.Format();

    /// <summary>
    /// The long edge of the thumbnails in the grid, equal to the width of a cell.
    /// </summary>
    public const int ThumbnailSize = 150;

    private readonly ISourceScanner _scanner;
    private readonly IImportPlanner _planner;
    private readonly IImportRunner _runner;
    private readonly ISettingsStore _settings;
    private readonly IDialogs _dialogs;
    private readonly IVolumeWatcher _volumeWatcher;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly Lazy<INavigator> _navigator;
    private readonly ThumbnailLoader _thumbnails;
    private readonly List<ImportPhotoCell> _cells = [];
    private readonly Dictionary<string, ImportPhotoCell> _cellsByPath = new(StringComparer.Ordinal);
    private readonly Dictionary<ImportPhotoCell, ImportDayGroup> _dayOfCell = [];

    private IReadOnlyList<SourceFile> _files = [];
    private ImportPlan? _plan;
    private string? _sourceRoot;
    private string? _cardRoot;
    private string? _targetRoot;
    private CancellationTokenSource? _scanCancellation;
    private CancellationTokenSource? _importCancellation;
    private string? _importedFolder;
    private int _scanVersion;
    private int _importVersion;
    private bool _applyingSettings;
    private bool _bulkSelecting;
    private bool _cardGone;

    /// <summary>
    /// Creates the view model, loads the saved target folder and template, and starts following memory cards.
    /// </summary>
    /// <param name="scanner">Lists the files of a source.</param>
    /// <param name="planner">Decides the status and target path of every file.</param>
    /// <param name="runner">Copies the selected files.</param>
    /// <param name="settings">Keeps the target folder and the templates between runs.</param>
    /// <param name="dialogs">Lets the user choose folders.</param>
    /// <param name="volumeWatcher">Reports inserted memory cards.</param>
    /// <param name="uiDispatcher">Moves work coming from other threads to the user interface thread.</param>
    /// <param name="timeProvider">Gives the local time zone used to group files by day.</param>
    /// <param name="navigator">
    /// Opens the viewing screen with the folder just imported; lazy because the shell that implements it owns this
    /// view model.
    /// </param>
    /// <param name="decoder">Decodes the thumbnails of the grid.</param>
    public ImportViewModel(
        ISourceScanner scanner,
        IImportPlanner planner,
        IImportRunner runner,
        ISettingsStore settings,
        IDialogs dialogs,
        IVolumeWatcher volumeWatcher,
        IUiDispatcher uiDispatcher,
        TimeProvider timeProvider,
        Lazy<INavigator> navigator,
        IImageDecoder decoder)
    {
        _thumbnails = new ThumbnailLoader(decoder, uiDispatcher);
        _scanner = scanner;
        _planner = planner;
        _runner = runner;
        _settings = settings;
        _dialogs = dialogs;
        _volumeWatcher = volumeWatcher;
        _uiDispatcher = uiDispatcher;
        _timeProvider = timeProvider;
        _navigator = navigator;

        _ApplySettings();
        _ShowCards(_volumeWatcher.Current);
        _settings.Changed += _OnSettingsChanged;
        _volumeWatcher.Changed += _OnVolumesChanged;
        _Refresh();
    }

    /// <summary>
    /// Gets the inserted memory cards that can be chosen as the source.
    /// </summary>
    public ObservableCollection<ImportCardOption> Cards { get; } = [];

    /// <summary>
    /// Gets the files of the source grouped by shooting day, oldest day first. Unsupported files are not in it.
    /// </summary>
    public ObservableCollection<ImportDayGroup> Days { get; } = [];

    /// <summary>
    /// Gets the saved folder templates as text, in the order of the settings.
    /// </summary>
    public ObservableCollection<string> Templates { get; } = [];

    /// <summary>
    /// Gets or sets the position of the template in use within <see cref="Templates"/>.
    /// </summary>
    [ObservableProperty]
    public partial int SelectedTemplateIndex { get; set; }

    /// <summary>
    /// Gets or sets the event name that fills the <c>{sự kiện}</c> field of the template.
    /// </summary>
    [ObservableProperty]
    public partial string EventName { get; set; } = string.Empty;

    /// <summary>
    /// Gets the name of the source: a memory card, a folder, or a sentence saying there is none yet.
    /// </summary>
    [ObservableProperty]
    public partial string SourceLabel { get; private set; } = Strings.Import_NoSourceLabel;

    /// <summary>
    /// Gets the target folder, or a sentence saying none is chosen yet.
    /// </summary>
    [ObservableProperty]
    public partial string TargetLabel { get; private set; } = Strings.Import_NoTargetReason;

    /// <summary>
    /// Gets a value indicating whether the template in use has a <c>{sự kiện}</c> field, so the event box can be used.
    /// </summary>
    [ObservableProperty]
    public partial bool IsEventEnabled { get; private set; }

    /// <summary>
    /// Gets the placeholder and tooltip of the event box, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string EventHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the line about unsupported files: how many and their names. Empty when there are none.
    /// </summary>
    [ObservableProperty]
    public partial string UnsupportedSummary { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the source has unsupported files.
    /// </summary>
    [ObservableProperty]
    public partial bool HasUnsupported { get; private set; }

    /// <summary>
    /// Gets the line above the grid with the number of files and how many are ticked.
    /// </summary>
    [ObservableProperty]
    public partial string SelectionSummary { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the text of the main button, for example "Nhập 12 ảnh".
    /// </summary>
    [ObservableProperty]
    public partial string ImportButtonText { get; private set; } =
        string.Format(CultureInfo.CurrentCulture, Strings.Import_ButtonText, 0);

    /// <summary>
    /// Gets the tooltip of the main button; when the button is disabled it says why (UX-6).
    /// </summary>
    [ObservableProperty]
    public partial string ImportHint { get; private set; } = Strings.Import_NoSourceReason;

    /// <summary>
    /// Gets a few target folders the ticked files will go to, one per line. Empty when no target is chosen.
    /// </summary>
    [ObservableProperty]
    public partial string PathPreview { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the files of the source are being listed.
    /// </summary>
    [ObservableProperty]
    public partial bool IsScanning { get; private set; }

    /// <summary>
    /// Gets a value indicating whether files are being copied.
    /// </summary>
    [ObservableProperty]
    public partial bool IsImporting { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the source, target, template and event can be changed now.
    /// </summary>
    [ObservableProperty]
    public partial bool CanChangeChoices { get; private set; } = true;

    /// <summary>
    /// Gets the last message for the user, such as the result of an import or an error. Empty when there is none.
    /// </summary>
    [ObservableProperty]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the message shown instead of the grid when there is nothing to show. Empty when the grid is shown.
    /// </summary>
    [ObservableProperty]
    public partial string EmptyMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="EmptyMessage"/> is shown instead of the grid.
    /// </summary>
    [ObservableProperty]
    public partial bool IsEmptyMessageVisible { get; private set; }

    /// <summary>
    /// Gets the tooltip of the button that chooses a folder as the source, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string PickSourceHint { get; private set; } = Strings.Import_PickSourceHint;

    /// <summary>
    /// Gets the tooltip of the button that changes the target folder, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string PickTargetHint { get; private set; } = Strings.Import_PickTargetHint;

    /// <summary>
    /// Gets the tooltip of the template list, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string TemplateHint { get; private set; } = Strings.Import_TemplateHint;

    /// <summary>
    /// Gets the tooltip of the "Chọn hết ảnh mới" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SelectAllNewHint { get; private set; } = Strings.Import_NoFilesReason;

    /// <summary>
    /// Gets the tooltip of the "Bỏ chọn hết" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SelectNoneHint { get; private set; } = Strings.Import_NoFilesReason;

    /// <summary>
    /// Gets the title of the progress panel, for example "Đang nhập 12 file".
    /// </summary>
    [ObservableProperty]
    public partial string ProgressTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the line under the progress bar with the number of finished files, for example "3 / 12 file".
    /// </summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets how far the copy is, from 0 to 100, counted by bytes.
    /// </summary>
    [ObservableProperty]
    public partial double ProgressPercent { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the user asked to stop the running import.
    /// </summary>
    [ObservableProperty]
    public partial bool IsCancelling { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Huỷ" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string CancelHint { get; private set; } = Strings.Import_CancelHint;

    /// <summary>
    /// Gets a value indicating whether the result of the last import is shown in place of the grid.
    /// </summary>
    [ObservableProperty]
    public partial bool IsResultVisible { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the grid of files (or the empty message) is shown, that is when neither the
    /// progress nor the result is.
    /// </summary>
    [ObservableProperty]
    public partial bool IsFilesAreaVisible { get; private set; } = true;

    /// <summary>
    /// Gets a value indicating whether the grid of files is shown: no progress, no result and no empty message.
    /// </summary>
    [ObservableProperty]
    public partial bool IsGridVisible { get; private set; }

    /// <summary>
    /// Gets the title of the result, such as "Đã nhập xong" or the sentence about missing space.
    /// </summary>
    [ObservableProperty]
    public partial string ResultTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the counts, the check line and the open button are shown. They are hidden
    /// when the target had too little space, because nothing was copied then.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSummaryVisible { get; private set; }

    /// <summary>
    /// Gets the line under the title when the target had too little space. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    public partial string ResultNote { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the number of files copied and checked by the last import.
    /// </summary>
    [ObservableProperty]
    public partial int ImportedCount { get; private set; }

    /// <summary>
    /// Gets the number of files of the last import that were already at the target with the same content.
    /// </summary>
    [ObservableProperty]
    public partial int AlreadyThereCount { get; private set; }

    /// <summary>
    /// Gets the number of files the last import could not copy.
    /// </summary>
    [ObservableProperty]
    public partial int FailedCount { get; private set; }

    /// <summary>
    /// Gets the number of unsupported files in the source of the last import.
    /// </summary>
    [ObservableProperty]
    public partial int UnsupportedCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the "Mọi ảnh trên thẻ đã được sao chép và kiểm tra" line is shown; it follows
    /// <see cref="ImportResult.EverythingVerified"/> exactly.
    /// </summary>
    [ObservableProperty]
    public partial bool IsEverythingVerified { get; private set; }

    /// <summary>
    /// Gets the line shown when every photo is safely at the target.
    /// </summary>
    public string VerifiedText => Strings.Import_Verified;

    /// <summary>
    /// Gets a value indicating whether the warning with the list of files that are not safely at the target is shown.
    /// </summary>
    [ObservableProperty]
    public partial bool HasResultIssues { get; private set; }

    /// <summary>
    /// Gets the warning above the list of files that are not safely at the target.
    /// </summary>
    public string IssuesTitle => Strings.Import_IssuesTitle;

    /// <summary>
    /// Gets the files that are not safely at the target, one line each: failed, unsupported, not selected, cancelled.
    /// </summary>
    public ObservableCollection<string> ResultIssues { get; } = [];

    /// <summary>
    /// Gets a value indicating whether the last import copied at least one file, so its folder can be opened.
    /// </summary>
    [ObservableProperty]
    public partial bool HasImportedFolder { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Sửa" button next to the template list, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string EditTemplateHint { get; private set; } = Strings.Import_EditTemplateHint;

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
    /// Makes a memory card or folder the source and lists its files. Does nothing while files are being copied.
    /// </summary>
    /// <param name="sourceRoot">
    /// The root of an inserted card or any folder; <see langword="null"/> keeps the current source.
    /// </param>
    public void OpenSource(string? sourceRoot)
    {
        if (sourceRoot is null || IsImporting)
        {
            return;
        }

        var card = _volumeWatcher.Current.FirstOrDefault(volume => _SamePath(volume.RootPath, sourceRoot));
        if (card is not null)
        {
            _ = _OpenSourceAsync(card.RootPath, card.RootPath, _CardLabel(card));
        }
        else
        {
            _ = _OpenSourceAsync(sourceRoot, null, sourceRoot);
        }
    }

    /// <summary>
    /// Tells that a memory card is gone, so the screen forgets it when it is the source.
    /// </summary>
    /// <param name="cardRoot">The root of the card that was taken out.</param>
    public void ReleaseCard(string cardRoot)
    {
        if (_cardRoot is not null && cardRoot is not null && _SamePath(_cardRoot, cardRoot))
        {
            _ClearCardSource();
        }
    }

    /// <summary>
    /// Tells that a cell of the grid came on screen, so its thumbnail is decoded.
    /// </summary>
    /// <param name="cell">The cell that is now visible.</param>
    public void ShowCell(ImportPhotoCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.ThumbnailDone || !_cellsByPath.TryGetValue(cell.Path, out var current) || current != cell)
        {
            return;
        }

        _thumbnails.Request(cell, cell.Path, ThumbnailSize, result =>
        {
            cell.ThumbnailDone = true;
            cell.Thumbnail = result.Image;
            cell.ThumbnailMessage = result.Image is not null ? string.Empty
                : result.Error == DecodeError.Corrupt ? Strings.Import_ThumbnailCorrupt
                : cell.Kind == FileKind.Video ? Strings.Import_KindVideo
                : string.Format(CultureInfo.CurrentCulture, Strings.Import_ThumbnailNotViewable, cell.KindText);
        });
    }

    /// <summary>
    /// Tells that a cell of the grid left the screen, so the decoding of its thumbnail is dropped.
    /// </summary>
    /// <param name="cell">The cell that is no longer visible.</param>
    public void HideCell(ImportPhotoCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        _thumbnails.Cancel(cell);
    }

    /// <summary>
    /// Stops following settings and memory cards, stops listing files and decoding thumbnails, and stops a running
    /// import.
    /// </summary>
    public void Dispose()
    {
        _thumbnails.CancelAll();
        _settings.Changed -= _OnSettingsChanged;
        _volumeWatcher.Changed -= _OnVolumesChanged;
        _scanCancellation?.Cancel();
        _scanCancellation?.Dispose();
        _scanCancellation = null;
        // The running import still owns its token source and disposes it when the runner returns.
        _importCancellation?.Cancel();
    }

    /// <summary>
    /// Lets the user choose a folder as the source.
    /// </summary>
    /// <returns>A task that completes when the folder is chosen and its files are being listed.</returns>
    [RelayCommand(CanExecute = nameof(CanChangeChoices))]
    private async Task PickSourceFolderAsync()
    {
        var path = await _dialogs.PickFolderAsync(_cardRoot is null ? _sourceRoot : null);
        if (path is not null)
        {
            OpenSource(path);
        }
    }

    /// <summary>
    /// Lets the user choose the target folder and saves it at once, so it is used again next time.
    /// </summary>
    /// <returns>A task that completes when the folder is chosen and saved.</returns>
    [RelayCommand(CanExecute = nameof(CanChangeChoices))]
    private async Task PickTargetAsync()
    {
        var path = await _dialogs.PickFolderAsync(_targetRoot);
        if (path is null || !CanChangeChoices)
        {
            return;
        }

        if (_TrySaveSettings(_settings.Current with { TargetRoot = path }))
        {
            _ApplySettings();
            _Replan(resetSelection: false);
        }
    }

    /// <summary>
    /// Ticks every file that was not imported before.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanSelect))]
    private void SelectAllNew() => _SetSelection(_cells, cell => !cell.IsAlreadyImported);

    /// <summary>
    /// Unticks every file.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanSelect))]
    private void SelectNone() => _SetSelection(_cells, _ => false);

    /// <summary>
    /// Copies the ticked files with the import runner while showing the progress, then shows the result.
    /// The button stays disabled until the copy ends.
    /// </summary>
    /// <returns>A task that completes when the copy has ended and the plan has been made again.</returns>
    [RelayCommand(CanExecute = nameof(_CanImport))]
    private async Task ImportAsync()
    {
        if (_plan is not { } plan || _DisabledReason() is not null)
        {
            return;
        }

        var selected = _cells.Where(cell => cell.IsSelected).Select(cell => cell.Path).ToHashSet(StringComparer.Ordinal);
        using var cancellation = new CancellationTokenSource();
        _importCancellation = cancellation;
        var version = ++_importVersion;

        IsImporting = true;
        IsCancelling = false;
        IsResultVisible = false;
        StatusMessage = string.Empty;
        ProgressTitle = string.Format(CultureInfo.CurrentCulture, Strings.Import_ProgressTitle, selected.Count);
        _ShowProgress(new ImportProgress(0, selected.Count, 0, 0));
        _Refresh();

        // Reports come from the runner's thread; only the newest run may change the panel.
        var progress = new _UiProgress(_uiDispatcher, report =>
        {
            if (version == _importVersion && IsImporting)
            {
                _ShowProgress(report);
            }
        });

        try
        {
            // The runner hashes every file; keep that work away from the user interface thread.
            var result = await Task.Run(() => _runner.RunAsync(plan, selected, progress, cancellation.Token));
            _ShowResult(result, cancellation.IsCancellationRequested);
        }
        catch (OperationCanceledException)
        {
            // The runner reports cancelling through its result; this only guards against a runner that throws.
            StatusMessage = Strings.Import_Cancelled;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusMessage = string.Format(CultureInfo.CurrentCulture, Strings.Import_Failed, ex.Message);
        }
        finally
        {
            _importCancellation = null;
            IsImporting = false;
            IsCancelling = false;
            if (_cardGone)
            {
                // The source card was taken out during the copy; forget it now but leave the result on screen.
                _ForgetSource();
            }

            // Imported files are now in the history, so planning again marks them "Đã nhập" and unticks them.
            _Replan(resetSelection: true);
        }
    }

    /// <summary>
    /// Asks the running import to stop. Finished files are kept, the unfinished one is removed by the runner, and the
    /// result is still shown.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanCancelImport))]
    private void CancelImport()
    {
        if (_importCancellation is not { } cancellation || IsCancelling)
        {
            return;
        }

        IsCancelling = true;
        ProgressTitle = Strings.Import_ProgressCancelling;
        cancellation.Cancel();
        _Refresh();
    }

    /// <summary>
    /// Opens the viewing screen with the folder of the first file copied by the last import.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasImportedFolder))]
    private void OpenImportedFolder()
    {
        if (_importedFolder is { } folder)
        {
            _navigator.Value.OpenViewing(folder);
        }
    }

    /// <summary>
    /// Hides the result of the last import and shows the grid of files again.
    /// </summary>
    [RelayCommand]
    private void CloseResult()
    {
        IsResultVisible = false;
        _Refresh();
    }

    /// <summary>
    /// Tells whether the "Huỷ" button can be used.
    /// </summary>
    /// <returns><see langword="true"/> while files are being copied and stopping was not asked yet.</returns>
    private bool _CanCancelImport() => IsImporting && !IsCancelling;

    /// <summary>
    /// Shows a progress report: the count of finished files and the bar by bytes.
    /// </summary>
    /// <param name="report">The report of the runner.</param>
    private void _ShowProgress(ImportProgress report)
    {
        ProgressText = string.Format(
            CultureInfo.CurrentCulture, Strings.Import_ProgressText, report.DoneFiles, report.TotalFiles);
        ProgressPercent = report.TotalBytes > 0 ? 100d * report.DoneBytes / report.TotalBytes
            : report.TotalFiles > 0 ? 100d * report.DoneFiles / report.TotalFiles
            : 0;
    }

    /// <summary>
    /// Turns the result of the runner into the result panel: title, counts, the check line or the list of files that
    /// are not safely at the target, and the folder to open.
    /// </summary>
    /// <param name="result">The result of the runner.</param>
    /// <param name="cancelled"><see langword="true"/> when the user asked to stop.</param>
    private void _ShowResult(ImportResult result, bool cancelled)
    {
        ResultIssues.Clear();
        IsResultVisible = true;

        if (result.NotEnoughSpace)
        {
            ResultTitle = string.Format(
                CultureInfo.CurrentCulture, Strings.Import_NotEnoughSpace, _Gigabytes(result.MissingBytes));
            ResultNote = Strings.Import_NotEnoughSpaceNote;
            IsSummaryVisible = false;
            IsEverythingVerified = false;
            HasResultIssues = false;
            _SetImportedFolder(null);
            return;
        }

        var items = result.Items;
        ImportedCount = items.Count(item => item.Outcome == ImportOutcome.Imported);
        AlreadyThereCount = items.Count(item => item.Outcome == ImportOutcome.AlreadyThere);
        FailedCount = items.Count(item => item.Outcome == ImportOutcome.Failed);
        UnsupportedCount = items.Count(item => item.Outcome == ImportOutcome.Unsupported);
        ResultTitle = cancelled ? Strings.Import_ResultStopped
            : FailedCount > 0 ? Strings.Import_ResultWithErrors
            : Strings.Import_ResultDone;
        ResultNote = string.Empty;
        IsSummaryVisible = true;

        // The rule for the check line belongs to the import module; never work it out again here.
        IsEverythingVerified = result.EverythingVerified;
        if (!IsEverythingVerified)
        {
            foreach (var line in _IssueLines(items))
            {
                ResultIssues.Add(line);
            }
        }

        HasResultIssues = !IsEverythingVerified;

        var firstImported = items.FirstOrDefault(item => item.Outcome == ImportOutcome.Imported && item.TargetPath is not null);
        _SetImportedFolder(firstImported is null
            ? null
            : _Folder(firstImported.TargetPath!).Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// Remembers the folder the "Mở folder vừa nhập" button opens and updates the button.
    /// </summary>
    /// <param name="folder">The folder, or <see langword="null"/> when nothing was copied.</param>
    private void _SetImportedFolder(string? folder)
    {
        _importedFolder = folder;
        HasImportedFolder = folder is not null;
        OpenImportedFolderCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Lists the files that are not safely at the target: each failed and unsupported file on its own line, and the
    /// not selected and cancelled files as one line each with a few names.
    /// </summary>
    /// <param name="items">The results of every planned item.</param>
    /// <returns>The lines in the order failed, unsupported, not selected, cancelled.</returns>
    private static List<string> _IssueLines(IReadOnlyList<ImportItemResult> items)
    {
        var lines = new List<string>();
        foreach (var item in items.Where(item => item.Outcome == ImportOutcome.Failed))
        {
            var reason = string.IsNullOrWhiteSpace(item.Error) ? string.Empty : $" ({item.Error})";
            lines.Add(string.Format(CultureInfo.CurrentCulture, Strings.Import_IssueFailed, _ItemName(item), reason));
        }

        foreach (var item in items.Where(item => item.Outcome == ImportOutcome.Unsupported))
        {
            lines.Add(string.Format(CultureInfo.CurrentCulture, Strings.Import_IssueUnsupported, _ItemName(item)));
        }

        _AddGroupLine(lines, items, ImportOutcome.NotSelected, Strings.Import_IssueNotSelected);
        _AddGroupLine(lines, items, ImportOutcome.Cancelled, Strings.Import_IssueCancelled);
        return lines;
    }

    /// <summary>
    /// Adds one line with the number and the first few names of the files that have the given outcome.
    /// </summary>
    /// <param name="lines">The lines to add to.</param>
    /// <param name="items">The results of every planned item.</param>
    /// <param name="outcome">The outcome to look for.</param>
    /// <param name="format">The sentence from <see cref="Strings"/>; <c>{0}</c> is the count, <c>{1}</c> the names.</param>
    private static void _AddGroupLine(
        List<string> lines, IReadOnlyList<ImportItemResult> items, ImportOutcome outcome, string format)
    {
        var names = items.Where(item => item.Outcome == outcome).Select(_ItemName).ToList();
        if (names.Count == 0)
        {
            return;
        }

        var shown = string.Join(", ", names.Take(_MaxListedNames));
        var more = names.Count > _MaxListedNames ? "…" : string.Empty;
        lines.Add(string.Format(CultureInfo.CurrentCulture, format, names.Count, shown + more));
    }

    /// <summary>
    /// Gets the file name of the source of an item result.
    /// </summary>
    /// <param name="item">The item result.</param>
    /// <returns>The file name without its folder.</returns>
    private static string _ItemName(ImportItemResult item) => _FileName(item.Item.Source.Entry.Path);

    /// <summary>
    /// Turns a number of bytes into gigabytes rounded up to one decimal, written the Vietnamese way.
    /// </summary>
    /// <param name="bytes">The number of bytes.</param>
    /// <returns>For example <c>"2,4"</c>.</returns>
    private static string _Gigabytes(long bytes)
    {
        // Round up so the user never frees less space than really needed.
        var tenths = Math.Ceiling(bytes / _BytesPerGigabyte * 10) / 10;
        return tenths.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
    }

    /// <summary>
    /// Opens the template editor over the screen with the template in use and the first files that will be imported.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChangeChoices))]
    private void EditTemplate()
    {
        if (!CanChangeChoices || TemplateEditor is not null)
        {
            return;
        }

        TemplateEditor = new TemplateEditorViewModel(
            _settings, _PreviewFiles(), _targetRoot, EventName, _OnTemplateEditorClosed);
        IsTemplateEditorOpen = true;
    }

    /// <summary>
    /// Hides the template editor, keeps the event name typed there and plans again with the template in use.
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
        if (EventName != editor.EventName)
        {
            // Changing the event name plans again by itself.
            EventName = editor.EventName;
        }
        else
        {
            _Replan(resetSelection: false);
        }
    }

    /// <summary>
    /// Picks the first files that will be imported, in grid order, for the example paths of the template editor.
    /// </summary>
    /// <returns>
    /// Up to three new files; when every file was imported before, up to three files of the source; empty without files.
    /// </returns>
    private List<TemplatePreviewFile> _PreviewFiles()
    {
        var filesByPath = new Dictionary<string, SourceFile>(StringComparer.Ordinal);
        foreach (var file in _files)
        {
            filesByPath.TryAdd(file.Entry.Path, file);
        }

        // Cells are kept in grid order, by shooting time, so the first ones are the files imported first.
        IEnumerable<ImportPhotoCell> cells = _cells.Where(cell => !cell.IsAlreadyImported).ToList();
        if (!cells.Any())
        {
            cells = _cells;
        }

        return cells
            .Select(cell => filesByPath.GetValueOrDefault(cell.Path))
            .OfType<SourceFile>()
            .Take(_MaxPreviewFolders)
            .Select(file => new TemplatePreviewFile(
                _FileName(file.Entry.Path), file.Metadata.Model, file.Metadata.Make, _LocalTakenTime(file), file.Kind))
            .ToList();
    }

    /// <summary>
    /// Tells whether the selection buttons can be used.
    /// </summary>
    /// <returns><see langword="true"/> when there are files and no copy is running.</returns>
    private bool _CanSelect() => CanChangeChoices && _cells.Count > 0;

    /// <summary>
    /// Tells whether the main button can be used.
    /// </summary>
    /// <returns><see langword="true"/> when nothing prevents importing.</returns>
    private bool _CanImport() => _DisabledReason() is null;

    /// <summary>
    /// Saves the chosen template so it is used again next time, then plans again.
    /// </summary>
    /// <param name="value">The new position in <see cref="Templates"/>.</param>
    partial void OnSelectedTemplateIndexChanged(int value)
    {
        // The list box reports -1 while its items are being replaced; that is not a choice of the user.
        if (_applyingSettings || value < 0 || value >= _settings.Current.Templates.Count)
        {
            return;
        }

        if (value != _settings.Current.ActiveTemplate)
        {
            _TrySaveSettings(_settings.Current with { ActiveTemplate = value });
        }

        _UpdateEventState();
        _Replan(resetSelection: false);
    }

    /// <summary>
    /// Plans again so the target folders follow the new event name.
    /// </summary>
    /// <param name="value">The new event name.</param>
    partial void OnEventNameChanged(string value) => _Replan(resetSelection: false);

    /// <summary>
    /// Clears the old files, then lists the files of a new source and plans them.
    /// </summary>
    /// <param name="root">The folder to list.</param>
    /// <param name="cardRoot">The root of the card when the source is a memory card; otherwise <see langword="null"/>.</param>
    /// <param name="label">The name of the source shown to the user.</param>
    /// <returns>A task that completes when the files are shown or listing failed.</returns>
    private async Task _OpenSourceAsync(string root, string? cardRoot, string label)
    {
        _scanCancellation?.Cancel();
        _scanCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        var version = ++_scanVersion;

        _sourceRoot = root;
        _cardRoot = cardRoot;
        SourceLabel = label;
        StatusMessage = string.Empty;
        IsResultVisible = false;
        _files = [];
        _plan = null;
        _ClearCells();
        IsScanning = true;
        _Refresh();

        IReadOnlyList<SourceFile> files;
        try
        {
            // Reading metadata of many files takes a while; keep it away from the user interface thread.
            files = await Task.Run(() => _scanner.ScanAsync(root, cancellation.Token), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (version == _scanVersion)
            {
                IsScanning = false;
                StatusMessage = string.Format(CultureInfo.CurrentCulture, Strings.Import_ReadSourceFailed, ex.Message);
                _Refresh();
            }

            return;
        }

        // A newer source was chosen while this one was being listed.
        if (version != _scanVersion)
        {
            return;
        }

        IsScanning = false;
        _files = files;
        _Replan(resetSelection: true);
    }

    /// <summary>
    /// Asks the planner again with the current source, target, template and event name, and updates the grid.
    /// </summary>
    /// <param name="resetSelection">
    /// <see langword="true"/> to tick files as the planner suggests; <see langword="false"/> to keep what the user ticked.
    /// </param>
    private void _Replan(bool resetSelection)
    {
        if (_sourceRoot is null || IsScanning)
        {
            _Refresh();
            return;
        }

        var settings = _settings.Current;
        var request = new ImportRequest(
            _cardRoot,
            // Without a target the plan still tells which files were imported before; the button stays disabled.
            _targetRoot ?? string.Empty,
            _ActiveTemplate(settings),
            EventName,
            new CameraNames(settings.CameraAliases));
        _plan = _planner.Plan(_files, request);

        if (_cells.Count == 0 && Days.Count == 0)
        {
            _BuildCells(_plan);
        }
        else
        {
            _UpdateCells(_plan, resetSelection);
        }

        _Refresh();
    }

    /// <summary>
    /// Creates the cells and day groups for a new plan.
    /// </summary>
    /// <param name="plan">The plan of the new source.</param>
    private void _BuildCells(ImportPlan plan)
    {
        var supported = plan.Items
            .Where(item => item.Status != ImportItemStatus.Unsupported)
            .Select(item => (Item: item, Taken: _LocalTakenTime(item.Source)))
            .OrderBy(entry => entry.Taken)
            .ThenBy(entry => _FileName(entry.Item.Source.Entry.Path), StringComparer.OrdinalIgnoreCase);

        foreach (var day in supported.GroupBy(entry => entry.Taken.Date))
        {
            var cells = new List<ImportPhotoCell>();
            foreach (var (item, _) in day)
            {
                var path = item.Source.Entry.Path;
                var cell = new ImportPhotoCell(path, _FileName(path), item.Source.Kind, _OnCellSelectionChanged)
                {
                    IsAlreadyImported = item.Status == ImportItemStatus.AlreadyImported,
                    IsSelected = item.SelectedByDefault,
                };
                cells.Add(cell);
                _cells.Add(cell);
                _cellsByPath[path] = cell;
            }

            var group = new ImportDayGroup(
                day.Key.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), cells, _OnDaySetAll);
            foreach (var cell in cells)
            {
                _dayOfCell[cell] = group;
            }

            Days.Add(group);
        }
    }

    /// <summary>
    /// Updates the status of the existing cells after planning again.
    /// </summary>
    /// <param name="plan">The new plan.</param>
    /// <param name="resetSelection"><see langword="true"/> to tick files as the planner suggests.</param>
    private void _UpdateCells(ImportPlan plan, bool resetSelection)
    {
        _bulkSelecting = true;
        try
        {
            foreach (var item in plan.Items)
            {
                if (_cellsByPath.TryGetValue(item.Source.Entry.Path, out var cell))
                {
                    cell.IsAlreadyImported = item.Status == ImportItemStatus.AlreadyImported;
                    if (resetSelection)
                    {
                        cell.IsSelected = item.SelectedByDefault;
                    }
                }
            }
        }
        finally
        {
            _bulkSelecting = false;
        }

        foreach (var day in Days)
        {
            day.Refresh();
        }
    }

    /// <summary>
    /// Removes every cell and day group.
    /// </summary>
    private void _ClearCells()
    {
        _thumbnails.CancelAll();
        _cells.Clear();
        _cellsByPath.Clear();
        _dayOfCell.Clear();
        Days.Clear();
    }

    /// <summary>
    /// Ticks or unticks every cell of a day, after a click on the day check box.
    /// </summary>
    /// <param name="day">The day that was clicked.</param>
    /// <param name="selected"><see langword="true"/> to tick, <see langword="false"/> to untick.</param>
    private void _OnDaySetAll(ImportDayGroup day, bool selected)
    {
        if (!CanChangeChoices)
        {
            return;
        }

        _SetSelection(day.Items, _ => selected);
    }

    /// <summary>
    /// Sets the check box of many cells at once and updates the counts only once at the end.
    /// </summary>
    /// <param name="cells">The cells to change.</param>
    /// <param name="selected">Tells whether a cell should be ticked.</param>
    private void _SetSelection(IEnumerable<ImportPhotoCell> cells, Func<ImportPhotoCell, bool> selected)
    {
        _bulkSelecting = true;
        try
        {
            foreach (var cell in cells)
            {
                cell.IsSelected = selected(cell);
            }
        }
        finally
        {
            _bulkSelecting = false;
        }

        foreach (var day in Days)
        {
            day.Refresh();
        }

        _Refresh();
    }

    /// <summary>
    /// Updates the day check box and the counts after the user ticks or unticks one cell.
    /// </summary>
    /// <param name="cell">The cell that changed.</param>
    private void _OnCellSelectionChanged(ImportPhotoCell cell)
    {
        if (_bulkSelecting)
        {
            return;
        }

        if (_dayOfCell.TryGetValue(cell, out var day))
        {
            day.Refresh();
        }

        _Refresh();
    }

    /// <summary>
    /// Recomputes every text, hint and command state that depends on the source, target, plan and selection.
    /// </summary>
    private void _Refresh()
    {
        CanChangeChoices = !IsImporting;

        var selectedCount = _cells.Count(cell => cell.IsSelected);
        ImportButtonText = string.Format(CultureInfo.CurrentCulture, Strings.Import_ButtonText, selectedCount);
        ImportHint = _DisabledReason() ?? Strings.Import_ImportHint;
        SelectionSummary = _sourceRoot is null || IsScanning
            ? string.Empty
            : string.Format(CultureInfo.CurrentCulture, Strings.Import_SelectionSummary, _cells.Count, selectedCount);

        var importing = Strings.Import_ImportingReason;
        PickSourceHint = IsImporting ? importing : Strings.Import_PickSourceHint;
        PickTargetHint = IsImporting ? importing : Strings.Import_PickTargetHint;
        TemplateHint = IsImporting ? importing : Strings.Import_TemplateHint;
        EditTemplateHint = IsImporting ? importing : Strings.Import_EditTemplateHint;
        var selectionReason = IsImporting ? importing : _cells.Count == 0 ? Strings.Import_NoFilesReason : null;
        SelectAllNewHint = selectionReason ?? Strings.Import_SelectAllNewHint;
        SelectNoneHint = selectionReason ?? Strings.Import_SelectNoneHint;
        foreach (var card in Cards)
        {
            card.Hint = IsImporting ? importing : Strings.Import_UseCardHint;
        }

        _UpdateEventState();
        _UpdateUnsupported();
        PathPreview = _BuildPathPreview();

        EmptyMessage = _sourceRoot is null ? Strings.Import_EmptyNoSource
            : IsScanning ? Strings.Import_EmptyScanning
            : _cells.Count == 0 ? Strings.Import_EmptyNoFiles
            : string.Empty;
        IsFilesAreaVisible = !IsImporting && !IsResultVisible;
        IsEmptyMessageVisible = IsFilesAreaVisible && EmptyMessage.Length > 0;
        IsGridVisible = IsFilesAreaVisible && EmptyMessage.Length == 0;
        CancelHint = IsCancelling ? Strings.Import_CancellingReason : Strings.Import_CancelHint;

        PickSourceFolderCommand.NotifyCanExecuteChanged();
        PickTargetCommand.NotifyCanExecuteChanged();
        EditTemplateCommand.NotifyCanExecuteChanged();
        SelectAllNewCommand.NotifyCanExecuteChanged();
        SelectNoneCommand.NotifyCanExecuteChanged();
        ImportCommand.NotifyCanExecuteChanged();
        CancelImportCommand.NotifyCanExecuteChanged();
        foreach (var card in Cards)
        {
            card.SelectCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>
    /// Finds why the main button is disabled, in the order the user should fix things.
    /// </summary>
    /// <returns>The sentence shown on hover, or <see langword="null"/> when importing is possible.</returns>
    private string? _DisabledReason()
    {
        if (_sourceRoot is null)
        {
            return Strings.Import_NoSourceReason;
        }

        if (IsScanning)
        {
            return Strings.Import_ScanningReason;
        }

        if (IsImporting)
        {
            return Strings.Import_ImportingReason;
        }

        if (_targetRoot is null)
        {
            return Strings.Import_NoTargetReason;
        }

        if (_plan?.Error == ImportPlanError.TargetOnCard)
        {
            return Strings.Import_TargetOnCardReason;
        }

        if (_plan is null || !_cells.Any(cell => cell.IsSelected))
        {
            return Strings.Import_NothingSelectedReason;
        }

        return null;
    }

    /// <summary>
    /// Enables the event box only when the template in use has a <c>{sự kiện}</c> field.
    /// </summary>
    private void _UpdateEventState()
    {
        var hasEvent = _ActiveTemplate(_settings.Current).Levels
            .Any(level => level.Any(token => token.Kind == TemplateTokenKind.Event));
        IsEventEnabled = hasEvent && !IsImporting;
        EventHint = !hasEvent ? string.Format(CultureInfo.CurrentCulture, Strings.Import_EventMissing, _EventCode)
            : IsImporting ? Strings.Import_ImportingReason
            : Strings.Import_EventExample;
    }

    /// <summary>
    /// Updates the line about unsupported files from the plan.
    /// </summary>
    private void _UpdateUnsupported()
    {
        var names = _plan?.Items
            .Where(item => item.Status == ImportItemStatus.Unsupported)
            .Select(item => _FileName(item.Source.Entry.Path))
            .ToList() ?? [];
        HasUnsupported = names.Count > 0;
        UnsupportedSummary = HasUnsupported
            ? string.Format(CultureInfo.CurrentCulture, Strings.Import_UnsupportedSummary, names.Count, string.Join(", ", names))
            : string.Empty;
    }

    /// <summary>
    /// Lists a few folders the ticked files will be copied to.
    /// </summary>
    /// <returns>Up to three folders, one per line, with "…" when there are more; empty without a target.</returns>
    private string _BuildPathPreview()
    {
        if (_plan is null || _targetRoot is null || _plan.Error != ImportPlanError.None)
        {
            return string.Empty;
        }

        var folders = _plan.Items
            .Where(item => item.TargetPath is not null
                           && _cellsByPath.TryGetValue(item.Source.Entry.Path, out var cell)
                           && cell.IsSelected)
            .Select(item => _Folder(item.TargetPath!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(_MaxPreviewFolders + 1)
            .ToList();
        var lines = folders.Take(_MaxPreviewFolders).Select(folder => folder.Replace('/', Path.DirectorySeparatorChar));
        var text = string.Join(Environment.NewLine, lines);
        return folders.Count > _MaxPreviewFolders ? text + Environment.NewLine + "…" : text;
    }

    /// <summary>
    /// Copies the saved target folder and templates into the screen.
    /// </summary>
    private void _ApplySettings()
    {
        var settings = _settings.Current;
        _applyingSettings = true;
        try
        {
            _targetRoot = settings.TargetRoot;
            TargetLabel = _targetRoot ?? Strings.Import_NoTargetReason;

            var names = settings.Templates.Select(template => template.Format()).ToList();
            if (!names.SequenceEqual(Templates, StringComparer.Ordinal))
            {
                Templates.Clear();
                foreach (var name in names)
                {
                    Templates.Add(name);
                }
            }

            SelectedTemplateIndex = Math.Clamp(settings.ActiveTemplate, 0, Math.Max(0, names.Count - 1));
        }
        finally
        {
            _applyingSettings = false;
        }

        _UpdateEventState();
    }

    /// <summary>
    /// Saves new settings and reports a failure to the user.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    /// <returns><see langword="true"/> when the settings were saved.</returns>
    private bool _TrySaveSettings(AppSettings settings)
    {
        try
        {
            _settings.Save(settings);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusMessage = string.Format(CultureInfo.CurrentCulture, Strings.Import_SaveSettingsFailed, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// Follows settings changed elsewhere, such as on the settings screen.
    /// </summary>
    /// <param name="sender">The settings store.</param>
    /// <param name="e">Empty event data.</param>
    private void _OnSettingsChanged(object? sender, EventArgs e) => _uiDispatcher.Post(() =>
    {
        _ApplySettings();
        _Replan(resetSelection: false);
    });

    /// <summary>
    /// Moves to the user interface thread, then shows the cards that are inserted at that moment.
    /// </summary>
    /// <param name="sender">The watcher that raised the event.</param>
    /// <param name="e">Empty event data.</param>
    private void _OnVolumesChanged(object? sender, EventArgs e) =>
        _uiDispatcher.Post(() =>
        {
            var current = _volumeWatcher.Current;
            _ShowCards(current);
            if (_cardRoot is { } cardRoot && !current.Any(volume => _SamePath(volume.RootPath, cardRoot)))
            {
                _ClearCardSource();
            }
        });

    /// <summary>
    /// Brings the screen back to "no source chosen" because the source card is gone. While files are being copied
    /// it only remembers that, so the grid is cleared when the copy ends.
    /// </summary>
    private void _ClearCardSource()
    {
        if (IsImporting)
        {
            _cardGone = true;
            return;
        }

        _ForgetSource();
        IsResultVisible = false;
        StatusMessage = Strings.Import_CardRemoved;
        _Refresh();
    }

    /// <summary>
    /// Stops listing files, drops the answer of a listing still running and forgets the source, its files and plan.
    /// </summary>
    private void _ForgetSource()
    {
        // Raising the version makes a listing that ignores the cancellation drop its answer.
        _scanCancellation?.Cancel();
        _scanVersion++;
        _cardGone = false;
        _sourceRoot = null;
        _cardRoot = null;
        _files = [];
        _plan = null;
        _ClearCells();
        IsScanning = false;
        SourceLabel = Strings.Import_NoSourceLabel;
    }

    /// <summary>
    /// Replaces the list of cards that can be chosen as the source.
    /// </summary>
    /// <param name="cards">The inserted cards.</param>
    private void _ShowCards(IReadOnlyList<RemovableVolume> cards)
    {
        Cards.Clear();
        foreach (var card in cards)
        {
            var root = card.RootPath;
            var command = new RelayCommand(() => OpenSource(root), () => CanChangeChoices);
            Cards.Add(new ImportCardOption(_CardLabel(card), root, command)
            {
                Hint = IsImporting ? Strings.Import_ImportingReason : Strings.Import_UseCardHint,
            });
        }
    }

    /// <summary>
    /// Gets the template in use, falling back to the first one when the saved position is out of range.
    /// </summary>
    /// <param name="settings">The settings to read.</param>
    /// <returns>The template in use.</returns>
    private static FolderTemplate _ActiveTemplate(AppSettings settings)
    {
        var templates = settings.Templates;
        if (templates.Count == 0)
        {
            return FolderTemplate.Default;
        }

        return templates[settings.ActiveTemplate >= 0 && settings.ActiveTemplate < templates.Count ? settings.ActiveTemplate : 0];
    }

    /// <summary>
    /// Gets the shooting time of a file in local time, the same way the planner picks the folder: the time written
    /// in the photo, or the file date in the time zone of the computer when the photo has none.
    /// </summary>
    /// <param name="file">The source file.</param>
    /// <returns>The local shooting time used to group by day.</returns>
    private DateTime _LocalTakenTime(SourceFile file)
    {
        if (file.Metadata.TakenAt is { } takenAt)
        {
            return takenAt;
        }

        var writeUtc = DateTime.SpecifyKind(file.Entry.LastWriteTimeUtc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(writeUtc, _timeProvider.LocalTimeZone);
    }

    /// <summary>
    /// Builds the text that names a memory card as the source, for example "Thẻ nhớ NIKON (E:)".
    /// </summary>
    /// <param name="card">The card to name.</param>
    /// <returns>The sentence from <see cref="Strings.Import_CardLabel"/> with the card name.</returns>
    private static string _CardLabel(RemovableVolume card) =>
        string.Format(CultureInfo.CurrentCulture, Strings.Import_CardLabel, _CardName(card));

    /// <summary>
    /// Builds the name of a card: its label and drive, or only the drive when it has no label.
    /// </summary>
    /// <param name="card">The card to name.</param>
    /// <returns>For example <c>"NIKON (E:)"</c> or <c>"(E:)"</c>.</returns>
    private static string _CardName(RemovableVolume card)
    {
        var drive = card.RootPath.TrimEnd('\\', '/');
        return string.IsNullOrWhiteSpace(card.Label) ? $"({drive})" : $"{card.Label} ({drive})";
    }

    /// <summary>
    /// Compares two folder paths, ignoring case and trailing separators.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path.</param>
    /// <returns><see langword="true"/> when both name the same folder.</returns>
    private static bool _SamePath(string first, string second) =>
        string.Equals(
            first.Replace('\\', '/').TrimEnd('/'),
            second.Replace('\\', '/').TrimEnd('/'),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the file name part of a path, accepting both <c>/</c> and <c>\</c> as separators.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The text after the last separator.</returns>
    private static string _FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>
    /// Gets the folder part of a path, accepting both <c>/</c> and <c>\</c> as separators.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The text before the last separator, or the whole path when there is none.</returns>
    private static string _Folder(string path)
    {
        var index = path.LastIndexOfAny(['/', '\\']);
        return index < 0 ? path : path[..index];
    }

    /// <summary>
    /// Passes progress reports from the runner's thread to the user interface thread through
    /// <see cref="IUiDispatcher"/>.
    /// </summary>
    private sealed class _UiProgress : IProgress<ImportProgress>
    {
        private readonly IUiDispatcher _dispatcher;
        private readonly Action<ImportProgress> _show;

        /// <summary>
        /// Creates the bridge.
        /// </summary>
        /// <param name="dispatcher">Runs the action on the user interface thread.</param>
        /// <param name="show">Shows one report; always called on the user interface thread.</param>
        public _UiProgress(IUiDispatcher dispatcher, Action<ImportProgress> show)
        {
            _dispatcher = dispatcher;
            _show = show;
        }

        /// <inheritdoc/>
        public void Report(ImportProgress value) => _dispatcher.Post(() => _show(value));
    }
}
