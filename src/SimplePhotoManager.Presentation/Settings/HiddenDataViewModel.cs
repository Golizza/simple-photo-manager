using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the "Dữ liệu ẩn cạnh ảnh" block of the settings screen: counts the hidden data next to photos and deletes it.
/// </summary>
public sealed partial class HiddenDataViewModel : ObservableObject
{
    private readonly IHiddenDataCleaner _cleaner;
    private readonly IDialogs _dialogs;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ViewingViewModel _viewing;
    private readonly EditingViewModel _editing;
    private HiddenDataSummary? _last;

    /// <summary>
    /// Creates the block.
    /// </summary>
    /// <param name="cleaner">Counts and deletes the hidden data.</param>
    /// <param name="dialogs">Asks the user to confirm the deleting.</param>
    /// <param name="uiDispatcher">Moves results from background threads to the user interface thread.</param>
    /// <param name="viewing">The viewing screen, which reads the open folder again after the deleting.</param>
    /// <param name="editing">The editing screen, which loads the open photo again after the deleting.</param>
    public HiddenDataViewModel(
        IHiddenDataCleaner cleaner,
        IDialogs dialogs,
        IUiDispatcher uiDispatcher,
        ViewingViewModel viewing,
        EditingViewModel editing)
    {
        ArgumentNullException.ThrowIfNull(cleaner);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(uiDispatcher);
        ArgumentNullException.ThrowIfNull(viewing);
        ArgumentNullException.ThrowIfNull(editing);
        _cleaner = cleaner;
        _dialogs = dialogs;
        _uiDispatcher = uiDispatcher;
        _viewing = viewing;
        _editing = editing;
        MeasureCommand = new AsyncRelayCommand(_MeasureAsync);
        ClearCommand = new AsyncRelayCommand(_ClearAsync, _CanClear);
    }

    /// <summary>
    /// Gets the line that tells what hidden data there is.
    /// </summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the data is being counted or deleted.
    /// </summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>
    /// Gets the line that tells the result of the last deleting.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusMessage))]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="StatusMessage"/> is shown.
    /// </summary>
    public bool HasStatusMessage => StatusMessage.Length > 0;

    /// <summary>
    /// Gets the tooltip of the delete button, which says why it is disabled; <see langword="null"/>, so no tooltip
    /// shows, while there is data to delete.
    /// </summary>
    [ObservableProperty]
    public partial string? ClearHint { get; private set; }

    /// <summary>
    /// Gets the command that counts the hidden data on a background thread.
    /// </summary>
    public IAsyncRelayCommand MeasureCommand { get; }

    /// <summary>
    /// Gets the command that asks for confirmation and then deletes the hidden data.
    /// </summary>
    public IAsyncRelayCommand ClearCommand { get; }

    /// <summary>
    /// Keeps the delete button in step with the busy state.
    /// </summary>
    /// <param name="value">The new busy state.</param>
    partial void OnIsBusyChanged(bool value) => ClearCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// Counts the hidden data on a background thread and shows the counts.
    /// </summary>
    /// <returns>A task that completes when the counts are shown.</returns>
    private async Task _MeasureAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        SummaryText = Strings.Settings_HiddenDataCounting;
        try
        {
            await _MeasureCoreAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Counts the hidden data on a background thread and shows the counts, without touching the busy state.
    /// </summary>
    /// <returns>A task that completes when the counts are shown.</returns>
    private async Task _MeasureCoreAsync()
    {
        HiddenDataSummary? summary;
        try
        {
            summary = await Task.Run(() => _cleaner.Measure(CancellationToken.None));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            summary = null;
        }

        _last = summary;
        SummaryText = summary is { } found && _HasData(found) ? _Summary(found) : Strings.Settings_HiddenDataEmpty;
        ClearHint = _CanClearData() ? null : Strings.Settings_HiddenDataEmpty;
        ClearCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Waits for the edits still being written, asks for confirmation, deletes the hidden data on a background thread,
    /// counts again and makes the viewing and editing screens read their photos again.
    /// </summary>
    /// <returns>A task that completes when the result is shown.</returns>
    private async Task _ClearAsync()
    {
        if (!_CanClear() || _last is not { } found)
        {
            return;
        }

        // An edit still being written would otherwise land after the deleting and bring hidden data back.
        await Task.WhenAny(_editing.PendingSaves);

        var message = string.Format(
            CultureInfo.CurrentCulture, Strings.Settings_HiddenDataConfirmMessage, found.Folders, found.Edits, found.Picks);
        if (found.Originals > 0)
        {
            message += " " + string.Format(
                CultureInfo.CurrentCulture, Strings.Settings_HiddenDataConfirmOriginals, found.Originals);
        }

        var confirmed = await _dialogs.ConfirmAsync(
            Strings.Settings_HiddenDataConfirmTitle, message, Strings.Settings_HiddenDataConfirm);
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var total = found.Edits + found.Picks + found.Originals;
        StatusMessage = _CleaningText(0, total);
        HiddenDataSummary? cleaned;
        try
        {
            // A report that arrives after the deleting ended must not hide the result.
            var progress = new _PostingProgress(_uiDispatcher, done =>
            {
                if (IsBusy)
                {
                    StatusMessage = _CleaningText(done, total);
                }
            });
            cleaned = await Task.Run(() => _cleaner.Clean(progress, CancellationToken.None));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            cleaned = null;
        }

        try
        {
            await _MeasureCoreAsync();
        }
        finally
        {
            IsBusy = false;
        }

        StatusMessage = cleaned is { } result ? _DoneText(result) : string.Empty;

        // The deleted edits and Pick marks are still in memory on the other screens.
        _editing.ReloadAll();
        await _viewing.ReloadFolderAsync();
    }

    /// <summary>
    /// Tells whether the delete button can be used.
    /// </summary>
    /// <returns><see langword="true"/> when nothing is running and the last counting found something.</returns>
    private bool _CanClear() => !IsBusy && _CanClearData();

    /// <summary>
    /// Tells whether the last counting found something to delete.
    /// </summary>
    /// <returns><see langword="true"/> when at least one count of the last counting is above zero.</returns>
    private bool _CanClearData() => _last is { } found && _HasData(found);

    /// <summary>
    /// Tells whether counts hold anything to delete.
    /// </summary>
    /// <param name="summary">The counts.</param>
    /// <returns><see langword="true"/> when at least one count is above zero.</returns>
    private static bool _HasData(HiddenDataSummary summary) =>
        summary.Folders > 0 || summary.Edits > 0 || summary.Picks > 0 || summary.Originals > 0 || summary.Bytes > 0;

    /// <summary>
    /// Writes the counts for the screen.
    /// </summary>
    /// <param name="summary">The counts.</param>
    /// <returns>The summary line, with the size in megabytes or kilobytes.</returns>
    private static string _Summary(HiddenDataSummary summary) =>
        string.Format(
            CultureInfo.CurrentCulture,
            Strings.Settings_HiddenDataSummary,
            summary.Folders,
            summary.Edits,
            summary.Picks,
            summary.Originals,
            _FileSize(summary.Bytes));

    /// <summary>
    /// Writes the progress of the deleting.
    /// </summary>
    /// <param name="done">The number of files deleted so far.</param>
    /// <param name="total">The number of files counted before the deleting.</param>
    /// <returns>The progress line.</returns>
    private static string _CleaningText(int done, int total) =>
        // Damaged copies are deleted too but not counted, so the total never shows below the files done.
        string.Format(CultureInfo.CurrentCulture, Strings.Settings_HiddenDataCleaning, done, Math.Max(done, total));

    /// <summary>
    /// Writes the result of the deleting.
    /// </summary>
    /// <param name="result">What was deleted and skipped.</param>
    /// <returns>The result line, with the skipped items when there are any.</returns>
    private static string _DoneText(HiddenDataSummary result)
    {
        var text = string.Format(CultureInfo.CurrentCulture, Strings.Settings_HiddenDataDone, result.Folders);
        return result.Skipped > 0
            ? text + " " + string.Format(CultureInfo.CurrentCulture, Strings.Settings_HiddenDataSkipped, result.Skipped)
            : text;
    }

    /// <summary>
    /// Writes a size in bytes with the size words of the information panel.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The size in megabytes with one decimal, or in kilobytes below one megabyte.</returns>
    private static string _FileSize(long bytes)
    {
        const double kilobyte = 1024;
        const double megabyte = kilobyte * 1024;
        var culture = CultureInfo.CurrentCulture;
        return bytes >= megabyte
            ? string.Format(culture, Strings.Viewing_InfoMegabytes, (bytes / megabyte).ToString("0.0", culture))
            : string.Format(culture, Strings.Viewing_InfoKilobytes, Math.Ceiling(bytes / kilobyte).ToString("0", culture));
    }

    /// <summary>
    /// A progress that hands every report to the user interface thread.
    /// </summary>
    private sealed class _PostingProgress : IProgress<int>
    {
        private readonly IUiDispatcher _dispatcher;
        private readonly Action<int> _action;

        /// <summary>
        /// Creates the progress.
        /// </summary>
        /// <param name="dispatcher">Runs the action on the user interface thread.</param>
        /// <param name="action">Shows one report.</param>
        public _PostingProgress(IUiDispatcher dispatcher, Action<int> action)
        {
            _dispatcher = dispatcher;
            _action = action;
        }

        /// <inheritdoc/>
        public void Report(int value) => _dispatcher.Post(() => _action(value));
    }
}
