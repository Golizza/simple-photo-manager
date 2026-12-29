using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Editing;

/// <inheritdoc/>
/// <remarks>
/// The edit of a photo lives in <c>&lt;folder&gt;/.photo/edits/&lt;photo file name&gt;.json</c> and is read and
/// written only through <see cref="IAppDataFiles"/>, so the photo file itself is never opened. Every call reads the
/// file again, so moving the folder or restarting the app keeps the edit.
/// </remarks>
internal sealed class EditStore : IEditStore
{
    private const string _PhotoFolderName = ".photo";
    private const string _EditsFolderName = "edits";
    private const string _Extension = ".json";
    private const int _Version = 1;

    private readonly IAppDataFiles _files;
    private readonly ICardGuard _cardGuard;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the store of photo edits.
    /// </summary>
    /// <param name="files">The access to the data files next to the photos.</param>
    /// <param name="cardGuard">The guard that tells whether a folder is on a memory card.</param>
    /// <param name="clock">The clock that stamps the backup of a broken file.</param>
    public EditStore(IAppDataFiles files, ICardGuard cardGuard, TimeProvider clock)
    {
        _files = files;
        _cardGuard = cardGuard;
        _clock = clock;
    }

    /// <summary>
    /// The state of an edit file as read from disk.
    /// </summary>
    private enum _FileState
    {
        /// <summary>The file does not exist.</summary>
        Missing,

        /// <summary>The file has the version this app writes.</summary>
        Valid,

        /// <summary>The file is not in the expected format.</summary>
        Broken,

        /// <summary>The file was written by a newer version of the app.</summary>
        Newer,
    }

    /// <inheritdoc/>
    public bool CanWrite(string directory) => !_cardGuard.IsOnCard(directory) && _files.CanWrite(directory);

    /// <inheritdoc/>
    /// <remarks>
    /// A missing, broken or unreadable file gives <see cref="PhotoEdit.Default"/>. Unknown fields are ignored. A file
    /// of a newer version gives the known fields that can still be read.
    /// </remarks>
    public PhotoEdit Load(string photoPath)
    {
        try
        {
            return _Read(_EditPath(photoPath)).Edit;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return PhotoEdit.Default;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// When the file is broken, its old content is first copied to <c>&lt;name&gt;.json.hong-&lt;yyyyMMddTHHmmssZ&gt;</c>
    /// so nothing is lost. The file is replaced in one move, so a failed write keeps the previous edit.
    /// </remarks>
    /// <exception cref="IOException">Thrown when the folder is on a card or cannot be written, when the saved file is
    /// from a newer version of the app, or when writing fails.</exception>
    public void Save(string photoPath, PhotoEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var directory = _PhotoDirectory(photoPath);
        if (!CanWrite(directory))
        {
            throw new IOException($"Edits cannot be written in this folder: {directory}");
        }

        var path = _EditPath(photoPath);
        var current = _Read(path);
        if (current.State == _FileState.Newer)
        {
            throw new IOException($"The edit was written by a newer version of the app: {path}");
        }

        if (current.State == _FileState.Broken && current.Text is not null)
        {
            var stamp = _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            _files.WriteText(path + ".hong-" + stamp, current.Text);
        }

        _files.WriteText(path, _Serialize(edit));
    }

    /// <summary>
    /// Gets the folder that holds a photo.
    /// </summary>
    /// <param name="photoPath">The path of the photo file.</param>
    /// <returns>The full path of the folder.</returns>
    private static string _PhotoDirectory(string photoPath) =>
        Path.GetDirectoryName(Path.GetFullPath(photoPath)) ?? Path.GetFullPath(photoPath);

    /// <summary>
    /// Builds the path of the edit file of a photo.
    /// </summary>
    /// <param name="photoPath">The path of the photo file.</param>
    /// <returns>The path of <c>.photo/edits/&lt;photo file name&gt;.json</c> next to the photo.</returns>
    private static string _EditPath(string photoPath) =>
        Path.Combine(
            _PhotoDirectory(photoPath),
            _PhotoFolderName,
            _EditsFolderName,
            Path.GetFileName(photoPath) + _Extension);

    /// <summary>
    /// Reads and classifies the edit file.
    /// </summary>
    /// <param name="path">The path of the edit file.</param>
    /// <returns>The state of the file, its edit and its raw text.</returns>
    private _ReadResult _Read(string path)
    {
        var text = _files.ReadText(path);
        if (text is null)
        {
            return new _ReadResult(_FileState.Missing, PhotoEdit.Default, null);
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var version = root.GetProperty("version").GetInt32();
            if (version > _Version)
            {
                // A newer app may have changed the format, so its fields are read only on a best-effort basis.
                return new _ReadResult(_FileState.Newer, _ParseEdit(root, strict: false), text);
            }

            if (version != _Version)
            {
                return new _ReadResult(_FileState.Broken, PhotoEdit.Default, text);
            }

            return new _ReadResult(_FileState.Valid, _ParseEdit(root, strict: true), text);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException
                                          or KeyNotFoundException)
        {
            return new _ReadResult(_FileState.Broken, PhotoEdit.Default, text);
        }
    }

    /// <summary>
    /// Reads the known fields of an edit file. Missing fields keep their default values.
    /// </summary>
    /// <param name="root">The root JSON element.</param>
    /// <param name="strict">Whether a known field with a wrong value makes the file broken, instead of being skipped.</param>
    /// <returns>The edit.</returns>
    /// <exception cref="FormatException">Thrown when <paramref name="strict"/> is set and a known field has a wrong value.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the root is not a JSON object.</exception>
    private static PhotoEdit _ParseEdit(JsonElement root, bool strict)
    {
        var reader = new _FieldReader(strict);
        var adjustments = AdjustmentSettings.Default;
        if (reader.Object(root, "adjustments") is { } a)
        {
            adjustments = new AdjustmentSettings
            {
                Exposure = reader.Double(a, "exposure", adjustments.Exposure),
                Contrast = reader.Int(a, "contrast", adjustments.Contrast),
                Highlights = reader.Int(a, "highlights", adjustments.Highlights),
                Shadows = reader.Int(a, "shadows", adjustments.Shadows),
                Warmth = reader.Int(a, "warmth", adjustments.Warmth),
                Tint = reader.Int(a, "tint", adjustments.Tint),
                Saturation = reader.Int(a, "saturation", adjustments.Saturation),
                Fade = reader.Int(a, "fade", adjustments.Fade),
                Vignette = reader.Int(a, "vignette", adjustments.Vignette),
                Grain = reader.Int(a, "grain", adjustments.Grain),
            };
        }

        var geometry = GeometrySettings.Default;
        if (reader.Object(root, "geometry") is { } g)
        {
            var crop = geometry.Crop;
            if (reader.Object(g, "crop") is { } c)
            {
                crop = new NormalizedRect(
                    reader.Double(c, "x", crop.X),
                    reader.Double(c, "y", crop.Y),
                    reader.Double(c, "width", crop.Width),
                    reader.Double(c, "height", crop.Height));
            }

            geometry = new GeometrySettings
            {
                QuarterTurns = reader.Int(g, "quarterTurns", geometry.QuarterTurns),
                StraightenDegrees = reader.Double(g, "straightenDegrees", geometry.StraightenDegrees),
                Aspect = reader.Aspect(g, "aspect", geometry.Aspect),
                AspectFlipped = reader.Bool(g, "aspectFlipped", geometry.AspectFlipped),
                Crop = crop,
            };
        }

        return new PhotoEdit(adjustments, geometry);
    }

    /// <summary>
    /// Writes an edit as the JSON content of the edit file, with camelCase names and enums written by name.
    /// </summary>
    /// <param name="edit">The edit to write.</param>
    /// <returns>The indented JSON text.</returns>
    private static string _Serialize(PhotoEdit edit)
    {
        var a = edit.Adjustments;
        var g = edit.Geometry;
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            // Keep the file readable by hand; it is never embedded in HTML.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", _Version);

            writer.WriteStartObject("adjustments");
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

            writer.WriteStartObject("geometry");
            writer.WriteNumber("quarterTurns", g.QuarterTurns);
            writer.WriteNumber("straightenDegrees", g.StraightenDegrees);
            writer.WriteString("aspect", g.Aspect.ToString());
            writer.WriteBoolean("aspectFlipped", g.AspectFlipped);
            writer.WriteStartObject("crop");
            writer.WriteNumber("x", g.Crop.X);
            writer.WriteNumber("y", g.Crop.Y);
            writer.WriteNumber("width", g.Crop.Width);
            writer.WriteNumber("height", g.Crop.Height);
            writer.WriteEndObject();
            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Reads known fields of a JSON object, either failing on a wrong value or skipping it.
    /// </summary>
    /// <param name="Strict">Whether a known field with a wrong value throws, instead of keeping the fallback.</param>
    private readonly record struct _FieldReader(bool Strict)
    {
        /// <summary>
        /// Reads a nested object.
        /// </summary>
        /// <param name="parent">The object that holds the field.</param>
        /// <param name="name">The field name.</param>
        /// <returns>The nested object, or <see langword="null"/> when it is missing or skipped.</returns>
        /// <exception cref="FormatException">Thrown in strict mode when the field is not an object.</exception>
        public JsonElement? Object(JsonElement parent, string name)
        {
            if (!_TryGet(parent, name, out var value))
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.Object ? value : _Fail<JsonElement?>(name, null);
        }

        /// <summary>
        /// Reads a whole number.
        /// </summary>
        /// <param name="parent">The object that holds the field.</param>
        /// <param name="name">The field name.</param>
        /// <param name="fallback">The value used when the field is missing or skipped.</param>
        /// <returns>The value of the field, or <paramref name="fallback"/>.</returns>
        /// <exception cref="FormatException">Thrown in strict mode when the field is not a whole number.</exception>
        public int Int(JsonElement parent, string name, int fallback)
        {
            if (!_TryGet(parent, name, out var value))
            {
                return fallback;
            }

            return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
                ? number
                : _Fail(name, fallback);
        }

        /// <summary>
        /// Reads a finite number.
        /// </summary>
        /// <param name="parent">The object that holds the field.</param>
        /// <param name="name">The field name.</param>
        /// <param name="fallback">The value used when the field is missing or skipped.</param>
        /// <returns>The value of the field, or <paramref name="fallback"/>.</returns>
        /// <exception cref="FormatException">Thrown in strict mode when the field is not a finite number.</exception>
        public double Double(JsonElement parent, string name, double fallback)
        {
            if (!_TryGet(parent, name, out var value))
            {
                return fallback;
            }

            return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
                                                           && double.IsFinite(number)
                ? number
                : _Fail(name, fallback);
        }

        /// <summary>
        /// Reads a boolean.
        /// </summary>
        /// <param name="parent">The object that holds the field.</param>
        /// <param name="name">The field name.</param>
        /// <param name="fallback">The value used when the field is missing or skipped.</param>
        /// <returns>The value of the field, or <paramref name="fallback"/>.</returns>
        /// <exception cref="FormatException">Thrown in strict mode when the field is not a boolean.</exception>
        public bool Bool(JsonElement parent, string name, bool fallback)
        {
            if (!_TryGet(parent, name, out var value))
            {
                return fallback;
            }

            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => _Fail(name, fallback),
            };
        }

        /// <summary>
        /// Reads a crop aspect written by its name.
        /// </summary>
        /// <param name="parent">The object that holds the field.</param>
        /// <param name="name">The field name.</param>
        /// <param name="fallback">The value used when the field is missing or skipped.</param>
        /// <returns>The value of the field, or <paramref name="fallback"/>.</returns>
        /// <exception cref="FormatException">Thrown in strict mode when the field is not a known aspect name.</exception>
        public CropAspect Aspect(JsonElement parent, string name, CropAspect fallback)
        {
            if (!_TryGet(parent, name, out var value))
            {
                return fallback;
            }

            // Only names are accepted, so a number written by hand cannot slip in as an undefined value.
            return value.ValueKind == JsonValueKind.String
                   && value.GetString() is { } text
                   && !text.Any(char.IsDigit)
                   && Enum.TryParse<CropAspect>(text, ignoreCase: true, out var aspect)
                   && Enum.IsDefined(aspect)
                ? aspect
                : _Fail(name, fallback);
        }

        /// <summary>
        /// Looks up a field of an object.
        /// </summary>
        /// <param name="parent">The object that holds the field.</param>
        /// <param name="name">The field name.</param>
        /// <param name="value">The value of the field, when found.</param>
        /// <returns><see langword="true"/> when the field exists.</returns>
        /// <exception cref="InvalidOperationException">Thrown when <paramref name="parent"/> is not an object.</exception>
        private static bool _TryGet(JsonElement parent, string name, out JsonElement value) =>
            parent.TryGetProperty(name, out value);

        /// <summary>
        /// Handles a known field with a wrong value.
        /// </summary>
        /// <typeparam name="T">The type of the field.</typeparam>
        /// <param name="name">The field name.</param>
        /// <param name="fallback">The value used when the field is skipped.</param>
        /// <returns><paramref name="fallback"/>, when not in strict mode.</returns>
        /// <exception cref="FormatException">Thrown in strict mode.</exception>
        private T _Fail<T>(string name, T fallback) =>
            Strict ? throw new FormatException($"The field \"{name}\" has a wrong value.") : fallback;
    }

    /// <summary>
    /// The result of reading an edit file.
    /// </summary>
    /// <param name="State">The state of the file.</param>
    /// <param name="Edit">The edit that could be read.</param>
    /// <param name="Text">The raw text of the file, or <see langword="null"/> when it does not exist.</param>
    private sealed record _ReadResult(_FileState State, PhotoEdit Edit, string? Text);
}
