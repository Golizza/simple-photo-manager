using System.Text;
using System.Text.Json;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Keeps the list of photo folders in <c>photo-folders.json</c>.
/// </summary>
/// <remarks>
/// The file is read the first time the list is used. Changes are written at most once every two seconds, and once
/// more when the object is disposed, which happens when the app closes.
/// </remarks>
internal sealed class PhotoDataIndex : IPhotoDataIndex, IDisposable
{
    private const string _FileName = "photo-folders.json";
    private const string _TempSuffix = ".tmp";
    private const int _Version = 1;
    private static readonly TimeSpan _SaveDelay = TimeSpan.FromSeconds(2);
    private static readonly UTF8Encoding _Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly object _gate = new();
    private readonly IAppPaths _paths;
    private readonly List<string> _folders = [];
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private Timer? _timer;
    private bool _loaded;
    private bool _dirty;
    private bool _disposed;

    /// <summary>
    /// Creates the list over the data directory of the app.
    /// </summary>
    /// <param name="paths">Tells where the data directory is.</param>
    public PhotoDataIndex(IAppPaths paths)
    {
        _paths = paths;
    }

    /// <inheritdoc/>
    public void Remember(string photoFolder)
    {
        var folder = _Normalize(photoFolder);
        if (folder.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            _EnsureLoaded();
            if (_known.Add(folder))
            {
                _folders.Add(folder);
                _MarkDirty();
            }
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Folders()
    {
        lock (_gate)
        {
            _EnsureLoaded();
            return _folders.ToArray();
        }
    }

    /// <inheritdoc/>
    public void Forget(string photoFolder)
    {
        var folder = _Normalize(photoFolder);
        lock (_gate)
        {
            _EnsureLoaded();
            if (_known.Remove(folder))
            {
                _folders.RemoveAll(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
                _MarkDirty();
            }
        }
    }

    /// <summary>
    /// Writes the changes not written yet and stops the delayed writing.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            _SaveIfDirty();
        }
    }

    /// <summary>
    /// Makes a path full and drops a trailing separator, so the same folder is always written the same way.
    /// </summary>
    /// <param name="photoFolder">The path given by the caller.</param>
    /// <returns>The full path, or an empty string when the path cannot be used.</returns>
    private static string _Normalize(string photoFolder)
    {
        if (string.IsNullOrWhiteSpace(photoFolder))
        {
            return string.Empty;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(photoFolder));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException
                                       or System.Security.SecurityException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Reads <c>photo-folders.json</c> the first time it is needed; a missing or damaged file gives an empty list.
    /// </summary>
    private void _EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        try
        {
            var path = _FilePath();
            if (!File.Exists(path))
            {
                return;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path, _Utf8NoBom));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("folders", out var folders)
                || folders.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var element in folders.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.String
                    && _Normalize(element.GetString() ?? string.Empty) is { Length: > 0 } folder
                    && _known.Add(folder))
                {
                    _folders.Add(folder);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                       or ArgumentException or System.Security.SecurityException)
        {
            // A list that cannot be read starts empty; folders come back as the app writes or reads them again.
        }
    }

    /// <summary>
    /// Notes that the list changed and schedules a write in two seconds unless one is already scheduled.
    /// </summary>
    private void _MarkDirty()
    {
        _dirty = true;
        if (_disposed)
        {
            // Changes after disposal are written at once, so none is lost.
            _SaveIfDirty();
            return;
        }

        _timer ??= new Timer(_OnTimer, null, _SaveDelay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Writes the list when the delay of the scheduled write ends.
    /// </summary>
    /// <param name="state">Unused.</param>
    private void _OnTimer(object? state)
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            if (!_disposed)
            {
                _SaveIfDirty();
            }
        }
    }

    /// <summary>
    /// Writes the list to <c>photo-folders.json</c> through a temporary file when it changed since the last write.
    /// </summary>
    private void _SaveIfDirty()
    {
        if (!_dirty)
        {
            return;
        }

        var path = _FilePath();
        var temp = path + _TempSuffix;
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("version", _Version);
                    writer.WriteStartArray("folders");
                    foreach (var folder in _folders)
                    {
                        writer.WriteStringValue(folder);
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                // Push the bytes to the disk before the move, so a power loss cannot leave an empty list.
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
            _dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException or System.Security.SecurityException)
        {
            // Kept dirty: the next change or the closing of the app tries again.
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Nothing more can be done about a leftover temporary file.
            }
        }
    }

    /// <summary>
    /// Builds the full path of <c>photo-folders.json</c>.
    /// </summary>
    /// <returns>The path inside the data directory.</returns>
    private string _FilePath() => Path.Combine(_paths.DataDirectory, _FileName);
}
