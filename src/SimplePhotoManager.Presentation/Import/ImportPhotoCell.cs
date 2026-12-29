using CommunityToolkit.Mvvm.ComponentModel;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One file in the grid of the import screen, with its check box.
/// </summary>
public sealed partial class ImportPhotoCell : ObservableObject
{
    private readonly Action<ImportPhotoCell> _selectionChanged;

    /// <summary>
    /// Creates the cell of one source file.
    /// </summary>
    /// <param name="path">The full path of the source file.</param>
    /// <param name="fileName">The file name shown in the cell.</param>
    /// <param name="kind">The kind of the file.</param>
    /// <param name="selectionChanged">Called after the user ticks or unticks the cell.</param>
    internal ImportPhotoCell(string path, string fileName, FileKind kind, Action<ImportPhotoCell> selectionChanged)
    {
        Path = path;
        FileName = fileName;
        KindText = _KindText(kind);
        Kind = kind;
        _selectionChanged = selectionChanged;
    }

    /// <summary>
    /// Gets the full path of the source file.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the file name shown in the cell.
    /// </summary>
    public string FileName { get; }

    /// <summary>
    /// Gets the kind of the file in words, for example "RAW".
    /// </summary>
    public string KindText { get; }

    /// <summary>
    /// Gets a value indicating whether the file was imported before; the cell then shows "Đã nhập".
    /// </summary>
    [ObservableProperty]
    public partial bool IsAlreadyImported { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether the file will be imported.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>
    /// Gets the thumbnail; <see langword="null"/> while it is being decoded or when the file cannot be shown.
    /// </summary>
    [ObservableProperty]
    public partial PixelImage? Thumbnail { get; internal set; }

    /// <summary>
    /// Gets the sentence shown instead of the thumbnail when the file cannot be shown. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThumbnailMessage))]
    public partial string ThumbnailMessage { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="ThumbnailMessage"/> is shown.
    /// </summary>
    public bool HasThumbnailMessage => ThumbnailMessage.Length > 0;

    /// <summary>
    /// Gets or sets a value indicating whether the thumbnail was decoded or failed, so it is not asked for again.
    /// </summary>
    internal bool ThumbnailDone { get; set; }

    /// <summary>
    /// Gets the kind of the file.
    /// </summary>
    internal FileKind Kind { get; }

    /// <summary>
    /// Tells the import screen that the selection changed, so it can update the counts.
    /// </summary>
    /// <param name="value">The new selection state.</param>
    partial void OnIsSelectedChanged(bool value) => _selectionChanged(this);

    /// <summary>
    /// Names a kind of file the way the user knows it.
    /// </summary>
    /// <param name="kind">The kind of file.</param>
    /// <returns>The short text shown in the cell.</returns>
    private static string _KindText(FileKind kind) => kind switch
    {
        FileKind.Jpeg => "JPEG",
        FileKind.Heic => "HEIC",
        FileKind.Raw => "RAW",
        FileKind.Video => Strings.Import_KindVideo,
        FileKind.OtherImage => Strings.Import_KindOtherImage,
        _ => Strings.Import_KindUnsupported,
    };
}
