namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// Turns the camera model written in a photo into the readable name used for folders.
/// </summary>
public sealed class CameraNames
{
    /// <summary>
    /// The folder name used when a photo does not say which camera took it.
    /// </summary>
    public const string Unknown = "Unknown camera";

    private readonly IReadOnlyDictionary<string, string> _aliases;

    /// <summary>
    /// Creates the resolver with the names the user gave to camera models.
    /// </summary>
    /// <param name="aliases">Readable names keyed by the camera model written in photos.</param>
    public CameraNames(IReadOnlyDictionary<string, string> aliases)
    {
        _aliases = aliases;
    }

    /// <summary>
    /// Gets the readable name of a camera model.
    /// </summary>
    /// <param name="model">The camera model written in the photo, or <see langword="null"/> when there is none.</param>
    /// <returns>The name the user gave, the model itself when it has no name, or <see cref="Unknown"/>.</returns>
    public string Resolve(string? model)
    {
        if (string.IsNullOrEmpty(model))
        {
            return Unknown;
        }

        return _aliases.TryGetValue(model, out var name) ? name : model;
    }
}
