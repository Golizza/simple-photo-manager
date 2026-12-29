using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <inheritdoc cref="ISettingsStore"/>
/// <remarks>
/// Reads <c>settings.json</c> in the data directory once, through <see cref="IAppDataFiles"/>. Unknown or badly
/// typed fields are ignored and take their default value. A file that is not JSON is replaced by the defaults; its
/// old content is copied to <c>settings.json.hong-&lt;time&gt;</c> before the next write. A file written by a newer
/// version of the app is only read, never written.
/// </remarks>
internal sealed class SettingsStore : ISettingsStore
{
    private const string _FileName = "settings.json";
    private const int _Version = 1;
    private const int _MinQuality = 60;
    private const int _MaxQuality = 100;

    /// <summary>
    /// The value of <c>viewSort</c> for <see cref="PhotoSort.TakenAt"/>.
    /// </summary>
    private const string _TakenAtSortValue = "takenAt";

    /// <summary>
    /// The value of <c>viewSort</c> for <see cref="PhotoSort.Name"/>.
    /// </summary>
    private const string _NameSortValue = "name";

    /// <summary>
    /// The values of <see cref="AppSettings.Theme"/> that are read from the file; any other value reads as
    /// <see langword="null"/>.
    /// </summary>
    private static readonly string[] _themes = ["default-light", "default-dark", "windows11-light", "windows11-dark"];

    private readonly IAppDataFiles _files;
    private readonly TimeProvider _clock;
    private readonly string _path;
    private string? _brokenContent;
    private bool _readOnly;

    /// <summary>
    /// Creates the store and loads <c>settings.json</c>.
    /// </summary>
    /// <param name="files">The access to the data files of the app.</param>
    /// <param name="paths">The locations of the data of the app.</param>
    /// <param name="clock">The clock used to name the copy of a broken file.</param>
    public SettingsStore(IAppDataFiles files, IAppPaths paths, TimeProvider clock)
    {
        _files = files;
        _clock = clock;
        _path = Path.Combine(paths.DataDirectory, _FileName);
        Current = _Load();
    }

    /// <inheritdoc/>
    public AppSettings Current { get; private set; }

    /// <inheritdoc/>
    public event EventHandler? Changed;

    /// <inheritdoc/>
    /// <remarks>
    /// When the file on disk was written by a newer version of the app, nothing is written and only
    /// <see cref="Current"/> changes, so the newer file is not damaged.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">Thrown when the file cannot be written; <see cref="Current"/> stays as it was.</exception>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!_readOnly)
        {
            if (_brokenContent is not null)
            {
                var stamp = _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
                _files.WriteText(_path + ".hong-" + stamp, _brokenContent);
                _brokenContent = null;
            }

            _files.WriteText(_path, _Serialize(settings));
        }

        Current = settings;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Reads the settings file; a missing or broken file gives the default settings.
    /// </summary>
    /// <returns>The settings to use.</returns>
    private AppSettings _Load()
    {
        var text = _files.ReadText(_path);
        if (text is null)
        {
            return new AppSettings();
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("The settings file is not a JSON object.");
            }

            if (_TryGet(root, "version", JsonValueKind.Number, out var version)
                && version.TryGetInt32(out var number)
                && number > _Version)
            {
                _readOnly = true;
            }

            return _Parse(root);
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            _brokenContent = text;
            return new AppSettings();
        }
    }

    /// <summary>
    /// Builds the settings from the root object of the file, using the default for every missing or wrong field.
    /// </summary>
    /// <param name="root">The root JSON object.</param>
    /// <returns>The settings in the file.</returns>
    private static AppSettings _Parse(JsonElement root)
    {
        var defaults = new AppSettings();

        var templates = new List<FolderTemplate>();
        if (_TryGet(root, "templates", JsonValueKind.Array, out var templateArray))
        {
            foreach (var item in templateArray.EnumerateArray())
            {
                if (templates.Count < FolderTemplate.MaxSaved
                    && item.ValueKind == JsonValueKind.String
                    && FolderTemplate.TryParse(item.GetString() ?? "", out var template)
                    && template is not null)
                {
                    templates.Add(template);
                }
            }
        }

        if (templates.Count == 0)
        {
            templates.Add(FolderTemplate.Default);
        }

        var active = _TryGet(root, "activeTemplate", JsonValueKind.Number, out var activeValue)
                     && activeValue.TryGetInt32(out var index)
                     && index >= 0
                     && index < templates.Count
            ? index
            : 0;

        var aliases = new Dictionary<string, string>();
        if (_TryGet(root, "cameraAliases", JsonValueKind.Object, out var aliasObject))
        {
            foreach (var property in aliasObject.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                {
                    aliases[property.Name] = property.Value.GetString() ?? "";
                }
            }
        }

        return new AppSettings
        {
            TargetRoot = _ReadString(root, "targetRoot"),
            Templates = templates,
            ActiveTemplate = active,
            CameraAliases = aliases,
            Export = _TryGet(root, "export", JsonValueKind.Object, out var export) ? _ParseExport(export) : defaults.Export,
            OpenOnCardInserted = _ReadBool(root, "openOnCardInserted") ?? defaults.OpenOnCardInserted,
            Language = _ReadString(root, "language") ?? defaults.Language,
            LastViewedFolder = _ReadString(root, "lastViewedFolder"),
            Theme = _ReadString(root, "theme") is { } theme && _themes.Contains(theme, StringComparer.Ordinal)
                ? theme
                : null,
            ViewSort = _ReadString(root, "viewSort") switch
            {
                _NameSortValue => PhotoSort.Name,
                _TakenAtSortValue => PhotoSort.TakenAt,
                _ => defaults.ViewSort,
            },
            ViewSortDescending = _ReadBool(root, "viewSortDescending") ?? defaults.ViewSortDescending,
            NetworkLocations = _ParseNetworkLocations(root),
        };
    }

    /// <summary>
    /// Reads the network locations, dropping items that are not text, not of the form <c>\\server\share</c>, or
    /// repeated in another case.
    /// </summary>
    /// <param name="root">The root JSON object.</param>
    /// <returns>The valid network locations, in their order in the file.</returns>
    private static IReadOnlyList<string> _ParseNetworkLocations(JsonElement root)
    {
        if (!_TryGet(root, "networkLocations", JsonValueKind.Array, out var array))
        {
            return [];
        }

        var texts = array.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString());
        var locations = NetworkPath.Clean(texts);

        // The same empty list as the default, so settings without locations still equal the defaults.
        return locations.Count == 0 ? [] : locations;
    }

    /// <summary>
    /// Builds the export choices from their JSON object, using the default for every missing or wrong field.
    /// </summary>
    /// <param name="export">The JSON object of the export choices.</param>
    /// <returns>The export choices.</returns>
    private static ExportOptions _ParseExport(JsonElement export)
    {
        var defaults = new ExportOptions();
        var quality = _TryGet(export, "quality", JsonValueKind.Number, out var qualityValue)
                      && qualityValue.TryGetInt32(out var number)
            ? Math.Clamp(number, _MinQuality, _MaxQuality)
            : defaults.Quality;
        var size = _ReadString(export, "size") is { } sizeName
                   && Enum.TryParse<ExportSize>(sizeName, ignoreCase: false, out var parsed)
                   && Enum.IsDefined(parsed)
            ? parsed
            : defaults.Size;

        return new ExportOptions
        {
            Quality = quality,
            Size = size,
            TargetDirectory = _ReadString(export, "targetDirectory"),
            KeepGps = _ReadBool(export, "keepGps") ?? defaults.KeepGps,
        };
    }

    /// <summary>
    /// Gets a property of a JSON object when it exists and has the expected kind.
    /// </summary>
    /// <param name="parent">The JSON object.</param>
    /// <param name="name">The name of the property.</param>
    /// <param name="kind">The expected kind of value.</param>
    /// <param name="value">The value when found.</param>
    /// <returns><see langword="true"/> when the property exists and has the expected kind.</returns>
    private static bool _TryGet(JsonElement parent, string name, JsonValueKind kind, out JsonElement value) =>
        parent.TryGetProperty(name, out value) && value.ValueKind == kind;

    /// <summary>
    /// Reads a text property.
    /// </summary>
    /// <param name="parent">The JSON object.</param>
    /// <param name="name">The name of the property.</param>
    /// <returns>The text, or <see langword="null"/> when the property is missing, empty or not text.</returns>
    private static string? _ReadString(JsonElement parent, string name) =>
        _TryGet(parent, name, JsonValueKind.String, out var value) && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    /// <summary>
    /// Reads a true/false property.
    /// </summary>
    /// <param name="parent">The JSON object.</param>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value, or <see langword="null"/> when the property is missing or not true/false.</returns>
    private static bool? _ReadBool(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    /// <summary>
    /// Writes the settings as the JSON content of the settings file.
    /// </summary>
    /// <param name="settings">The settings to write.</param>
    /// <returns>The indented JSON text.</returns>
    private static string _Serialize(AppSettings settings)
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
            writer.WriteString("targetRoot", settings.TargetRoot);
            writer.WriteStartArray("templates");
            foreach (var template in settings.Templates.Take(FolderTemplate.MaxSaved))
            {
                writer.WriteStringValue(template.Format());
            }

            writer.WriteEndArray();
            writer.WriteNumber("activeTemplate", settings.ActiveTemplate);
            writer.WriteStartObject("cameraAliases");
            foreach (var (model, name) in settings.CameraAliases)
            {
                writer.WriteString(model, name);
            }

            writer.WriteEndObject();
            writer.WriteStartObject("export");
            writer.WriteNumber("quality", settings.Export.Quality);
            writer.WriteString("size", settings.Export.Size.ToString());
            writer.WriteString("targetDirectory", settings.Export.TargetDirectory);
            writer.WriteBoolean("keepGps", settings.Export.KeepGps);
            writer.WriteEndObject();
            writer.WriteBoolean("openOnCardInserted", settings.OpenOnCardInserted);
            writer.WriteString("language", settings.Language);
            writer.WriteString("lastViewedFolder", settings.LastViewedFolder);
            writer.WriteString("viewSort", settings.ViewSort == PhotoSort.Name ? _NameSortValue : _TakenAtSortValue);
            writer.WriteBoolean("viewSortDescending", settings.ViewSortDescending);
            writer.WriteString("theme", settings.Theme);
            writer.WriteStartArray("networkLocations");
            foreach (var location in settings.NetworkLocations)
            {
                writer.WriteStringValue(location);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
