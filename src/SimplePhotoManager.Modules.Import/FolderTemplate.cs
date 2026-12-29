using System.Text;

namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// A folder template: up to <see cref="MaxLevels"/> folder levels, each made of fields and typed text.
/// </summary>
public sealed record FolderTemplate
{
    /// <summary>
    /// The largest number of folder levels a template may have.
    /// </summary>
    public const int MaxLevels = 5;

    /// <summary>
    /// The largest number of templates kept in the settings.
    /// </summary>
    public const int MaxSaved = 10;

    /// <summary>
    /// The field codes read and written in template text; the same in every language of the app.
    /// </summary>
    private static readonly (TemplateTokenKind Kind, string Name)[] _tokenNames =
    [
        (TemplateTokenKind.Camera, "camera"),
        (TemplateTokenKind.Make, "make"),
        (TemplateTokenKind.Year, "year"),
        (TemplateTokenKind.Month, "month"),
        (TemplateTokenKind.Day, "day"),
        (TemplateTokenKind.Kind, "type"),
        (TemplateTokenKind.Event, "event"),
    ];

    /// <summary>
    /// The Vietnamese field codes of earlier versions; only read so saved templates keep working, never written.
    /// </summary>
    private static readonly (TemplateTokenKind Kind, string Name)[] _legacyNames =
    [
        (TemplateTokenKind.Camera, "máy"),
        (TemplateTokenKind.Make, "hãng"),
        (TemplateTokenKind.Year, "năm"),
        (TemplateTokenKind.Month, "tháng"),
        (TemplateTokenKind.Day, "ngày"),
        (TemplateTokenKind.Kind, "loại"),
        (TemplateTokenKind.Event, "sự kiện"),
    ];

    /// <summary>
    /// Gets the template used when the user has not saved any: camera, then year, then year-month-day.
    /// </summary>
    public static FolderTemplate Default { get; } = new()
    {
        Levels =
        [
            [new TemplateToken(TemplateTokenKind.Camera)],
            [new TemplateToken(TemplateTokenKind.Year)],
            [
                new TemplateToken(TemplateTokenKind.Year),
                new TemplateToken(TemplateTokenKind.Text, "-"),
                new TemplateToken(TemplateTokenKind.Month),
                new TemplateToken(TemplateTokenKind.Text, "-"),
                new TemplateToken(TemplateTokenKind.Day),
            ],
        ],
    };

    /// <summary>
    /// Gets the folder levels, from the outermost folder inwards, each as a list of fields and text.
    /// </summary>
    public required IReadOnlyList<IReadOnlyList<TemplateToken>> Levels { get; init; }

    /// <summary>
    /// Reads a template written as text, such as <c>{camera}/{year}/{year}-{month}-{day}</c>.
    /// </summary>
    /// <remarks>
    /// The codes of earlier versions (<c>{máy}</c>, <c>{năm}</c>…) are read too. Unknown codes are kept as typed text.
    /// </remarks>
    /// <param name="text">The template text, levels separated by <c>/</c>.</param>
    /// <param name="template">The template read, or <see langword="null"/> when the text is not valid.</param>
    /// <returns>
    /// <see langword="true"/> when the text has at most <see cref="MaxLevels"/> levels and every brace is closed.
    /// </returns>
    public static bool TryParse(string text, out FolderTemplate? template)
    {
        template = null;

        var parts = text.Split('/');
        if (parts.Length > MaxLevels)
        {
            return false;
        }

        var levels = new List<IReadOnlyList<TemplateToken>>(parts.Length);
        foreach (var part in parts)
        {
            var level = _ParseLevel(part);
            if (level is null)
            {
                return false;
            }

            levels.Add(level);
        }

        template = new FolderTemplate { Levels = levels };
        return true;
    }

    /// <summary>
    /// Writes the template as text with the English field codes, the form <see cref="TryParse"/> reads.
    /// </summary>
    /// <returns>The template text, levels separated by <c>/</c>.</returns>
    public string Format()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < Levels.Count; i++)
        {
            if (i > 0)
            {
                sb.Append('/');
            }

            foreach (var token in Levels[i])
            {
                if (token.Kind == TemplateTokenKind.Text)
                {
                    sb.Append(token.Text);
                }
                else
                {
                    sb.Append('{').Append(_NameOf(token.Kind)).Append('}');
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Reads one folder level of the template text.
    /// </summary>
    /// <param name="part">The text of the level, without <c>/</c>.</param>
    /// <returns>The fields and text of the level, or <see langword="null"/> when a brace is not closed.</returns>
    private static List<TemplateToken>? _ParseLevel(string part)
    {
        var tokens = new List<TemplateToken>();
        var text = new StringBuilder();
        var i = 0;
        while (i < part.Length)
        {
            if (part[i] != '{')
            {
                text.Append(part[i]);
                i++;
                continue;
            }

            var close = part.IndexOf('}', i + 1);
            if (close < 0)
            {
                return null;
            }

            var raw = part.Substring(i, close - i + 1);
            var kind = _KindOf(raw[1..^1]);
            if (kind is null)
            {
                // Unknown code: keep it as typed text so Format writes it back unchanged.
                text.Append(raw);
            }
            else
            {
                _FlushText(tokens, text);
                tokens.Add(new TemplateToken(kind.Value));
            }

            i = close + 1;
        }

        _FlushText(tokens, text);
        return tokens;
    }

    /// <summary>
    /// Adds the typed text gathered so far as one text token, then clears it.
    /// </summary>
    /// <param name="tokens">The tokens of the level being read.</param>
    /// <param name="text">The typed text gathered since the last field.</param>
    private static void _FlushText(List<TemplateToken> tokens, StringBuilder text)
    {
        if (text.Length > 0)
        {
            tokens.Add(new TemplateToken(TemplateTokenKind.Text, text.ToString()));
            text.Clear();
        }
    }

    /// <summary>
    /// Finds the field a code names, first among the English codes, then among the codes of earlier versions.
    /// </summary>
    /// <param name="name">The code without braces.</param>
    /// <returns>The field, or <see langword="null"/> when the code matches neither list exactly.</returns>
    private static TemplateTokenKind? _KindOf(string name)
    {
        var normalized = name.Normalize(NormalizationForm.FormC);
        return _Find(_tokenNames, normalized) ?? _Find(_legacyNames, normalized);
    }

    /// <summary>
    /// Looks up a code in one list of field codes, comparing character by character.
    /// </summary>
    /// <param name="names">The list of field codes.</param>
    /// <param name="name">The code without braces, in Unicode form C.</param>
    /// <returns>The field, or <see langword="null"/> when the list has no such code.</returns>
    private static TemplateTokenKind? _Find((TemplateTokenKind Kind, string Name)[] names, string name)
    {
        foreach (var (kind, tokenName) in names)
        {
            if (string.Equals(tokenName, name, StringComparison.Ordinal))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the English code written for a field.
    /// </summary>
    /// <param name="kind">A field that is not text.</param>
    /// <returns>The code without braces, or an empty string for text.</returns>
    private static string _NameOf(TemplateTokenKind kind)
    {
        foreach (var (k, name) in _tokenNames)
        {
            if (k == kind)
            {
                return name;
            }
        }

        return "";
    }
}
