namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Tells whether a path is on a memory card, so that nothing is written there.
/// </summary>
public interface ICardGuard
{
    /// <summary>
    /// Checks whether a path is on a removable drive that has a DCIM folder at its root. The path does not need to exist.
    /// </summary>
    /// <param name="path">The path to check.</param>
    /// <returns><see langword="true"/> when the path is on a memory card.</returns>
    bool IsOnCard(string path);
}
