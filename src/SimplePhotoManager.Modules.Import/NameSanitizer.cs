namespace SimplePhotoManager.Modules.Import;

public static class NameSanitizer
{
    private static readonly char[] _forbidden = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    private static readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static string Clean(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(_forbidden, chars[i]) >= 0)
            {
                chars[i] = '-';
            }
        }

        var result = new string(chars).TrimEnd(' ', '.');

        return _reserved.Contains(result) ? result + "_" : result;
    }
}
