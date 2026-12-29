using System.Globalization;
using System.Security.Cryptography;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Import;

/// <inheritdoc cref="IImportRunner"/>
internal sealed class ImportRunner : IImportRunner
{
    private const string _PartSuffix = ".spm-part";
    private const int _FlushEvery = 20;
    private const int _MaxNumber = 9999;
    private const int _BufferSize = 1 << 20;
    private const long _SpaceReserve = 1L << 30;

    private readonly IReadOnlyFiles _readOnlyFiles;
    private readonly INewFiles _newFiles;
    private readonly IImportHistory _history;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Creates a runner that copies through the given services.
    /// </summary>
    /// <param name="readOnlyFiles">The read-only file access used to read sources and copies.</param>
    /// <param name="newFiles">The access used to create new files.</param>
    /// <param name="history">The history of imports.</param>
    /// <param name="timeProvider">The source of the local time zone of the computer.</param>
    public ImportRunner(IReadOnlyFiles readOnlyFiles, INewFiles newFiles, IImportHistory history, TimeProvider timeProvider)
    {
        _readOnlyFiles = readOnlyFiles;
        _newFiles = newFiles;
        _history = history;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The free space at the target is checked first; when it is too small nothing is copied. Files that belong
    /// together (same source folder and same name without extension) get one shared <c>_n</c> suffix that is
    /// chosen before anything is copied. Each copy goes to a part file, is read back and compared by SHA-256, and
    /// only then gets its final name. Nothing is ever overwritten. A read or write error fails only that file;
    /// cancelling marks the unfinished files as cancelled and returns normally. Unselected items that were
    /// imported before are compared with their copy at the target.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Thrown when the plan has an error, such as a target on a memory card.</exception>
    public async Task<ImportResult> RunAsync(
        ImportPlan plan, IReadOnlySet<string> selectedPaths, IProgress<ImportProgress>? progress, CancellationToken ct)
    {
        if (plan.Error != ImportPlanError.None)
        {
            throw new InvalidOperationException($"The import plan cannot be run: {plan.Error}.");
        }

        var items = plan.Items;
        var results = new ImportItemResult?[items.Count];
        var selected = new List<int>();
        var toVerify = new List<int>();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Status == ImportItemStatus.Unsupported || item.TargetPath is null)
            {
                results[i] = new ImportItemResult(item, ImportOutcome.Unsupported, null, null);
            }
            else if (!selectedPaths.Contains(item.Source.Entry.Path))
            {
                results[i] = new ImportItemResult(item, ImportOutcome.NotSelected, null, null);
                if (item.Status == ImportItemStatus.AlreadyImported)
                {
                    toVerify.Add(i);
                }
            }
            else
            {
                selected.Add(i);
            }
        }

        var totalFiles = selected.Count;
        var totalBytes = selected.Sum(i => items[i].Source.Entry.Length);
        var missingBytes = 0L;
        if (totalFiles > 0)
        {
            var needed = totalBytes + _SpaceReserve;
            missingBytes = Math.Max(0L, needed - _newFiles.GetFreeBytes(plan.Request.TargetRoot));
        }

        if (missingBytes > 0)
        {
            foreach (var index in selected)
            {
                results[index] = new ImportItemResult(items[index], ImportOutcome.Cancelled, null, null);
            }

            _history.Flush();
            return new ImportResult(results.Select(result => result!).ToList(), missingBytes);
        }

        await _CopySelectedAsync(items, selected, results, progress, totalBytes, ct);

        foreach (var index in toVerify)
        {
            if (await _VerifyAlreadyImportedAsync(items[index], ct))
            {
                results[index] = new ImportItemResult(items[index], ImportOutcome.AlreadyThere, items[index].TargetPath, null);
            }
        }

        _history.Flush();
        return new ImportResult(results.Select(result => result!).ToList(), 0);
    }

    /// <summary>
    /// Copies the selected items one after another, pair by pair, and records each result.
    /// </summary>
    /// <param name="items">All items of the plan.</param>
    /// <param name="selected">The indexes of the selected items, in plan order.</param>
    /// <param name="results">The results by item index; filled in for every selected item.</param>
    /// <param name="progress">Receives a report after each finished file, or <see langword="null"/>.</param>
    /// <param name="totalBytes">The total size of the selected items.</param>
    /// <param name="ct">Cancels the copy; the unfinished files are then marked as cancelled.</param>
    /// <returns>A task that completes when every selected item has a result.</returns>
    private async Task _CopySelectedAsync(
        IReadOnlyList<ImportItem> items,
        List<int> selected,
        ImportItemResult?[] results,
        IProgress<ImportProgress>? progress,
        long totalBytes,
        CancellationToken ct)
    {
        var totalFiles = selected.Count;
        var doneFiles = 0;
        var doneBytes = 0L;
        var importedSinceFlush = 0;

        foreach (var group in _Groups(items, selected))
        {
            Dictionary<int, _Decision>? decisions = null;
            if (!ct.IsCancellationRequested)
            {
                try
                {
                    decisions = await _ChooseNumberAsync(items, group, ct);
                }
                catch (OperationCanceledException)
                {
                    decisions = null;
                }
            }

            foreach (var index in group)
            {
                var item = items[index];
                if (decisions is null || ct.IsCancellationRequested)
                {
                    results[index] = new ImportItemResult(item, ImportOutcome.Cancelled, null, null);
                    continue;
                }

                var decision = decisions[index];
                ImportItemResult result;
                if (decision.Error is not null)
                {
                    result = new ImportItemResult(item, ImportOutcome.Failed, null, decision.Error);
                }
                else if (decision.AlreadyThere)
                {
                    result = new ImportItemResult(item, ImportOutcome.AlreadyThere, decision.Path, null);
                }
                else
                {
                    result = await _CopyAsync(item, decision.Path!, ct);
                }

                results[index] = result;
                if (result.Outcome == ImportOutcome.Cancelled)
                {
                    continue;
                }

                if (result.Outcome == ImportOutcome.Imported)
                {
                    _history.Add(new ImportRecord(
                        _FileName(item.Source.Entry.Path), item.Source.Entry.Length, _TakenUtc(item.Source), result.TargetPath!));
                    importedSinceFlush++;
                    if (importedSinceFlush == _FlushEvery)
                    {
                        _history.Flush();
                        importedSinceFlush = 0;
                    }
                }

                doneFiles++;
                doneBytes += item.Source.Entry.Length;
                progress?.Report(new ImportProgress(doneFiles, totalFiles, doneBytes, totalBytes));
            }
        }
    }

    /// <summary>
    /// Compares an unselected, already imported item with its copy at the target, by size and then SHA-256.
    /// </summary>
    /// <param name="item">The already imported item.</param>
    /// <param name="ct">Cancels the comparison.</param>
    /// <returns>
    /// <see langword="true"/> when the copy at the target has the same content as the source; <see langword="false"/>
    /// when it differs, cannot be read or the run is cancelled.
    /// </returns>
    private async Task<bool> _VerifyAlreadyImportedAsync(ImportItem item, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return false;
        }

        try
        {
            byte[] targetHash;
            using (var target = _readOnlyFiles.OpenRead(item.TargetPath!))
            {
                if (target.CanSeek && target.Length != item.Source.Entry.Length)
                {
                    return false;
                }

                targetHash = await SHA256.HashDataAsync(target, ct);
            }

            byte[] sourceHash;
            using (var source = _readOnlyFiles.OpenRead(item.Source.Entry.Path))
            {
                sourceHash = await SHA256.HashDataAsync(source, ct);
            }

            return targetHash.AsSpan().SequenceEqual(sourceHash);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // An unreadable or interrupted comparison proves nothing, so the item simply stays not selected.
            return false;
        }
    }

    /// <summary>
    /// Splits the selected items into pairs: same source folder and same name without extension, ignoring case.
    /// </summary>
    /// <param name="items">All items of the plan.</param>
    /// <param name="selected">The indexes of the selected items, in plan order.</param>
    /// <returns>The groups of item indexes, in the order their first member appears in the plan.</returns>
    private static List<List<int>> _Groups(IReadOnlyList<ImportItem> items, List<int> selected)
    {
        var groups = new List<List<int>>();
        var byKey = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var index in selected)
        {
            var path = items[index].Source.Entry.Path;
            var separator = path.LastIndexOfAny(['/', '\\']);
            var folder = path[..(separator + 1)].Replace('\\', '/');
            var key = folder + _Stem(path[(separator + 1)..]);
            if (!byKey.TryGetValue(key, out var group))
            {
                group = new List<int>();
                byKey[key] = group;
                groups.Add(group);
            }

            group.Add(index);
        }

        return groups;
    }

    /// <summary>
    /// Finds the smallest <c>n</c> at which every file of a group is either missing at the target or already there
    /// with the same content.
    /// </summary>
    /// <param name="items">All items of the plan.</param>
    /// <param name="group">The indexes of the items in the group.</param>
    /// <param name="ct">Cancels the search.</param>
    /// <returns>The decision for each item index of the group.</returns>
    private async Task<Dictionary<int, _Decision>> _ChooseNumberAsync(
        IReadOnlyList<ImportItem> items, List<int> group, CancellationToken ct)
    {
        var sourceHashes = new Dictionary<int, byte[]>();
        try
        {
            for (var n = 0; n <= _MaxNumber; n++)
            {
                var decisions = new Dictionary<int, _Decision>();
                var usable = true;
                foreach (var index in group)
                {
                    var item = items[index];
                    var candidate = _NameAt(item.TargetPath!, n);
                    if (!_readOnlyFiles.FileExists(candidate))
                    {
                        decisions[index] = new _Decision(candidate, AlreadyThere: false, Error: null);
                        continue;
                    }

                    if (!await _SameContentAsync(item, candidate, sourceHashes, index, ct))
                    {
                        usable = false;
                        break;
                    }

                    decisions[index] = new _Decision(candidate, AlreadyThere: true, Error: null);
                }

                if (usable)
                {
                    return decisions;
                }
            }

            return _AllFailed(group, $"No free name up to _{_MaxNumber}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return _AllFailed(group, ex.Message);
        }
    }

    /// <summary>
    /// Marks every item of a group as failed with the same reason.
    /// </summary>
    /// <param name="group">The indexes of the items in the group.</param>
    /// <param name="error">The reason of the failure.</param>
    /// <returns>A failed decision for each item index.</returns>
    private static Dictionary<int, _Decision> _AllFailed(List<int> group, string error) =>
        group.ToDictionary(index => index, _ => new _Decision(null, AlreadyThere: false, Error: error));

    /// <summary>
    /// Checks whether an existing target file has the same content as the source, comparing the size first.
    /// </summary>
    /// <param name="item">The item whose source is compared.</param>
    /// <param name="existingPath">The existing file at the target.</param>
    /// <param name="sourceHashes">The SHA-256 of sources already read, by item index.</param>
    /// <param name="index">The index of the item.</param>
    /// <param name="ct">Cancels the comparison.</param>
    /// <returns><see langword="true"/> when both files have the same size and SHA-256.</returns>
    private async Task<bool> _SameContentAsync(
        ImportItem item, string existingPath, Dictionary<int, byte[]> sourceHashes, int index, CancellationToken ct)
    {
        byte[] existingHash;
        using (var existing = _readOnlyFiles.OpenRead(existingPath))
        {
            if (existing.CanSeek && existing.Length != item.Source.Entry.Length)
            {
                return false;
            }

            existingHash = await SHA256.HashDataAsync(existing, ct);
        }

        if (!sourceHashes.TryGetValue(index, out var sourceHash))
        {
            using var source = _readOnlyFiles.OpenRead(item.Source.Entry.Path);
            sourceHash = await SHA256.HashDataAsync(source, ct);
            sourceHashes[index] = sourceHash;
        }

        return existingHash.AsSpan().SequenceEqual(sourceHash);
    }

    /// <summary>
    /// Copies one file through a part file, checks the copy and gives it its final name; retries once on a mismatch.
    /// </summary>
    /// <param name="item">The item to copy.</param>
    /// <param name="targetPath">The free target path chosen for the item.</param>
    /// <param name="ct">Cancels the copy.</param>
    /// <returns>
    /// An <see cref="ImportOutcome.Imported"/>, <see cref="ImportOutcome.Failed"/> or
    /// <see cref="ImportOutcome.Cancelled"/> result; the part file is removed whenever the copy does not finish.
    /// </returns>
    private async Task<ImportItemResult> _CopyAsync(ImportItem item, string targetPath, CancellationToken ct)
    {
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (await _CopyOnceAsync(item.Source.Entry.Path, targetPath, ct))
                {
                    ct.ThrowIfCancellationRequested();
                    _newFiles.CommitPart(targetPath, item.Source.Entry.LastWriteTimeUtc);
                    return new ImportItemResult(item, ImportOutcome.Imported, targetPath, null);
                }

                _newFiles.DiscardPart(targetPath);
            }

            return new ImportItemResult(
                item, ImportOutcome.Failed, null, "The copy read back from the target does not match the source.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _TryDiscard(targetPath);
            return new ImportItemResult(item, ImportOutcome.Failed, null, ex.Message);
        }
        catch (OperationCanceledException)
        {
            _TryDiscard(targetPath);
            return new ImportItemResult(item, ImportOutcome.Cancelled, null, null);
        }
    }

    /// <summary>
    /// Writes the source into a fresh part file while hashing it, then reads the part file back and hashes it again.
    /// </summary>
    /// <param name="sourcePath">The path of the source file.</param>
    /// <param name="targetPath">The final target path.</param>
    /// <param name="ct">Cancels the copy.</param>
    /// <returns><see langword="true"/> when the part file has the same SHA-256 as the source.</returns>
    private async Task<bool> _CopyOnceAsync(string sourcePath, string targetPath, CancellationToken ct)
    {
        // A part file left by an earlier crash would make CreatePart fail.
        _newFiles.DiscardPart(targetPath);

        byte[] sourceHash;
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            using (var part = _newFiles.CreatePart(targetPath))
            using (var source = _readOnlyFiles.OpenRead(sourcePath))
            {
                var buffer = new byte[_BufferSize];
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    // Some streams ignore the token, so check it after every block as well.
                    ct.ThrowIfCancellationRequested();
                    hash.AppendData(buffer, 0, read);
                    await part.WriteAsync(buffer.AsMemory(0, read), ct);
                }

                await part.FlushAsync(ct);
            }

            sourceHash = hash.GetHashAndReset();
        }

        byte[] copyHash;
        using (var copy = _readOnlyFiles.OpenRead(targetPath + _PartSuffix))
        {
            copyHash = await SHA256.HashDataAsync(copy, ct);
        }

        return copyHash.AsSpan().SequenceEqual(sourceHash);
    }

    /// <summary>
    /// Removes a part file after an error without hiding the original error.
    /// </summary>
    /// <param name="targetPath">The final target path whose part file is removed.</param>
    private void _TryDiscard(string targetPath)
    {
        try
        {
            _newFiles.DiscardPart(targetPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The original failure is what the user needs to see; a leftover part file is cleaned up next time.
        }
    }

    /// <summary>
    /// Builds the <c>n</c>-th candidate name of a target path by inserting <c>_n</c> before the extension.
    /// </summary>
    /// <param name="path">The planned target path.</param>
    /// <param name="n">The number to insert; 0 keeps the path as is.</param>
    /// <returns>The candidate path.</returns>
    private static string _NameAt(string path, int n)
    {
        if (n == 0)
        {
            return path;
        }

        var separator = path.LastIndexOfAny(['/', '\\']);
        var dot = path.LastIndexOf('.');
        var suffix = "_" + n.ToString(CultureInfo.InvariantCulture);
        return dot > separator + 1 ? path[..dot] + suffix + path[dot..] : path + suffix;
    }

    /// <summary>
    /// Gets a file name without its extension.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The text before the last dot, or the whole name when there is no extension.</returns>
    private static string _Stem(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot > 0 ? fileName[..dot] : fileName;
    }

    /// <summary>
    /// Gets the file name part of a path, accepting both <c>/</c> and <c>\</c> as separators.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The text after the last separator, or the whole path when there is none.</returns>
    private static string _FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>
    /// Works out the taken time of a file in UTC, the same way the import planner does for the history.
    /// </summary>
    /// <param name="file">The source file.</param>
    /// <returns>The taken time in UTC, or the file date when the photo has no taken time.</returns>
    private DateTime _TakenUtc(SourceFile file)
    {
        if (file.Metadata.TakenAt is not { } takenAt)
        {
            return DateTime.SpecifyKind(file.Entry.LastWriteTimeUtc, DateTimeKind.Utc);
        }

        var zone = _timeProvider.LocalTimeZone;
        // EXIF times carry no zone; treat them as the computer's local time.
        var local = DateTime.SpecifyKind(takenAt, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
        {
            // Daylight-saving gaps and overlaps have no single answer, so fall back to the standard offset.
            return DateTime.SpecifyKind(local - zone.BaseUtcOffset, DateTimeKind.Utc);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    /// <summary>
    /// What to do with one file of a group once its number is chosen.
    /// </summary>
    /// <param name="Path">The target path at the chosen number, or <see langword="null"/> on failure.</param>
    /// <param name="AlreadyThere">Whether an identical file already exists at <paramref name="Path"/>.</param>
    /// <param name="Error">The reason no number could be chosen, or <see langword="null"/>.</param>
    private sealed record _Decision(string? Path, bool AlreadyThere, string? Error);
}
