using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the export box and of the export running in the background: the choices of the user, kept between runs
/// through <see cref="ISettingsStore"/>, the progress, cancelling, and the result.
/// </summary>
/// <remarks>
/// One instance is shared by the viewing and the editing screens, so the progress stays visible on both while the
/// photos are written. Exporting only goes through <see cref="IExportRunner"/>; nothing here touches a file.
/// </remarks>
public sealed partial class ExportViewModel : ObservableObject
{
    /// <summary>
    /// The lowest JPEG quality the user can choose (docs/requirement.md §4.5).
    /// </summary>
    private const int _MinQuality = 60;

    /// <summary>
    /// The highest JPEG quality the user can choose.
    /// </summary>
    private const int _MaxQuality = 100;

    /// <summary>
    /// The folder the runner writes into, next to each photo, when no folder is chosen; a fixed name on disk.
    /// </summary>
    private const string _SubfolderName = "Xuat";

    /// <summary>
    /// How many failed file names the result names before it stops listing.
    /// </summary>
    private const int _MaxNamedFailures = 3;

    private readonly IExportRunner _runner;
    private readonly ISettingsStore _settingsStore;
    private readonly ICardGuard _cardGuard;
    private readonly IDialogs _dialogs;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly IReadOnlyFiles _files;

    /// <summary>
    /// The photos the open box exports, in grid order.
    /// </summary>
    private IReadOnlyList<string> _paths = [];

    /// <summary>
    /// Cancels the export that runs; <see langword="null"/> when none runs.
    /// </summary>
    private CancellationTokenSource? _cancellation;

    /// <summary>
    /// The number of the export that runs; progress reported by an older one is dropped.
    /// </summary>
    private int _runVersion;

    /// <summary>
    /// The number of the folder check that runs; the answer of an older one is dropped.
    /// </summary>
    private int _checkVersion;

    /// <summary>
    /// Creates the view model; the choices are read from the settings each time the box opens.
    /// </summary>
    /// <param name="runner">Writes the JPEG files in the background.</param>
    /// <param name="settingsStore">Keeps the choices of the box between runs of the app.</param>
    /// <param name="cardGuard">Tells whether a chosen folder is on a memory card, where nothing is written.</param>
    /// <param name="dialogs">Lets the user choose the folder to export to.</param>
    /// <param name="uiDispatcher">Moves progress and results to the user interface thread.</param>
    /// <param name="files">
    /// Tells whether the target folder or a failed photo is on the network, so the result can hint at a lost
    /// connection.
    /// </param>
    public ExportViewModel(
        IExportRunner runner,
        ISettingsStore settingsStore,
        ICardGuard cardGuard,
        IDialogs dialogs,
        IUiDispatcher uiDispatcher,
        IReadOnlyFiles files)
    {
        _runner = runner;
        _settingsStore = settingsStore;
        _cardGuard = cardGuard;
        _dialogs = dialogs;
        _uiDispatcher = uiDispatcher;
        _files = files;
        _UpdateDialogState();
    }

    /// <summary>
    /// Gets a value indicating whether the export box is shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsDialogOpen { get; private set; }

    /// <summary>
    /// Gets the title of the box, for example "Xuất 12 ảnh".
    /// </summary>
    [ObservableProperty]
    public partial string DialogTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets or sets the JPEG quality, from 60 to 100; 90 by default.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QualityText))]
    public partial double Quality { get; set; } = 90;

    /// <summary>
    /// Gets the quality as shown next to its slider.
    /// </summary>
    public string QualityText => _QualityValue.ToString(CultureInfo.CurrentCulture);

    /// <summary>
    /// Gets or sets the long edge: 0 original (default), 1 for 4096 px, 2 for 2048 px, 3 for 1080 px.
    /// </summary>
    [ObservableProperty]
    public partial int SizeIndex { get; set; }

    /// <summary>
    /// Gets or sets where the photos go: 0 for the "Xuat" folder next to each photo (default), 1 for the folder the
    /// user chose.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomTarget))]
    public partial int TargetIndex { get; set; }

    /// <summary>
    /// Gets a value indicating whether the photos go to the folder the user chose.
    /// </summary>
    public bool IsCustomTarget => TargetIndex == 1;

    /// <summary>
    /// Gets the folder the user chose; <see langword="null"/> before one was chosen.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomFolderText))]
    public partial string? CustomFolder { get; private set; }

    /// <summary>
    /// Gets the chosen folder as shown in the box, or a sentence saying none is chosen.
    /// </summary>
    public string CustomFolderText => CustomFolder ?? Strings.Export_NoFolder;

    /// <summary>
    /// Gets the reason the chosen folder was refused, for example because it is on a memory card. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTargetError))]
    public partial string TargetError { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="TargetError"/> is shown.
    /// </summary>
    public bool HasTargetError => TargetError.Length > 0;

    /// <summary>
    /// Gets a value indicating whether a folder is being checked, so the export cannot start yet.
    /// </summary>
    [ObservableProperty]
    public partial bool IsCheckingFolder { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the GPS position is kept in the exported files; kept by default.
    /// </summary>
    [ObservableProperty]
    public partial bool KeepGps { get; set; } = true;

    /// <summary>
    /// Gets the text of the button that starts the export, for example "Xuất 12 ảnh".
    /// </summary>
    [ObservableProperty]
    public partial string StartLabel { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the button that starts the export, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string StartHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether an export runs in the background.
    /// </summary>
    [ObservableProperty]
    public partial bool IsRunning { get; private set; }

    /// <summary>
    /// Gets how far the export is, from 0 to 100.
    /// </summary>
    [ObservableProperty]
    public partial double ProgressPercent { get; private set; }

    /// <summary>
    /// Gets the line of the progress strip: the progress while running, the result when done.
    /// </summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the progress strip is shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsStatusVisible { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the last export ended with photos that could not be exported.
    /// </summary>
    [ObservableProperty]
    public partial bool HasFailures { get; private set; }

    /// <summary>
    /// Opens the export box for some photos, with the choices used last time. Does nothing while an export runs.
    /// </summary>
    /// <param name="photoPaths">The photos to export, in grid order; the JPEG of a pair.</param>
    internal void Open(IReadOnlyList<string> photoPaths)
    {
        ArgumentNullException.ThrowIfNull(photoPaths);
        if (IsRunning || photoPaths.Count == 0)
        {
            return;
        }

        _paths = photoPaths.ToArray();
        var options = _settingsStore.Current.Export;
        Quality = Math.Clamp(options.Quality, _MinQuality, _MaxQuality);
        SizeIndex = Math.Clamp((int)options.Size, 0, 3);
        KeepGps = options.KeepGps;
        CustomFolder = string.IsNullOrEmpty(options.TargetDirectory) ? null : options.TargetDirectory;
        TargetIndex = CustomFolder is null ? 0 : 1;
        TargetError = string.Empty;
        DialogTitle = string.Format(CultureInfo.CurrentCulture, Strings.Export_Title, _paths.Count);
        StartLabel = string.Format(CultureInfo.CurrentCulture, Strings.Export_Start, _paths.Count);
        IsDialogOpen = true;
        if (CustomFolder is { } folder)
        {
            // A folder remembered from last time may now be on a card that was inserted under the same letter.
            _ = _CheckFolderAsync(folder);
        }

        _UpdateDialogState();
    }

    /// <summary>
    /// Lets the user choose the folder to export to. A folder on a memory card is refused with the reason.
    /// </summary>
    /// <returns>A task that completes when the folder was checked or the user cancelled.</returns>
    [RelayCommand]
    private async Task PickFolderAsync()
    {
        var folder = await _dialogs.PickFolderAsync(CustomFolder);
        if (string.IsNullOrEmpty(folder) || !IsDialogOpen)
        {
            return;
        }

        await _CheckFolderAsync(folder);
    }

    /// <summary>
    /// Closes the box without exporting; the choices made are kept for next time.
    /// </summary>
    [RelayCommand]
    private void CloseDialog()
    {
        if (!IsDialogOpen)
        {
            return;
        }

        IsDialogOpen = false;
        _SaveOptions(_CurrentOptions());
    }

    /// <summary>
    /// Closes the box and starts exporting in the background; the screens stay usable meanwhile.
    /// </summary>
    /// <returns>A task that completes when the export ended, was cancelled or failed.</returns>
    [RelayCommand(CanExecute = nameof(_CanStart))]
    private async Task StartAsync()
    {
        if (!_CanStart())
        {
            return;
        }

        var options = _CurrentOptions();
        var paths = _paths;
        IsDialogOpen = false;
        _SaveOptions(options);

        _cancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        var version = ++_runVersion;
        IsRunning = true;
        HasFailures = false;
        IsStatusVisible = true;
        ProgressPercent = 0;
        StatusText = string.Format(CultureInfo.CurrentCulture, Strings.Export_Running, 0, paths.Count);
        _UpdateDialogState();

        var progress = new _UiProgress(this, version);
        var watch = Stopwatch.StartNew();
        IReadOnlyList<ExportItemResult>? results;
        try
        {
            // Even choosing the target names reads the disk, so the whole run starts off the user interface thread.
            results = await Task.Run(() => _runner.RunAsync(paths, options, progress, cancellation.Token))
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidOperationException or System.Security.SecurityException)
        {
            results = null;
        }

        var seconds = watch.Elapsed.TotalSeconds;

        // Still off the user interface thread: telling a mapped network drive may ask the system about the drive.
        var networkHint = results is not null && _TouchesNetwork(options, results);
        _uiDispatcher.Post(() =>
        {
            if (version != _runVersion)
            {
                return;
            }

            cancellation.Dispose();
            if (ReferenceEquals(_cancellation, cancellation))
            {
                _cancellation = null;
            }

            IsRunning = false;
            _ShowResult(paths, options, results, seconds, networkHint);
            _UpdateDialogState();
        });
    }

    /// <summary>
    /// Stops the export that runs; photos already written stay, and no half-written file is left.
    /// </summary>
    [RelayCommand]
    private void CancelExport()
    {
        if (IsRunning)
        {
            _cancellation?.Cancel();
        }
    }

    /// <summary>
    /// Hides the result of the last export.
    /// </summary>
    [RelayCommand]
    private void CloseStatus()
    {
        if (!IsRunning)
        {
            IsStatusVisible = false;
        }
    }

    /// <summary>
    /// Tells whether the export can start.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the box is open, no export runs, no folder is being checked, and a chosen folder
    /// target has an accepted folder.
    /// </returns>
    private bool _CanStart() =>
        IsDialogOpen && !IsRunning && !IsCheckingFolder && _paths.Count > 0
        && (!IsCustomTarget || (CustomFolder is not null && !HasTargetError));

    /// <summary>
    /// Keeps the quality within its range.
    /// </summary>
    /// <param name="value">The new quality.</param>
    partial void OnQualityChanged(double value)
    {
        var clamped = Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), _MinQuality, _MaxQuality);
        if (clamped != value)
        {
            Quality = clamped;
        }
    }

    /// <summary>
    /// Updates the start button when the target changes.
    /// </summary>
    /// <param name="value">The new target.</param>
    partial void OnTargetIndexChanged(int value) => _UpdateDialogState();

    /// <summary>
    /// Gets the quality as a whole number within its range.
    /// </summary>
    private int _QualityValue => (int)Math.Clamp(Math.Round(Quality, MidpointRounding.AwayFromZero), _MinQuality, _MaxQuality);

    /// <summary>
    /// Builds the export choices from the box.
    /// </summary>
    /// <returns>The choices; the chosen folder only when the photos go there.</returns>
    private ExportOptions _CurrentOptions() => new()
    {
        Quality = _QualityValue,
        Size = SizeIndex switch
        {
            1 => ExportSize.Edge4096,
            2 => ExportSize.Edge2048,
            3 => ExportSize.Edge1080,
            _ => ExportSize.Original,
        },
        TargetDirectory = IsCustomTarget && !HasTargetError ? CustomFolder : null,
        KeepGps = KeepGps,
    };

    /// <summary>
    /// Saves the export choices in the settings in the background, unless they did not change. A settings file that
    /// cannot be written only loses the choices for the next run.
    /// </summary>
    /// <param name="options">The choices to keep.</param>
    private void _SaveOptions(ExportOptions options)
    {
        if (_settingsStore.Current.Export == options)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                _settingsStore.Save(_settingsStore.Current with { Export = options });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                           or System.Security.SecurityException or InvalidOperationException)
            {
                // The export itself does not depend on the settings file.
            }
        });
    }

    /// <summary>
    /// Checks off the user interface thread whether a folder is on a memory card, then takes it as the target or
    /// refuses it with the reason.
    /// </summary>
    /// <param name="folder">The full path of the folder.</param>
    /// <returns>A task that completes when the answer has been shown.</returns>
    private async Task _CheckFolderAsync(string folder)
    {
        var version = ++_checkVersion;
        IsCheckingFolder = true;
        TargetError = string.Empty;
        _UpdateDialogState();

        bool onCard;
        try
        {
            onCard = await Task.Run(() => _cardGuard.IsOnCard(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            // A folder that cannot be checked counts as being on a card: nothing may be written there.
            onCard = true;
        }

        if (version != _checkVersion)
        {
            return;
        }

        IsCheckingFolder = false;
        if (onCard)
        {
            TargetError = Strings.Export_TargetOnCard;
        }
        else
        {
            CustomFolder = folder;
            TargetIndex = 1;
        }

        _UpdateDialogState();
    }

    /// <summary>
    /// Recomputes the tooltip and the state of the start button.
    /// </summary>
    private void _UpdateDialogState()
    {
        StartHint = IsRunning ? Strings.Export_BusyReason
            : IsCheckingFolder ? Strings.Export_CheckingFolder
            : IsCustomTarget && HasTargetError ? TargetError
            : IsCustomTarget && CustomFolder is null ? Strings.Export_NeedFolderReason
            : Strings.Export_StartTip;
        StartCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Shows a progress report of the export that runs.
    /// </summary>
    /// <param name="version">The number of the export that reported.</param>
    /// <param name="report">The report.</param>
    private void _ShowProgress(int version, ExportProgress report)
    {
        if (version != _runVersion || !IsRunning || report.Total <= 0)
        {
            return;
        }

        var percent = 100.0 * report.Done / report.Total;
        if (percent < ProgressPercent)
        {
            // Reports posted from several threads may arrive out of order; the bar never goes back.
            return;
        }

        ProgressPercent = percent;
        StatusText = string.Format(CultureInfo.CurrentCulture, Strings.Export_Running, report.Done, report.Total);
    }

    /// <summary>
    /// Builds the result line of an export: how many photos were written and where, how long it took, whether it was
    /// cancelled, and which photos failed.
    /// </summary>
    /// <param name="paths">The photos that were exported.</param>
    /// <param name="options">The choices used.</param>
    /// <param name="results">The result of each photo, or <see langword="null"/> when the run itself failed.</param>
    /// <param name="seconds">How long the run took.</param>
    /// <param name="networkHint">
    /// Whether the target folder or a failed photo is on the network, so failures may come from a lost connection.
    /// </param>
    private void _ShowResult(
        IReadOnlyList<string> paths,
        ExportOptions options,
        IReadOnlyList<ExportItemResult>? results,
        double seconds,
        bool networkHint)
    {
        if (results is null)
        {
            ProgressPercent = 0;
            HasFailures = true;
            StatusText = Strings.Export_RunFailed;
            return;
        }

        var culture = CultureInfo.CurrentCulture;
        var exported = results.Count(result => result.Outcome == ExportOutcome.Exported);
        var failed = results.Where(result => result.Outcome == ExportOutcome.Failed)
            .Select(result => System.IO.Path.GetFileName(result.SourcePath))
            .ToList();
        var cancelled = results.Any(result => result.Outcome == ExportOutcome.Cancelled);

        var text = string.Format(
            culture,
            Strings.Export_Done,
            exported,
            paths.Count,
            _Place(paths, options),
            Math.Round(seconds, 1).ToString("0.#", culture));
        if (cancelled)
        {
            text = Strings.Export_Cancelled + " " + text;
        }

        if (failed.Count > 0)
        {
            var names = string.Join(", ", failed.Take(_MaxNamedFailures));
            if (failed.Count > _MaxNamedFailures)
            {
                names += ", …";
            }

            text += " " + string.Format(culture, Strings.Export_FailedSome, failed.Count, names);
            if (networkHint)
            {
                text += " " + Strings.Export_NetworkHint;
            }
        }

        HasFailures = failed.Count > 0;
        ProgressPercent = paths.Count == 0 ? 0 : 100.0 * (exported + failed.Count) / paths.Count;
        StatusText = text;
    }

    /// <summary>
    /// Tells whether an export with failures touched the network: the chosen folder, or a photo that failed, is on a
    /// network path. A path that cannot be checked counts as local.
    /// </summary>
    /// <param name="options">The choices used.</param>
    /// <param name="results">The result of each photo.</param>
    /// <returns><see langword="true"/> when a photo failed and the target or a failed photo is on the network.</returns>
    private bool _TouchesNetwork(ExportOptions options, IReadOnlyList<ExportItemResult> results)
    {
        var failed = results.Where(result => result.Outcome == ExportOutcome.Failed).ToList();
        if (failed.Count == 0)
        {
            return false;
        }

        return (options.TargetDirectory is { } target && _IsNetwork(target))
            || failed.Any(result => _IsNetwork(result.SourcePath));
    }

    /// <summary>
    /// Asks whether a path is on the network, turning an unexpected failure of the check into "no".
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns><see langword="true"/> when the path is known to be on the network.</returns>
    private bool _IsNetwork(string path)
    {
        try
        {
            return _files.IsNetworkPath(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// Names the place the photos were written to: the chosen folder, the "Xuat" folder of the photos when they all
    /// come from one folder, or a sentence for "next to each photo".
    /// </summary>
    /// <param name="paths">The photos that were exported.</param>
    /// <param name="options">The choices used.</param>
    /// <returns>The place as shown to the user.</returns>
    private static string _Place(IReadOnlyList<string> paths, ExportOptions options)
    {
        if (options.TargetDirectory is { } target)
        {
            return target;
        }

        var folders = paths.Select(path => System.IO.Path.GetDirectoryName(path) ?? string.Empty)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToList();
        return folders.Count == 1 && folders[0].Length > 0
            ? System.IO.Path.Combine(folders[0], _SubfolderName)
            : Strings.Export_PlaceSubfolder;
    }

    /// <summary>
    /// Moves the progress reports of the runner, which come from its worker threads, to the user interface thread.
    /// </summary>
    private sealed class _UiProgress : IProgress<ExportProgress>
    {
        private readonly ExportViewModel _owner;
        private readonly int _version;

        /// <summary>
        /// Creates the reporter of one export.
        /// </summary>
        /// <param name="owner">The view model that shows the progress.</param>
        /// <param name="version">The number of the export.</param>
        public _UiProgress(ExportViewModel owner, int version)
        {
            _owner = owner;
            _version = version;
        }

        /// <inheritdoc/>
        public void Report(ExportProgress value) =>
            _owner._uiDispatcher.Post(() => _owner._ShowProgress(_version, value));
    }
}
