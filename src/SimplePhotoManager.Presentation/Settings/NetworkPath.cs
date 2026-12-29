namespace SimplePhotoManager.Presentation;

/// <summary>
/// Checks and names the shared folders of a NAS kept in <see cref="AppSettings.NetworkLocations"/>, written as
/// <c>\\server\share[\folder…]</c>.
/// </summary>
internal static class NetworkPath
{
    /// <summary>
    /// The characters Windows does not allow in the name of a server, share or folder.
    /// </summary>
    private static readonly char[] _forbidden = ['/', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>
    /// Checks a path typed by the user or read from the settings and writes it the way it is kept.
    /// </summary>
    /// <param name="text">The path; surrounding spaces and trailing backslashes are ignored.</param>
    /// <param name="path">The path without surrounding spaces or trailing backslashes; empty when it is not valid.</param>
    /// <returns><see langword="true"/> when the path has the form <c>\\server\share[\folder…]</c>.</returns>
    public static bool TryNormalize(string? text, out string path)
    {
        path = string.Empty;
        var trimmed = (text ?? string.Empty).Trim().TrimEnd('\\');
        if (trimmed.Length < 5 || !trimmed.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = trimmed[2..].Split('\\');
        if (parts.Length < 2)
        {
            return false;
        }

        foreach (var part in parts)
        {
            // "." and ".." would leave the share; empty parts come from doubled backslashes.
            if (part.Trim().Length == 0 || part is "." or ".." || part.IndexOfAny(_forbidden) >= 0
                || part.Any(char.IsControl))
            {
                return false;
            }
        }

        path = trimmed;
        return true;
    }

    /// <summary>
    /// Keeps the valid paths of a list, written the way they are kept, without the ones met before in another case.
    /// </summary>
    /// <param name="paths">The paths, in order.</param>
    /// <returns>The valid paths that are not repeated, in their first order.</returns>
    public static List<string> Clean(IEnumerable<string?> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var text in paths)
        {
            if (TryNormalize(text, out var path) && seen.Add(path))
            {
                result.Add(path);
            }
        }

        return result;
    }

    /// <summary>
    /// Tells whether two network paths name the same folder, ignoring case and trailing backslashes.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path.</param>
    /// <returns><see langword="true"/> when both name the same folder.</returns>
    public static bool Same(string first, string second) =>
        string.Equals(first.TrimEnd('\\', '/'), second.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells from its text alone whether a path is a UNC path such as <c>\\server\share</c>.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when the path starts with two separators followed by a server name.</returns>
    public static bool LooksLikeUnc(string path) =>
        path.Length > 2
        && path[0] is ('\\' or '/')
        && path[1] is ('\\' or '/')
        && path[2] is not ('\\' or '/' or '?' or '.');

    /// <summary>
    /// Builds the name of a network location shown at the top of the folder tree: its last folder and its server, for
    /// example <c>photos (nas)</c> for <c>\\nas\photos</c>.
    /// </summary>
    /// <param name="path">A valid network path, as kept in the settings.</param>
    /// <returns>The name shown in the tree.</returns>
    public static string DisplayName(string path)
    {
        var parts = path.TrimStart('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? path : parts[^1] + " (" + parts[0] + ")";
    }
}
