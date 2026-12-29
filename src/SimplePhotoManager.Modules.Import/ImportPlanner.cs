using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Import;

/// <inheritdoc cref="IImportPlanner"/>
internal sealed class ImportPlanner : IImportPlanner
{
    private readonly IReadOnlyFiles _files;
    private readonly IImportHistory _history;
    private readonly ICardGuard _cardGuard;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Creates a planner that checks history, existing targets and memory cards through the given services.
    /// </summary>
    /// <param name="files">The read-only file access used to check whether a previous target still exists.</param>
    /// <param name="history">The history of earlier imports.</param>
    /// <param name="cardGuard">The guard that tells whether a path is on a memory card.</param>
    /// <param name="timeProvider">The source of the local time zone of the computer.</param>
    public ImportPlanner(IReadOnlyFiles files, IImportHistory history, ICardGuard cardGuard, TimeProvider timeProvider)
    {
        _files = files;
        _history = history;
        _cardGuard = cardGuard;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    public ImportPlan Plan(IReadOnlyList<SourceFile> files, ImportRequest request)
    {
        var targetRoot = request.TargetRoot.TrimEnd('/', '\\');
        var items = new List<ImportItem>(files.Count);
        foreach (var file in files)
        {
            items.Add(_PlanItem(file, request, targetRoot));
        }

        var error = _IsTargetOnCard(request) ? ImportPlanError.TargetOnCard : ImportPlanError.None;
        return new ImportPlan(request, items, error);
    }

    /// <summary>
    /// Decides the status and target path of one source file.
    /// </summary>
    /// <param name="file">The source file to plan.</param>
    /// <param name="request">The choices of the user.</param>
    /// <param name="targetRoot">The target root without trailing separators.</param>
    /// <returns>The planned item.</returns>
    private ImportItem _PlanItem(SourceFile file, ImportRequest request, string targetRoot)
    {
        var (localTime, utcTime, usedFileDate) = _TakenTimes(file);

        if (!FileKinds.IsImportable(file.Kind))
        {
            return new ImportItem(file, ImportItemStatus.Unsupported, null, usedFileDate, SelectedByDefault: false);
        }

        var fileName = _FileName(file.Entry.Path);
        var record = _history.Find(fileName, file.Entry.Length, utcTime);
        if (record is not null && _files.FileExists(record.TargetPath))
        {
            return new ImportItem(
                file, ImportItemStatus.AlreadyImported, record.TargetPath, usedFileDate, SelectedByDefault: false);
        }

        var values = new TemplateValues(
            request.Names.Resolve(file.Metadata.Model),
            file.Metadata.Make ?? "",
            localTime,
            file.Kind,
            request.Event);
        var folder = FolderPathBuilder.Build(request.Template, values);
        var targetPath = targetRoot + "/" + folder + "/" + fileName;
        return new ImportItem(file, ImportItemStatus.New, targetPath, usedFileDate, SelectedByDefault: true);
    }

    /// <summary>
    /// Works out the taken time of a file in local time (for the folder template) and in UTC (for the history).
    /// </summary>
    /// <param name="file">The source file.</param>
    /// <returns>The local time, the UTC time and whether the file date was used instead of the taken time.</returns>
    private (DateTime Local, DateTime Utc, bool UsedFileDate) _TakenTimes(SourceFile file)
    {
        var zone = _timeProvider.LocalTimeZone;
        if (file.Metadata.TakenAt is { } takenAt)
        {
            // EXIF times carry no zone; treat them as the computer's local time.
            var local = DateTime.SpecifyKind(takenAt, DateTimeKind.Unspecified);
            DateTime utc;
            if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            {
                // Daylight-saving gaps and overlaps have no single answer, so fall back to the standard offset.
                utc = DateTime.SpecifyKind(local - zone.BaseUtcOffset, DateTimeKind.Utc);
            }
            else
            {
                utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
            }

            return (takenAt, utc, false);
        }

        var writeUtc = DateTime.SpecifyKind(file.Entry.LastWriteTimeUtc, DateTimeKind.Utc);
        return (TimeZoneInfo.ConvertTimeFromUtc(writeUtc, zone), file.Entry.LastWriteTimeUtc, true);
    }

    /// <summary>
    /// Checks whether the target root is inside the source card or on any memory card.
    /// </summary>
    /// <param name="request">The choices of the user.</param>
    /// <returns><see langword="true"/> when importing would write onto a memory card.</returns>
    private bool _IsTargetOnCard(ImportRequest request)
    {
        if (request.CardRoot is not null)
        {
            var card = _NormalizePath(request.CardRoot);
            var target = _NormalizePath(request.TargetRoot);
            if (string.Equals(target, card, StringComparison.OrdinalIgnoreCase)
                || target.StartsWith(card + "/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return _cardGuard.IsOnCard(request.TargetRoot);
    }

    /// <summary>
    /// Turns <c>\</c> into <c>/</c> and removes trailing separators so paths can be compared as text.
    /// </summary>
    /// <param name="path">The path to normalize.</param>
    /// <returns>The normalized path.</returns>
    private static string _NormalizePath(string path) => path.Replace('\\', '/').TrimEnd('/');

    /// <summary>
    /// Gets the file name part of a path, accepting both <c>/</c> and <c>\</c> as separators.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The text after the last separator, or the whole path when there is none.</returns>
    private static string _FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
}
