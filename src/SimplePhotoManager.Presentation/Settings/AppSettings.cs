using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// The settings of the app that are kept between runs in <c>settings.json</c>.
/// </summary>
public sealed record AppSettings
{
    /// <summary>
    /// Gets the folder that receives imported photos; <see langword="null"/> until the user chooses one.
    /// </summary>
    public string? TargetRoot { get; init; }

    /// <summary>
    /// Gets the saved folder templates, at most <see cref="FolderTemplate.MaxSaved"/>; by default only
    /// <see cref="FolderTemplate.Default"/>.
    /// </summary>
    public IReadOnlyList<FolderTemplate> Templates { get; init; } = [FolderTemplate.Default];

    /// <summary>
    /// Gets the position of the template in use within <see cref="Templates"/>.
    /// </summary>
    public int ActiveTemplate { get; init; }

    /// <summary>
    /// Gets the names the user gave to camera models, keyed by the model written in the photos.
    /// </summary>
    public IReadOnlyDictionary<string, string> CameraAliases { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets the export choices used last time.
    /// </summary>
    public ExportOptions Export { get; init; } = new();

    /// <summary>
    /// Gets a value indicating whether the import screen opens by itself when a memory card is inserted; off by
    /// default.
    /// </summary>
    public bool OpenOnCardInserted { get; init; }

    /// <summary>
    /// Gets the language of the app: <c>"auto"</c> follows Windows, otherwise a culture name such as <c>"vi"</c>.
    /// </summary>
    public string Language { get; init; } = "auto";

    /// <summary>
    /// Gets the folder the viewing screen listed last, opened again when the app starts; <see langword="null"/> until
    /// a folder has been viewed.
    /// </summary>
    public string? LastViewedFolder { get; init; }

    /// <summary>
    /// Gets the chosen appearance: <c>"default-light"</c>, <c>"default-dark"</c>, <c>"windows11-light"</c> or
    /// <c>"windows11-dark"</c>; <see langword="null"/> until the user chooses one, which keeps the default colors and
    /// follows the Windows light or dark mode.
    /// </summary>
    public string? Theme { get; init; }

    /// <summary>
    /// Gets the order of the grid of the viewing screen; by capture time by default.
    /// </summary>
    public PhotoSort ViewSort { get; init; }

    /// <summary>
    /// Gets a value indicating whether the grid of the viewing screen is shown in reverse order; ascending by default.
    /// </summary>
    public bool ViewSortDescending { get; init; }

    /// <summary>
    /// Gets the shared folders of a NAS the user added to the folder tree, each written as
    /// <c>\\server\share[\folder…]</c>; empty by default.
    /// </summary>
    public IReadOnlyList<string> NetworkLocations { get; init; } = [];
}
