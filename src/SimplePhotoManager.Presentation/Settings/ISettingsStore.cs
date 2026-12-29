namespace SimplePhotoManager.Presentation;

/// <summary>
/// Keeps the settings of the app and saves them to <c>settings.json</c>.
/// </summary>
public interface ISettingsStore
{
    /// <summary>
    /// Gets the settings in use.
    /// </summary>
    AppSettings Current { get; }

    /// <summary>
    /// Writes the settings to the file, then makes them <see cref="Current"/> and raises <see cref="Changed"/>.
    /// </summary>
    /// <param name="settings">The new settings.</param>
    void Save(AppSettings settings);

    /// <summary>
    /// Occurs after <see cref="Current"/> has changed.
    /// </summary>
    event EventHandler? Changed;
}
