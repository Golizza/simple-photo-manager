using SimplePhotoManager.SharedKernel;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Applies the memory card definition: a removable drive that has a DCIM folder at its root. Only reads.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class CardDrives
{
    private const string _CardFolder = "DCIM";

    /// <summary>
    /// Lists the memory cards that are inserted now. Drives that are not ready or cannot be read are skipped.
    /// </summary>
    /// <returns>The cards, ordered by root path.</returns>
    public static IReadOnlyList<RemovableVolume> List()
    {
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var cards = new List<RemovableVolume>();
        foreach (var drive in drives)
        {
            if (IsCard(drive))
            {
                cards.Add(new RemovableVolume(drive.Name, _ReadLabel(drive)));
            }
        }

        cards.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.RootPath, right.RootPath));
        return cards;
    }

    /// <summary>
    /// Checks whether a drive is a memory card. Errors while reading the drive count as "not a card".
    /// </summary>
    /// <param name="drive">The drive to check.</param>
    /// <returns><see langword="true"/> when the drive is removable, ready and has a DCIM folder at its root.</returns>
    public static bool IsCard(DriveInfo drive)
    {
        try
        {
            return drive.DriveType == DriveType.Removable
                && drive.IsReady
                && Directory.Exists(Path.Combine(drive.RootDirectory.FullName, _CardFolder));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the volume label of a drive.
    /// </summary>
    /// <param name="drive">The drive to read.</param>
    /// <returns>The label, or an empty string when the drive has none or it cannot be read.</returns>
    private static string _ReadLabel(DriveInfo drive)
    {
        try
        {
            return drive.VolumeLabel ?? string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
