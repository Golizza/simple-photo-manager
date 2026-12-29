using CommunityToolkit.Mvvm.ComponentModel;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One cell of the grid of the viewing screen: a photo, or a JPEG with its RAW pair.
/// </summary>
public sealed partial class ViewingPhotoCell : ObservableObject
{
    /// <summary>
    /// Creates the cell of one listed item.
    /// </summary>
    /// <param name="item">The listed item.</param>
    /// <param name="size">The long edge of the cell in pixels.</param>
    internal ViewingPhotoCell(PhotoItem item, int size)
    {
        Item = item;
        FileName = item.Primary.Path[(item.Primary.Path.LastIndexOfAny(['/', '\\']) + 1)..];
        Tag = item.IsPair ? "R+J" : item.Kind == FileKind.Raw ? "RAW" : string.Empty;
        Size = size;
    }

    /// <summary>
    /// Gets the listed item shown by the cell.
    /// </summary>
    public PhotoItem Item { get; }

    /// <summary>
    /// Gets the full path of the file that is shown, the JPEG of a pair.
    /// </summary>
    public string Path => Item.Primary.Path;

    /// <summary>
    /// Gets the file name shown at the bottom of the cell.
    /// </summary>
    public string FileName { get; }

    /// <summary>
    /// Gets the label of the cell: <c>R+J</c> for a pair, <c>RAW</c> for a RAW file alone, empty otherwise.
    /// </summary>
    public string Tag { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Tag"/> is shown.
    /// </summary>
    public bool HasTag => Tag.Length > 0;

    /// <summary>
    /// Gets the width and height of the cell in pixels, which is also the long edge of the thumbnail.
    /// </summary>
    [ObservableProperty]
    public partial int Size { get; internal set; }

    /// <summary>
    /// Gets the thumbnail; <see langword="null"/> while it is being decoded, when it failed or after it was dropped
    /// to save memory.
    /// </summary>
    [ObservableProperty]
    public partial PixelImage? Thumbnail { get; internal set; }

    /// <summary>
    /// Gets the sentence shown instead of the thumbnail when the file cannot be shown. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="Message"/> is shown.
    /// </summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>
    /// Gets a value indicating whether the photo carries the "Pick" mark.
    /// </summary>
    [ObservableProperty]
    public partial bool IsPicked { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the cell is among the photos chosen in the grid for a batch action.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; internal set; }

    /// <summary>
    /// Gets or sets the information read from the file for the information panel; <see langword="null"/> until it
    /// is read.
    /// </summary>
    internal PhotoMetadata? Metadata { get; set; }

    /// <summary>
    /// Gets or sets the long edge the current thumbnail or message was decoded for; 0 when there is none.
    /// </summary>
    internal int LoadedEdge { get; set; }

    /// <summary>
    /// Gets or sets how many shown rows contain the cell; the cell is on screen while this is above 0.
    /// </summary>
    internal int VisibleCount { get; set; }

    /// <summary>
    /// Gets the node of the cell in the list of cells that hold a thumbnail, oldest first.
    /// </summary>
    internal LinkedListNode<ViewingPhotoCell> ThumbnailNode => field ??= new LinkedListNode<ViewingPhotoCell>(this);
}
