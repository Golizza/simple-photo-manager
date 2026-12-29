using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Import;

/// <inheritdoc cref="IImportHistory"/>
internal sealed class ImportHistory : IImportHistory
{
    private const string _FileName = "import-history.json";
    private const int _Version = 1;
    private const string _TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'";

    private readonly IAppDataFiles _files;
    private readonly string _path;
    private readonly TimeProvider _clock = TimeProvider.System;
    private readonly List<ImportRecord> _records = new();
    private string? _brokenContent;
    private bool _dirty;

    /// <summary>
    /// Creates the history and loads <c>import-history.json</c> once.
    /// </summary>
    /// <param name="files">The access to the data files of the app.</param>
    /// <param name="paths">The locations of the data of the app.</param>
    public ImportHistory(IAppDataFiles files, IAppPaths paths)
    {
        _files = files;
        _path = Path.Combine(paths.DataDirectory, _FileName);
        _Load();
    }

    /// <inheritdoc/>
    /// <remarks>The file name is compared without case; the size and the taken time must be equal.</remarks>
    public ImportRecord? Find(string fileName, long length, DateTime takenAt) =>
        _records.Find(record =>
            record.Length == length
            && record.TakenAt == takenAt
            && string.Equals(record.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc/>
    public void Add(ImportRecord record)
    {
        _records.Add(record);
        _dirty = true;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// When the file was broken on load, its old content is first copied to
    /// <c>import-history.json.hong-&lt;yyyyMMddTHHmmssZ&gt;</c> so nothing is lost.
    /// </remarks>
    public void Flush()
    {
        if (!_dirty)
        {
            return;
        }

        if (_brokenContent is not null)
        {
            var stamp = _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            _files.WriteText(_path + ".hong-" + stamp, _brokenContent);
            _brokenContent = null;
        }

        _files.WriteText(_path, _Serialize());
        _dirty = false;
    }

    /// <summary>
    /// Reads the history file; a broken file is kept aside in memory and treated as empty.
    /// </summary>
    private void _Load()
    {
        var text = _files.ReadText(_path);
        if (text is null)
        {
            return;
        }

        try
        {
            _records.AddRange(_Parse(text));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            _records.Clear();
            _brokenContent = text;
        }
    }

    /// <summary>
    /// Turns the content of the history file into records.
    /// </summary>
    /// <param name="text">The content of the file.</param>
    /// <returns>The records in the file.</returns>
    /// <exception cref="JsonException">Thrown when the text is not JSON.</exception>
    /// <exception cref="FormatException">Thrown when the version or a value is not what this app writes.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a value has the wrong JSON type.</exception>
    /// <exception cref="KeyNotFoundException">Thrown when a required property is missing.</exception>
    private static List<ImportRecord> _Parse(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != _Version)
        {
            throw new FormatException("Unknown version of the import history.");
        }

        var records = new List<ImportRecord>();
        foreach (var item in root.GetProperty("records").EnumerateArray())
        {
            var takenAt = DateTime.Parse(
                item.GetProperty("takenAt").GetString() ?? throw new FormatException("takenAt is null."),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            records.Add(new ImportRecord(
                item.GetProperty("fileName").GetString() ?? throw new FormatException("fileName is null."),
                item.GetProperty("length").GetInt64(),
                DateTime.SpecifyKind(takenAt, DateTimeKind.Utc),
                item.GetProperty("targetPath").GetString() ?? throw new FormatException("targetPath is null.")));
        }

        return records;
    }

    /// <summary>
    /// Writes all records as the JSON content of the history file.
    /// </summary>
    /// <returns>The indented JSON text.</returns>
    private string _Serialize()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            // Keep Vietnamese folder names readable; the file is never embedded in HTML.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", _Version);
            writer.WriteStartArray("records");
            foreach (var record in _records)
            {
                writer.WriteStartObject();
                writer.WriteString("fileName", record.FileName);
                writer.WriteNumber("length", record.Length);
                writer.WriteString(
                    "takenAt",
                    DateTime.SpecifyKind(record.TakenAt, DateTimeKind.Utc).ToString(_TimeFormat, CultureInfo.InvariantCulture));
                writer.WriteString("targetPath", record.TargetPath);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
