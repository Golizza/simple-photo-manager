namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Adds the app to "Open with" and to the default apps of the operating system for every viewable format, for the
/// current user only, so no administrator rights are needed.
/// </summary>
public interface IFileAssociations
{
    /// <summary>
    /// Registers the app in "Open with" and in the list of default apps for every viewable format (REQ §4.2).
    /// Calling it again writes the same entries again.
    /// </summary>
    void Register();

    /// <summary>
    /// Removes everything <see cref="Register"/> wrote and nothing that belongs to another app.
    /// </summary>
    void Unregister();
}
