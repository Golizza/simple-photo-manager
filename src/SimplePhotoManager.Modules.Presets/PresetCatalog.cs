using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// The default implementation of <see cref="IPresetCatalog"/>.
/// </summary>
/// <remarks>
/// User-made presets live in <c>presets.json</c> in <see cref="IAppPaths.DataDirectory"/> and are read once, when the
/// catalog is created, and written after every change only through <see cref="IAppDataFiles"/>. The four built-in
/// presets live in code. A change is kept in memory only after the file has been written, so a failed write leaves
/// both the file and the catalog as they were.
/// </remarks>
internal sealed class PresetCatalog : IPresetCatalog
{
    private const string _FileName = "presets.json";
    private const int _Version = 1;
    private const int _MaxNameLength = 40;

    private static readonly IReadOnlyList<Preset> _BuiltIns =
    [
        new(
            new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000001"),
            "Trong",
            new AdjustmentSettings
            {
                Exposure = 0.20, Contrast = 10, Highlights = -15, Shadows = 20, Warmth = 0,
                Tint = 0, Saturation = 10, Fade = 0, Vignette = 0, Grain = 0,
            },
            true),
        new(
            new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000002"),
            "Chiều ấm",
            new AdjustmentSettings
            {
                Exposure = 0.10, Contrast = 5, Highlights = -20, Shadows = 10, Warmth = 25,
                Tint = 5, Saturation = 5, Fade = 10, Vignette = 10, Grain = 0,
            },
            true),
        new(
            new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000003"),
            "Phai",
            new AdjustmentSettings
            {
                Exposure = 0, Contrast = -15, Highlights = -10, Shadows = 15, Warmth = 5,
                Tint = 0, Saturation = -15, Fade = 35, Vignette = 0, Grain = 15,
            },
            true),
        new(
            new Guid("6b1d3c1e-0f4a-4c5e-9a01-000000000004"),
            "Đen trắng",
            new AdjustmentSettings
            {
                Exposure = 0, Contrast = 20, Highlights = -10, Shadows = 5, Warmth = 0,
                Tint = 0, Saturation = -100, Fade = 0, Vignette = 15, Grain = 20,
            },
            true),
    ];

    private readonly IAppDataFiles _files;
    private readonly TimeProvider _clock;
    private readonly string _path;
    private readonly object _gate = new();
    private List<Preset> _userPresets = new();
    private string? _brokenContent;
    private bool _newerVersion;

    /// <summary>
    /// Creates the catalog and loads <c>presets.json</c> once.
    /// </summary>
    /// <param name="files">The access to the data files of the app.</param>
    /// <param name="paths">The locations of the data of the app.</param>
    /// <param name="clock">The clock that stamps the backup of a broken file.</param>
    public PresetCatalog(IAppDataFiles files, IAppPaths paths, TimeProvider clock)
    {
        _files = files;
        _clock = clock;
        _path = Path.Combine(paths.DataDirectory, _FileName);
        _Load();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Preset> All
    {
        get
        {
            lock (_gate)
            {
                return [.. _BuiltIns, .. _userPresets];
            }
        }
    }

    /// <inheritdoc/>
    public PresetError Create(string name, AdjustmentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            var error = _CheckName(name, null, out var trimmed);
            if (error != PresetError.None)
            {
                return error;
            }

            var next = new List<Preset>(_userPresets) { new(Guid.NewGuid(), trimmed, settings, false) };
            _Commit(next);
            return PresetError.None;
        }
    }

    /// <inheritdoc/>
    public PresetError Rename(Guid id, string name)
    {
        lock (_gate)
        {
            var index = _userPresets.FindIndex(p => p.Id == id);
            if (index < 0)
            {
                return PresetError.NotFound;
            }

            var error = _CheckName(name, id, out var trimmed);
            if (error != PresetError.None)
            {
                return error;
            }

            var next = new List<Preset>(_userPresets);
            next[index] = next[index] with { Name = trimmed };
            _Commit(next);
            return PresetError.None;
        }
    }

    /// <inheritdoc/>
    public PresetError Update(Guid id, AdjustmentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            var index = _userPresets.FindIndex(p => p.Id == id);
            if (index < 0)
            {
                return PresetError.NotFound;
            }

            var next = new List<Preset>(_userPresets);
            next[index] = next[index] with { Settings = settings };
            _Commit(next);
            return PresetError.None;
        }
    }

    /// <inheritdoc/>
    public PresetError Delete(Guid id)
    {
        lock (_gate)
        {
            var index = _userPresets.FindIndex(p => p.Id == id);
            if (index < 0)
            {
                return PresetError.NotFound;
            }

            var next = new List<Preset>(_userPresets);
            next.RemoveAt(index);
            _Commit(next);
            return PresetError.None;
        }
    }

    /// <inheritdoc/>
    /// <remarks>Built-in presets can be exported too. Unknown identifiers are skipped.</remarks>
    public string ExportJson(IReadOnlyList<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var chosen = new HashSet<Guid>(ids);
        return _Serialize(All.Where(p => chosen.Contains(p.Id)));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The text must be a version 1 preset file whose names are 1–40 characters after trimming; otherwise nothing is
    /// added. Slider values are clamped to their ranges.
    /// </remarks>
    public PresetError ImportJson(string json)
    {
        List<_Entry> entries;
        try
        {
            entries = _Parse(json ?? string.Empty, strictVersion: true);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException
                                          or KeyNotFoundException)
        {
            return PresetError.InvalidFile;
        }

        var names = new List<string>(entries.Count);
        foreach (var entry in entries)
        {
            var trimmed = entry.Name.Trim();
            if (trimmed.Length == 0 || trimmed.Length > _MaxNameLength)
            {
                return PresetError.InvalidFile;
            }

            names.Add(trimmed);
        }

        lock (_gate)
        {
            var next = new List<Preset>(_userPresets);
            for (var i = 0; i < entries.Count; i++)
            {
                var taken = _BuiltIns.Concat(next).Select(p => p.Name).ToList();
                next.Add(new Preset(Guid.NewGuid(), _UniqueName(names[i], taken), entries[i].Settings.Normalize(), false));
            }

            _Commit(next);
            return PresetError.None;
        }
    }

    /// <summary>
    /// Compares two preset names without case.
    /// </summary>
    /// <param name="a">The first name.</param>
    /// <param name="b">The second name.</param>
    /// <returns><see langword="true"/> when the names are the same apart from case.</returns>
    private static bool _SameName(string a, string b) =>
        string.Compare(a, b, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase) == 0;

    /// <summary>
    /// Picks a name that no other preset has, by adding " (2)", " (3)" and so on when needed.
    /// </summary>
    /// <param name="name">The wanted name, already trimmed.</param>
    /// <param name="taken">The names already in use.</param>
    /// <returns>The free name, at most 40 characters long.</returns>
    private static string _UniqueName(string name, IReadOnlyList<string> taken)
    {
        if (!taken.Any(t => _SameName(t, name)))
        {
            return name;
        }

        for (var n = 2; ; n++)
        {
            var suffix = $" ({n.ToString(CultureInfo.InvariantCulture)})";
            // The base is shortened so the name with its number still fits the length limit.
            var stem = name.Length + suffix.Length > _MaxNameLength
                ? name[..(_MaxNameLength - suffix.Length)].TrimEnd()
                : name;
            var candidate = stem + suffix;
            if (!taken.Any(t => _SameName(t, candidate)))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Checks a new name against the length and uniqueness rules.
    /// </summary>
    /// <param name="name">The name as typed.</param>
    /// <param name="self">The preset being renamed, which may keep its own name, or <see langword="null"/>.</param>
    /// <param name="trimmed">The name without spaces at both ends.</param>
    /// <returns>The first rule the name breaks, or <see cref="PresetError.None"/>.</returns>
    private PresetError _CheckName(string? name, Guid? self, out string trimmed)
    {
        trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return PresetError.EmptyName;
        }

        if (trimmed.Length > _MaxNameLength)
        {
            return PresetError.NameTooLong;
        }

        var candidate = trimmed;
        var duplicate = _BuiltIns.Concat(_userPresets).Any(p => p.Id != self && _SameName(p.Name, candidate));
        return duplicate ? PresetError.DuplicateName : PresetError.None;
    }

    /// <summary>
    /// Writes a new list of user-made presets and keeps it in memory once the write has succeeded.
    /// </summary>
    /// <param name="next">The new list.</param>
    /// <exception cref="IOException">Thrown when the file was written by a newer version of the app, or when writing
    /// fails.</exception>
    private void _Commit(List<Preset> next)
    {
        if (_newerVersion)
        {
            throw new IOException($"The presets were written by a newer version of the app: {_path}");
        }

        if (_brokenContent is not null)
        {
            var stamp = _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            _files.WriteText(_path + ".hong-" + stamp, _brokenContent);
            _brokenContent = null;
        }

        _files.WriteText(_path, _Serialize(next));
        _userPresets = next;
    }

    /// <summary>
    /// Reads the preset file; a broken file is kept aside in memory and treated as empty.
    /// </summary>
    private void _Load()
    {
        string? text;
        try
        {
            text = _files.ReadText(_path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }

        if (text is null)
        {
            return;
        }

        try
        {
            using (var document = JsonDocument.Parse(text))
            {
                _newerVersion = document.RootElement.GetProperty("version").GetInt32() > _Version;
            }

            _userPresets = _Parse(text, strictVersion: !_newerVersion)
                .Select(e => new Preset(e.Id, e.Name, e.Settings, false))
                .ToList();
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException
                                          or KeyNotFoundException)
        {
            _userPresets = new List<Preset>();
            // A newer file that cannot be read is still never overwritten.
            if (!_newerVersion)
            {
                _brokenContent = text;
            }
        }
    }

    /// <summary>
    /// Turns the content of a preset file into entries. Unknown fields are ignored; missing sliders are zero.
    /// </summary>
    /// <param name="text">The content of the file.</param>
    /// <param name="strictVersion">Whether a version other than the one this app writes is an error.</param>
    /// <returns>The entries in the file.</returns>
    /// <exception cref="JsonException">Thrown when the text is not JSON.</exception>
    /// <exception cref="FormatException">Thrown when the version or a value is not what this app writes.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a value has the wrong JSON type.</exception>
    /// <exception cref="KeyNotFoundException">Thrown when a required property is missing.</exception>
    private static List<_Entry> _Parse(string text, bool strictVersion)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        if (strictVersion && root.GetProperty("version").GetInt32() != _Version)
        {
            throw new FormatException("Unknown version of the preset file.");
        }

        var entries = new List<_Entry>();
        foreach (var item in root.GetProperty("presets").EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idValue) ? idValue.GetGuid() : Guid.NewGuid();
            var name = item.GetProperty("name").GetString() ?? throw new FormatException("name is null.");
            var settings = AdjustmentSettings.Default;
            if (item.TryGetProperty("settings", out var s))
            {
                if (s.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("settings is not an object.");
                }

                settings = new AdjustmentSettings
                {
                    Exposure = _Double(s, "exposure"),
                    Contrast = _Int(s, "contrast"),
                    Highlights = _Int(s, "highlights"),
                    Shadows = _Int(s, "shadows"),
                    Warmth = _Int(s, "warmth"),
                    Tint = _Int(s, "tint"),
                    Saturation = _Int(s, "saturation"),
                    Fade = _Int(s, "fade"),
                    Vignette = _Int(s, "vignette"),
                    Grain = _Int(s, "grain"),
                };
            }

            entries.Add(new _Entry(id, name, settings));
        }

        return entries;
    }

    /// <summary>
    /// Reads an optional whole-number slider.
    /// </summary>
    /// <param name="parent">The settings object.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The value, or 0 when the field is missing.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the field is not a number.</exception>
    /// <exception cref="FormatException">Thrown when the number is not a whole number.</exception>
    private static int _Int(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) ? value.GetInt32() : 0;

    /// <summary>
    /// Reads an optional finite number.
    /// </summary>
    /// <param name="parent">The settings object.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The value, or 0 when the field is missing.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the field is not a number.</exception>
    /// <exception cref="FormatException">Thrown when the number is not finite.</exception>
    private static double _Double(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value))
        {
            return 0;
        }

        var number = value.GetDouble();
        return double.IsFinite(number) ? number : throw new FormatException($"{name} is not finite.");
    }

    /// <summary>
    /// Writes presets as the JSON content of a preset file.
    /// </summary>
    /// <param name="presets">The presets to write.</param>
    /// <returns>The indented JSON text.</returns>
    private static string _Serialize(IEnumerable<Preset> presets)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            // Keep Vietnamese preset names readable; the file is never embedded in HTML.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", _Version);
            writer.WriteStartArray("presets");
            foreach (var preset in presets)
            {
                var a = preset.Settings;
                writer.WriteStartObject();
                writer.WriteString("id", preset.Id);
                writer.WriteString("name", preset.Name);
                writer.WriteStartObject("settings");
                writer.WriteNumber("exposure", a.Exposure);
                writer.WriteNumber("contrast", a.Contrast);
                writer.WriteNumber("highlights", a.Highlights);
                writer.WriteNumber("shadows", a.Shadows);
                writer.WriteNumber("warmth", a.Warmth);
                writer.WriteNumber("tint", a.Tint);
                writer.WriteNumber("saturation", a.Saturation);
                writer.WriteNumber("fade", a.Fade);
                writer.WriteNumber("vignette", a.Vignette);
                writer.WriteNumber("grain", a.Grain);
                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// One preset as read from a preset file.
    /// </summary>
    /// <param name="Id">The identifier written in the file.</param>
    /// <param name="Name">The name written in the file.</param>
    /// <param name="Settings">The adjustments written in the file.</param>
    private sealed record _Entry(Guid Id, string Name, AdjustmentSettings Settings);
}
