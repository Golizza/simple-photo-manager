using SimplePhotoManager.SharedKernel;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Tells whether a path is on a memory card by looking at the drive the path belongs to.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsCardGuard : ICardGuard
{
    private const string _DevicePrefix = @"\\?\";

    /// <inheritdoc/>
    /// <remarks>
    /// Only the root of the drive is looked at, so a path that does not exist yet still gets an answer.
    /// Network paths and paths that cannot be parsed are not on a card.
    /// </remarks>
    public bool IsOnCard(string path)
    {
        var root = _DriveRoot(path);
        return root is not null && CardDrives.IsCard(new DriveInfo(root));
    }

    /// <summary>
    /// Finds the drive root of a path.
    /// </summary>
    /// <param name="path">The path, absolute or relative to the current folder.</param>
    /// <returns>The drive root such as <c>E:\</c>, or <see langword="null"/> for network paths and invalid paths.</returns>
    private static string? _DriveRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        // "\\?\E:\x" is a local path in device form; drop the prefix so that the drive letter is found.
        if (path.StartsWith(_DevicePrefix, StringComparison.Ordinal))
        {
            path = path[_DevicePrefix.Length..];
        }

        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            // A drive root is "X:\"; anything else (UNC share, "\\?\UNC\…", empty) is not a local drive.
            return root is { Length: 3 } && char.IsAsciiLetter(root[0]) && root[1] == ':' ? root : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
