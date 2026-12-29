using System.Globalization;
using System.Text;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Import;

public static class FolderPathBuilder
{
    public static string Build(FolderTemplate template, TemplateValues values)
    {
        var levels = new List<string>(template.Levels.Count);
        foreach (var level in template.Levels)
        {
            var sb = new StringBuilder();
            foreach (var token in level)
            {
                if (token.Kind == TemplateTokenKind.Text)
                {
                    sb.Append(token.Text);
                }
                else
                {
                    sb.Append(NameSanitizer.Clean(_ValueOf(token.Kind, values)));
                }
            }

            var name = sb.ToString().TrimEnd(' ', '.');
            if (name.Length > 0)
            {
                levels.Add(name);
            }
        }

        return string.Join("/", levels);
    }

    private static string _ValueOf(TemplateTokenKind kind, TemplateValues values) => kind switch
    {
        TemplateTokenKind.Camera => values.Camera,
        TemplateTokenKind.Make => values.Make,
        TemplateTokenKind.Year => values.TakenAt.Year.ToString("D4", CultureInfo.InvariantCulture),
        TemplateTokenKind.Month => values.TakenAt.Month.ToString("D2", CultureInfo.InvariantCulture),
        TemplateTokenKind.Day => values.TakenAt.Day.ToString("D2", CultureInfo.InvariantCulture),
        TemplateTokenKind.Kind => _KindName(values.Kind),
        TemplateTokenKind.Event => values.Event,
        _ => "",
    };

    private static string _KindName(FileKind kind) => kind switch
    {
        FileKind.Jpeg => "JPEG",
        FileKind.Heic => "HEIC",
        FileKind.Raw => "RAW",
        FileKind.Video => "VIDEO",
        _ => "",
    };
}
