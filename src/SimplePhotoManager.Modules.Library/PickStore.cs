using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Library;

/// <inheritdoc/>
/// <remarks>
/// The picks of a folder live in <c>&lt;folder&gt;/.photo/picks.json</c>. Every call reads the file again, so moving
/// the folder or restarting the app keeps the marks, and no state is cached between folders.
/// </remarks>
internal sealed class PickStore : IPickStore
{
    private const string _PhotoFolderName = ".photo";
    private const string _FileName = "picks.json";
    private const int _Version = 1;

    private readonly IAppDataFiles _files;
    private readonly ICardGuard _cardGuard;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the store of "Pick" marks.
    /// </summary>
    /// <param name="files">The access to the data files next to the photos.</param>
    /// <param name="cardGuard">The guard that tells whether a folder is on a memory card.</param>
    /// <param name="clock">The clock that stamps the backup of a broken file.</param>
    public PickStore(IAppDataFiles files, ICardGuard cardGuard, TimeProvider clock)
    {
        _files = files;
        _cardGuard = cardGuard;
        _clock = clock;
    }

    /// <summary>
    /// The state of a picks file as read from disk.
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
    public bool CanWrite(string directory)
    {
        if (_cardGuard.IsOnCard(directory) || !_files.CanWrite(directory))
        {
            return false;
        }

        return _Read(_PicksPath(directory)).State != _FileState.Newer;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A missing, broken or unreadable file gives an empty set. A file of a newer version gives its names when they
    /// can still be read.
    /// </remarks>
    public IReadOnlySet<string> Load(string directory)
    {
        try
        {
            return _Read(_PicksPath(directory)).Picked;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return _NewSet();
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Nothing is written when the mark does not change. When the file is broken, its old content is first copied to
    /// <c>picks.json.hong-&lt;yyyyMMddTHHmmssZ&gt;</c> so nothing is lost.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when <paramref name="fileName"/> is <see langword="null"/> or empty.</exception>
    public void Set(string directory, string fileName, bool picked)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        if (_cardGuard.IsOnCard(directory) || !_files.CanWrite(directory))
        {
            throw new IOException($"Picks cannot be written in this folder: {directory}");
        }

        var path = _PicksPath(directory);
        var current = _Read(path);
        if (current.State == _FileState.Newer)
        {
            throw new IOException($"Picks were written by a newer version of the app: {path}");
        }

        var names = new HashSet<string>(current.Picked, StringComparer.OrdinalIgnoreCase);
        var changed = picked ? names.Add(fileName) : names.Remove(fileName);
        if (!changed)
        {
            return;
        }

        if (current.State == _FileState.Broken && current.Text is not null)
        {
            var stamp = _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            _files.WriteText(path + ".hong-" + stamp, current.Text);
        }

        _files.WriteText(path, _Serialize(names));
    }

    /// <summary>
    /// Builds the path of the picks file of a folder.
    /// </summary>
    /// <param name="directory">The photo folder.</param>
    /// <returns>The path of <c>.photo/picks.json</c> inside <paramref name="directory"/>.</returns>
    private static string _PicksPath(string directory) => Path.Combine(directory, _PhotoFolderName, _FileName);

    /// <summary>
    /// Creates an empty set of file names that ignores case.
    /// </summary>
    /// <returns>The empty set.</returns>
    private static HashSet<string> _NewSet() => new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads and classifies the picks file.
    /// </summary>
    /// <param name="path">The path of the picks file.</param>
    /// <returns>The state of the file, its picked names and its raw text.</returns>
    private _ReadResult _Read(string path)
    {
        var text = _files.ReadText(path);
        if (text is null)
        {
            return new _ReadResult(_FileState.Missing, _NewSet(), null);
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var version = root.GetProperty("version").GetInt32();
            if (version > _Version)
            {
                // A newer app may have changed the format, so its names are read only on a best-effort basis.
                return new _ReadResult(_FileState.Newer, _TryNames(root), text);
            }

            if (version != _Version)
            {
                return new _ReadResult(_FileState.Broken, _NewSet(), text);
            }

            return new _ReadResult(_FileState.Valid, _Names(root), text);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException
                                          or KeyNotFoundException)
        {
            return new _ReadResult(_FileState.Broken, _NewSet(), text);
        }
    }

    /// <summary>
    /// Reads the <c>picked</c> array of the file.
    /// </summary>
    /// <param name="root">The root JSON element.</param>
    /// <returns>The picked file names.</returns>
    /// <exception cref="KeyNotFoundException">Thrown when the array is missing.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a value has the wrong JSON type.</exception>
    /// <exception cref="FormatException">Thrown when a name is <see langword="null"/> or empty.</exception>
    private static HashSet<string> _Names(JsonElement root)
    {
        var names = _NewSet();
        foreach (var item in root.GetProperty("picked").EnumerateArray())
        {
            var name = item.GetString();
            if (string.IsNullOrEmpty(name))
            {
                throw new FormatException("A picked name is empty.");
            }

            names.Add(name);
        }

        return names;
    }

    /// <summary>
    /// Reads the <c>picked</c> array of a file of a newer version, giving an empty set when it cannot be read.
    /// </summary>
    /// <param name="root">The root JSON element.</param>
    /// <returns>The picked file names, or an empty set.</returns>
    private static HashSet<string> _TryNames(JsonElement root)
    {
        try
        {
            return _Names(root);
        }
        catch (Exception error) when (error is FormatException or InvalidOperationException or KeyNotFoundException)
        {
            return _NewSet();
        }
    }

    /// <summary>
    /// Writes the picked names as the JSON content of the picks file.
    /// </summary>
    /// <param name="names">The picked file names.</param>
    /// <returns>The indented JSON text.</returns>
    private static string _Serialize(IEnumerable<string> names)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            // Keep Vietnamese file names readable; the file is never embedded in HTML.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", _Version);
            writer.WriteStartArray("picked");
            // A stable order keeps the file diff-friendly when it is synced or backed up.
            foreach (var name in names.Order(StringComparer.OrdinalIgnoreCase))
            {
                writer.WriteStringValue(name);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// The result of reading a picks file.
    /// </summary>
    /// <param name="State">The state of the file.</param>
    /// <param name="Picked">The picked file names that could be read.</param>
    /// <param name="Text">The raw text of the file, or <see langword="null"/> when it does not exist.</param>
    private sealed record _ReadResult(_FileState State, HashSet<string> Picked, string? Text);
}
