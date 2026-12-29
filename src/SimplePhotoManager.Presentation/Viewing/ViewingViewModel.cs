using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the viewing screen: the folder tree, the order and size of the grid, and the grid of the open folder
/// with thumbnails decoded in the background for the cells on screen only.
/// </summary>
/// <remarks>
/// <para>
/// The view tells which rows are on screen with <see cref="ShowRow"/> and <see cref="HideRow"/>, and the width of the
/// grid with <see cref="SetGridWidth"/>, from which <see cref="ColumnCount"/> and <see cref="CellSize"/> follow.
/// </para>
/// <para>
/// Several photos can be chosen in the grid with <see cref="SelectCell"/>, the select-all and "picked" commands; with
/// two or more chosen, a bar offers to apply a preset to them through <see cref="IPresetBatch"/> or to export them
/// through <see cref="Export"/>.
/// </para>
/// </remarks>
public sealed partial class ViewingViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// The space between two cells, in pixels.
    /// </summary>
    public const double CellGap = 8;

    /// <summary>
    /// The total size of thumbnails kept in memory; beyond it, thumbnails of cells off screen are dropped.
    /// </summary>
    private const long _MaxThumbnailBytes = 192L * 1024 * 1024;

    /// <summary>
    /// The long edge asked for when a photo is opened before the view has told the size of the stage.
    /// </summary>
    private const int _DefaultDisplayEdge = 1920;

    /// <summary>
    /// Stands for "the whole image" in the comparisons of decoded long edges.
    /// </summary>
    private const int _FullEdge = int.MaxValue;

    private static readonly int[] _cellSizes = [120, 200, 320];

    /// <summary>
    /// The long edges thumbnails are decoded at: the first one not smaller than the cell, so resizing the window
    /// inside one step decodes nothing again.
    /// </summary>
    private static readonly int[] _decodeEdges = [120, 200, 320, 480];
    private static readonly CultureInfo _vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>
    /// How long a network folder may take to answer before it counts as not reachable.
    /// </summary>
    private static readonly TimeSpan _networkTimeout = TimeSpan.FromSeconds(3);

    private readonly IPhotoFolder _photoFolder;
    private readonly ImageCache _cache;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly IPickStore _pickStore;
    private readonly IRecycleBin _recycleBin;
    private readonly ICardGuard _cardGuard;
    private readonly IDialogs _dialogs;
    private readonly IReadOnlyFiles _files;
    private readonly IMetadataReader _metadataReader;
    private readonly ThumbnailLoader _loader;
    private readonly IPresetCatalog _presetCatalog;
    private readonly IPresetBatch _presetBatch;
    private readonly IEditStore _editStore;
    private readonly EditingViewModel _editing;

    /// <summary>
    /// The photos whose last read failed because their network folder could not be reached, compared without regard
    /// to case. Written by the thumbnail loader's background thread, read once by the cell on the user interface
    /// thread.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _networkLostPhotos =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Applies the saved edit of a photo to the decoded image, the way the editing screen and the export do.
    /// </summary>
    private readonly IPhotoRenderer _renderer;

    /// <summary>
    /// The edits read last and the photos shown alone with their edit applied, so stepping back and forth does not
    /// render again.
    /// </summary>
    private readonly _EditedImages _edited = new();

    /// <summary>
    /// Stops applying the edits of the photos decoded ahead; <see langword="null"/> when none is being applied.
    /// </summary>
    private CancellationTokenSource? _prefetchEditCancellation;

    /// <summary>
    /// Keeps the folder viewed last, so the screen opens it again when the app starts.
    /// </summary>
    private readonly ISettingsStore _settings;

    /// <summary>
    /// Tells where the Pictures folder of the user is, opened when no folder was viewed before.
    /// </summary>
    private readonly IAppPaths _paths;

    /// <summary>
    /// Opens the folder being viewed, or shows the photo shown alone, in the file manager of the system.
    /// </summary>
    private readonly IFileExplorer _fileExplorer;

    /// <summary>
    /// Decodes a photo whole when its image is copied to the clipboard.
    /// </summary>
    private readonly IImageDecoder _decoder;

    /// <summary>
    /// Puts the image of a photo on the clipboard of the system, from the context menu.
    /// </summary>
    private readonly IImageClipboard _imageClipboard;

    /// <summary>
    /// Set while the order is taken from the settings in the constructor, so taking it neither saves nor lists.
    /// </summary>
    private bool _loadingSort;

    /// <summary>
    /// The cells chosen in the grid, always a subset of the cells shown.
    /// </summary>
    private readonly HashSet<ViewingPhotoCell> _selected = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<ViewingRow> _shownRows = new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<ViewingPhotoCell> _thumbnailOrder = new();

    // Every listed cell; _cells holds the ones shown, which is fewer while the "picked" filter is on.
    private List<ViewingPhotoCell> _allCells = [];
    private List<ViewingPhotoCell> _cells = [];
    private _FolderState _state = _FolderState.Unknown;
    private int _infoVersion;
    private long _thumbnailBytes;
    private string? _folder;
    private CancellationTokenSource? _listCancellation;
    private int _listVersion;
    private bool _rootsRequested;
    private bool _hasError;

    private int _currentIndex = -1;
    private string? _pendingPhotoPath;
    private CancellationTokenSource? _imageCancellation;
    private int _imageVersion;
    private int _loadedEdge;

    /// <summary>
    /// The long edge of the decoded image shown alone before its edit is applied; 0 before one is shown.
    /// </summary>
    private int _shownDecodedEdge;
    private int _pendingEdge;
    private int _displayEdge;
    private bool _wantFull;

    /// <summary>
    /// The folder to list once the photo opened by <see cref="OpenFolder"/> is shown; <see langword="null"/> when
    /// nothing waits.
    /// </summary>
    private string? _deferredFolder;

    /// <summary>
    /// Whether the drives of the tree are to be read once the photo opened by <see cref="OpenFolder"/> is shown.
    /// </summary>
    private bool _rootsDeferred;

    /// <summary>
    /// The stand-in cell of a photo opened by path before its folder is listed; <see langword="null"/> otherwise.
    /// </summary>
    private ViewingPhotoCell? _provisionalCell;

    /// <summary>
    /// The cell a Shift+click extends the choice from: the last cell clicked without Shift.
    /// </summary>
    private ViewingPhotoCell? _anchor;

    /// <summary>
    /// Set while a preset is being applied to a batch or the last batch is being undone.
    /// </summary>
    private bool _batchBusy;

    /// <summary>
    /// The number of photos the last batch changed, for the undo button and its result.
    /// </summary>
    private int _lastBatchCount;

    /// <summary>
    /// The photos sent to the last batch, so the editing screen can forget their edits again after an undo.
    /// </summary>
    private List<string> _lastBatchPaths = [];

    /// <summary>
    /// How many of the chosen photos are JPEG files a preset can be applied to.
    /// </summary>
    private int _batchEditableCount;

    /// <summary>
    /// Whether the drives of the tree have been put in <see cref="Roots"/>.
    /// </summary>
    private bool _rootsLoaded;

    /// <summary>
    /// Set to 1 once the drives of the tree are being read, so they are read only once.
    /// </summary>
    private int _rootsStarted;

    /// <summary>
    /// The folder the tree is being expanded to; <see langword="null"/> when no expanding waits.
    /// </summary>
    private string? _revealTarget;

    /// <summary>
    /// The folder viewed last time, while it is being opened again at start-up; <see langword="null"/> otherwise.
    /// </summary>
    private string? _restoringFolder;

    /// <summary>
    /// The width of the grid area told by <see cref="SetGridWidth"/>; 0 while it is not known.
    /// </summary>
    private double _gridWidth;

    /// <summary>
    /// Set while <see cref="ColumnCount"/> and <see cref="CellSize"/> change together, so the rows are built once.
    /// </summary>
    private bool _applyingLayout;

    /// <summary>
    /// The choice when the current drag began; <see langword="null"/> when no drag is going on.
    /// </summary>
    private List<ViewingPhotoCell>? _dragBase;

    /// <summary>
    /// Creates the view model. Nothing is read until the screen is shown or a folder is opened.
    /// </summary>
    /// <param name="photoFolder">Lists drives, subfolders and the photos of a folder.</param>
    /// <param name="decoder">Decodes the thumbnails.</param>
    /// <param name="cache">Keeps the photos opened alone in memory and decodes the next ones ahead.</param>
    /// <param name="uiDispatcher">Moves work coming from other threads to the user interface thread.</param>
    /// <param name="pickStore">Reads and writes the "Pick" marks of a folder.</param>
    /// <param name="recycleBin">Moves deleted photos to the Recycle Bin; the only way a photo is removed.</param>
    /// <param name="cardGuard">Tells whether the open folder is on a memory card, where photos are view-only.</param>
    /// <param name="dialogs">Asks the user to confirm a delete.</param>
    /// <param name="files">Opens the photo shown alone to read its information.</param>
    /// <param name="metadataReader">Reads the information shown in the information panel.</param>
    /// <param name="presetCatalog">The presets offered when a preset is applied to the chosen photos.</param>
    /// <param name="presetBatch">Applies a preset to the chosen photos and undoes the last batch.</param>
    /// <param name="editStore">
    /// Tells whether the edits of the open folder can be saved, and reads the edit shown with each photo.
    /// </param>
    /// <param name="renderer">Applies the saved edit of a photo to its decoded image before it is shown.</param>
    /// <param name="export">The export box and progress, shared with the editing screen.</param>
    /// <param name="editing">The editing screen, told when a batch changed edits it may hold in memory.</param>
    /// <param name="settings">
    /// Keeps the folder viewed last, opened again when the app starts, and the order of the grid.
    /// </param>
    /// <param name="paths">Tells where the Pictures folder of the user is, opened when no folder was viewed before.</param>
    /// <param name="fileExplorer">
    /// Opens the folder being viewed, shows the photo in the file manager, or opens the "Open with" box for it.
    /// </param>
    /// <param name="imageClipboard">Puts the image of a photo on the clipboard, from the context menu.</param>
    public ViewingViewModel(
        IPhotoFolder photoFolder,
        IImageDecoder decoder,
        ImageCache cache,
        IUiDispatcher uiDispatcher,
        IPickStore pickStore,
        IRecycleBin recycleBin,
        ICardGuard cardGuard,
        IDialogs dialogs,
        IReadOnlyFiles files,
        IMetadataReader metadataReader,
        IPresetCatalog presetCatalog,
        IPresetBatch presetBatch,
        IEditStore editStore,
        IPhotoRenderer renderer,
        ExportViewModel export,
        EditingViewModel editing,
        ISettingsStore settings,
        IAppPaths paths,
        IFileExplorer fileExplorer,
        IImageClipboard imageClipboard)
    {
        _photoFolder = photoFolder;
        _settings = settings;
        _paths = paths;
        _fileExplorer = fileExplorer;
        _decoder = decoder;
        _imageClipboard = imageClipboard;
        _cache = cache;
        _uiDispatcher = uiDispatcher;
        _pickStore = pickStore;
        _recycleBin = recycleBin;
        _cardGuard = cardGuard;
        _dialogs = dialogs;
        _files = files;
        _metadataReader = metadataReader;
        _presetCatalog = presetCatalog;
        _presetBatch = presetBatch;
        _editStore = editStore;
        _renderer = renderer;

        // Thumbnails get their edit applied on the loader's background thread, right after decoding.
        _loader = new ThumbnailLoader(
            new _EditedDecoder(decoder, _ApplyThumbnailEdit, _NoteUnreadable), new _SerialDispatcher(uiDispatcher));
        _editing = editing;
        Export = export;
        Export.PropertyChanged += _OnExportPropertyChanged;

        _loadingSort = true;
        SortIndex = settings.Current.ViewSort == PhotoSort.Name ? 1 : 0;
        IsSortDescending = settings.Current.ViewSortDescending;
        _loadingSort = false;

        _UpdateTexts();
        _UpdateActions();
        _settings.Changed += _OnSettingsChanged;
    }

    /// <summary>
    /// Gets the export box and the progress of the export, shared with the editing screen.
    /// </summary>
    public ExportViewModel Export { get; }

    /// <summary>
    /// Gets the top of the folder tree: the drives of the computer, then the shared folders of a NAS the user added
    /// (<see cref="AppSettings.NetworkLocations"/>).
    /// </summary>
    public ObservableCollection<FolderNode> Roots { get; } = [];

    /// <summary>
    /// Gets the rows of the grid. A new list is set whenever the cells, their size or the column count change.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<ViewingRow> Rows { get; private set; } = [];

    /// <summary>
    /// Gets or sets the folder chosen in the tree; choosing one opens it.
    /// </summary>
    [ObservableProperty]
    public partial FolderNode? SelectedFolder { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the folder tree is shown.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTreeShown))]
    public partial bool IsTreeVisible { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether the folder tree is on screen: chosen by the user and not in full screen.
    /// </summary>
    public bool IsTreeShown => IsTreeVisible && !IsFullScreen;

    /// <summary>
    /// Gets or sets the order of the grid: 0 for capture time (default), 1 for file name.
    /// </summary>
    [ObservableProperty]
    public partial int SortIndex { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the grid is in reverse order: newest or Z first. Kept in the settings.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortDirectionHint))]
    public partial bool IsSortDescending { get; set; }

    /// <summary>
    /// Gets the tooltip of the order direction button, which says the current direction.
    /// </summary>
    public string SortDirectionHint =>
        IsSortDescending ? Strings.Viewing_SortDescendingTip : Strings.Viewing_SortAscendingTip;

    /// <summary>
    /// Gets the tooltip of the "open in File Explorer" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string OpenInExplorerHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets or sets the size of the cells: 0 small (120 px), 1 medium (200 px, default), 2 large (320 px).
    /// </summary>
    [ObservableProperty]
    public partial int SizeIndex { get; set; } = 1;

    /// <summary>
    /// Gets the width and height of a cell in pixels, which is also the long edge of the thumbnails.
    /// </summary>
    [ObservableProperty]
    public partial int CellSize { get; private set; } = 200;

    /// <summary>
    /// Gets or sets how many cells fit in a row; worked out by <see cref="SetGridWidth"/> from the width of the grid.
    /// </summary>
    [ObservableProperty]
    public partial int ColumnCount { get; set; } = 4;

    /// <summary>
    /// Gets the path of the open folder, or a sentence saying none is open.
    /// </summary>
    [ObservableProperty]
    public partial string FolderTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the number of photos of the open folder, for example "1.234 ảnh". Empty while nothing is listed.
    /// </summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the photos of a folder are being listed.
    /// </summary>
    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>
    /// Gets the message shown instead of the grid when there is nothing to show. Empty when the grid is shown.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmptyMessageVisible))]
    public partial string EmptyMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="EmptyMessage"/> is shown instead of the grid.
    /// </summary>
    public bool IsEmptyMessageVisible => EmptyMessage.Length > 0;

    /// <summary>
    /// Gets a value indicating whether the open folder is on the network and could not be reached or read; the empty
    /// grid then offers to open it in File Explorer, where Windows asks the user to sign in.
    /// </summary>
    [ObservableProperty]
    public partial bool IsNetworkUnreachable { get; private set; }

    /// <summary>
    /// Gets a value indicating whether one photo is shown alone instead of the grid.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectionBarVisible))]
    public partial bool IsSingle { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the photo shown alone fills the whole screen.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTreeShown))]
    public partial bool IsFullScreen { get; private set; }

    /// <summary>
    /// Gets the cell of the photo shown alone, or of the last one shown after going back to the grid;
    /// <see langword="null"/> before any photo was opened in this folder.
    /// </summary>
    [ObservableProperty]
    public partial ViewingPhotoCell? CurrentCell { get; private set; }

    /// <summary>
    /// Gets the decoded photo shown alone; <see langword="null"/> while it is being decoded or when it cannot be shown.
    /// </summary>
    /// <remarks>
    /// <see cref="IsFullResolution"/> is set before this property changes, so a view reading both on the change of
    /// this one gets a matching pair.
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrentImage))]
    public partial PixelImage? CurrentImage { get; private set; }

    /// <summary>
    /// Gets a value indicating whether <see cref="CurrentImage"/> is set.
    /// </summary>
    public bool HasCurrentImage => CurrentImage is not null;

    /// <summary>
    /// Gets a value indicating whether <see cref="CurrentImage"/> has every pixel of the file, so 100% can be shown
    /// exactly; <see langword="false"/> while only a version the size of the screen is decoded.
    /// </summary>
    [ObservableProperty]
    public partial bool IsFullResolution { get; private set; }

    /// <summary>
    /// Gets how many times longer the long edge of the photo in the file is than the long edge of
    /// <see cref="CurrentImage"/> before any edit is applied; 1 when the size of the file is unknown.
    /// </summary>
    [ObservableProperty]
    public partial double CurrentSourceScale { get; private set; }

    /// <summary>
    /// Gets the sentence shown instead of the photo when it cannot be shown. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrentMessage))]
    [NotifyPropertyChangedFor(nameof(ZoomInHint))]
    [NotifyPropertyChangedFor(nameof(ZoomOutHint))]
    [NotifyPropertyChangedFor(nameof(FitHint))]
    public partial string CurrentMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="CurrentMessage"/> is shown; the zoom buttons are disabled then.
    /// </summary>
    public bool HasCurrentMessage => CurrentMessage.Length > 0;

    /// <summary>
    /// Gets the line above the photo shown alone: its file name and its place in the folder, for example
    /// "DSC01234.JPG · 3/120".
    /// </summary>
    [ObservableProperty]
    public partial string PhotoTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the place of the photo shown alone in its folder, for example "3 / 120", shown in the position box of the
    /// toolbar; empty while that place is not known yet.
    /// </summary>
    [ObservableProperty]
    public partial string PositionText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "previous photo" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string PreviousHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "next photo" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string NextHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "zoom in" button, which also says why it is disabled.
    /// </summary>
    public string ZoomInHint => HasCurrentMessage ? Strings.Viewing_NoZoomHint : Strings.Viewing_ZoomInHint;

    /// <summary>
    /// Gets the tooltip of the "zoom out" button, which also says why it is disabled.
    /// </summary>
    public string ZoomOutHint => HasCurrentMessage ? Strings.Viewing_NoZoomHint : Strings.Viewing_ZoomOutHint;

    /// <summary>
    /// Gets the tooltip of the button that switches between fit to screen and 100%, which also says why it is disabled.
    /// </summary>
    public string FitHint => HasCurrentMessage ? Strings.Viewing_NoZoomHint : Strings.Viewing_FitHint;

    /// <summary>
    /// Gets or sets a value indicating whether the grid shows only the photos that carry the "Pick" mark.
    /// </summary>
    [ObservableProperty]
    public partial bool IsPickedOnly { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the information panel of the photo shown alone is shown; hidden by
    /// default.
    /// </summary>
    [ObservableProperty]
    public partial bool IsInfoVisible { get; set; }

    /// <summary>
    /// Gets the lines of the information panel of the photo shown alone. Items the file does not have are left out.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<ViewingInfoRow> InfoRows { get; private set; } = [];

    /// <summary>
    /// Gets the text of the "Pick" button, which says whether the photo shown alone is picked.
    /// </summary>
    [ObservableProperty]
    public partial string PickLabel { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Pick" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string PickHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the delete button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string DeleteHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Chỉnh" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string EditHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the sentence that tells the user an action on the photo shown alone failed. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusMessage))]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="StatusMessage"/> is shown.
    /// </summary>
    public bool HasStatusMessage => StatusMessage.Length > 0;

    /// <summary>
    /// Gets a value indicating whether a photo opened by path waits to be shown; the folder, the drives and other
    /// start-up work wait until this turns <see langword="false"/>.
    /// </summary>
    [ObservableProperty]
    public partial bool IsFirstPhotoPending { get; private set; }

    /// <summary>
    /// Gets how many photos are chosen in the grid.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectionBarVisible))]
    public partial int SelectedCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the bar of the chosen photos is shown: two or more chosen in the grid.
    /// </summary>
    public bool IsSelectionBarVisible => SelectedCount >= 2 && !IsSingle;

    /// <summary>
    /// Gets the text of the bar of the chosen photos, for example "Đang chọn 12 ảnh".
    /// </summary>
    [ObservableProperty]
    public partial string SelectionText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "select all" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SelectAllHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the button that chooses every picked photo, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SelectPickedHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Áp preset" button of the bar, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string BatchHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Xuất" button of the bar, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string ExportHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the box that applies a preset to the chosen photos is shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsBatchDialogOpen { get; private set; }

    /// <summary>
    /// Gets the title of the batch box, for example "Áp preset cho 12 ảnh".
    /// </summary>
    [ObservableProperty]
    public partial string BatchTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the presets offered in the batch box, built-in ones first.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<ViewingBatchPreset> BatchPresets { get; private set; } = [];

    /// <summary>
    /// Gets or sets the preset chosen in the batch box; <see langword="null"/> before one is chosen.
    /// </summary>
    [ObservableProperty]
    public partial ViewingBatchPreset? SelectedBatchPreset { get; set; }

    /// <summary>
    /// Gets or sets the intensity the preset is applied at, from 0 to 100 %; 100 by default.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BatchStrengthText))]
    public partial double BatchStrength { get; set; } = 100;

    /// <summary>
    /// Gets the intensity as shown next to its slider, for example "50%".
    /// </summary>
    public string BatchStrengthText =>
        string.Format(CultureInfo.CurrentCulture, Strings.Viewing_BatchStrengthValue, _BatchPercent);

    /// <summary>
    /// Gets the line under the presets of the batch box: how many photos are skipped and what applying does.
    /// </summary>
    [ObservableProperty]
    public partial string BatchNote { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the text of the button that applies the preset, for example "Áp cho 10 ảnh".
    /// </summary>
    [ObservableProperty]
    public partial string ApplyBatchLabel { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the button that applies the preset, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string ApplyBatchHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the result of the last batch or of its undo, for example "Đã áp "Trong" cho 10 ảnh, bỏ qua 2, lỗi 0."
    /// Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBatchStatusVisible))]
    public partial string BatchMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the last batch can still be undone with one click.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBatchStatusVisible))]
    public partial bool CanUndoBatch { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the strip with the result of the last batch and its undo button is shown.
    /// </summary>
    public bool IsBatchStatusVisible => BatchMessage.Length > 0 || CanUndoBatch;

    /// <summary>
    /// Gets the tooltip of the undo button of the last batch.
    /// </summary>
    [ObservableProperty]
    public partial string UndoBatchHint { get; private set; } = string.Empty;

    /// <summary>
    /// Raised with the path of the photo shown alone when the user asks to edit it; the shell opens the editing screen.
    /// </summary>
    internal event Action<string>? EditRequested;

    /// <summary>
    /// Opens a folder in the grid. A path of a photo shows that photo alone first, and lists the folder that holds
    /// it only once the photo is on screen.
    /// </summary>
    /// <param name="path">The full path of a folder or of a photo.</param>
    /// <remarks>
    /// The folder tree then expands from its drive down to the folder, which becomes <see cref="SelectedFolder"/>;
    /// for a photo, this waits until the photo is on screen.
    /// </remarks>
    public void OpenFolder(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var kind = FileKinds.FromPath(path);
        if (kind == FileKind.Unsupported)
        {
            _ = _ListAsync(path, keepCells: false, photoPath: null);
            _RevealFolder(path);
            return;
        }

        // The photo asked for must be found in the grid, even when it is not picked.
        IsPickedOnly = false;
        var folder = _ParentFolder(path);
        _OpenPhotoFirst(path, kind, folder);
        _RevealFolder(folder);
    }

    /// <summary>
    /// Reads the folder that is open again, with its Pick marks and edits, after the hidden data next to photos was
    /// deleted. Does nothing when no folder is open.
    /// </summary>
    /// <returns>A task that completes when the folder is read again.</returns>
    internal async Task ReloadFolderAsync()
    {
        if (_folder is not { } folder)
        {
            return;
        }

        // Listing again reads the Pick marks; the thumbnails kept from before still show the deleted edits.
        await _ListAsync(folder, keepCells: true, photoPath: null);
        var paths = _allCells.Select(cell => cell.Path).ToArray();
        await RefreshEditedAsync(paths);
    }

    /// <summary>
    /// Shows one photo of the grid alone, fitted to the screen.
    /// </summary>
    /// <param name="cell">The cell that was double-clicked.</param>
    public void OpenPhoto(ViewingPhotoCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        var index = _cells.IndexOf(cell);
        if (index >= 0)
        {
            _ShowPhoto(index);
        }
    }

    /// <summary>
    /// Tells the size the photo shown alone is drawn at, so it is decoded at that size, or whole when zoomed in.
    /// </summary>
    /// <param name="longEdge">The long edge of the stage in device pixels.</param>
    /// <param name="zoomed">
    /// <see langword="true"/> when the user zoomed or moved away from fit to screen, so every pixel is needed.
    /// </param>
    /// <remarks>
    /// The size kept only grows, so the photos decoded ahead keep matching the size asked for when stepping, even
    /// after the window shrank.
    /// </remarks>
    public void SetViewport(int longEdge, bool zoomed)
    {
        var grew = longEdge > _displayEdge;
        if (grew)
        {
            _displayEdge = longEdge;
        }

        _wantFull |= zoomed;
        if (IsSingle)
        {
            _RequestImage(prefetch: grew);
        }
    }

    /// <summary>
    /// Goes back one step inside the viewing screen: full screen to one photo, one photo to the grid.
    /// </summary>
    /// <returns><see langword="true"/> when a step was taken; <see langword="false"/> when the grid is already shown.</returns>
    internal bool StepBack()
    {
        if (IsFullScreen)
        {
            IsFullScreen = false;
            return true;
        }

        if (IsSingle)
        {
            _CloseSingle();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Leaves full screen, for example when another screen is opened.
    /// </summary>
    internal void ExitFullScreen() => IsFullScreen = false;

    /// <summary>
    /// Draws again, with their new edit, the photos whose edit changed: the photo shown alone and the thumbnails on
    /// screen among them. Thumbnails off screen are dropped and decoded again when they come back.
    /// </summary>
    /// <param name="photoPaths">The full paths of the photos whose edit file changed; may be empty.</param>
    /// <returns>A task that completes once the new images are asked for.</returns>
    /// <remarks>
    /// Waits first for the edits the editing screen is still writing, so the last one is the one read.
    /// </remarks>
    internal async Task RefreshEditedAsync(IReadOnlyCollection<string> photoPaths)
    {
        ArgumentNullException.ThrowIfNull(photoPaths);
        if (photoPaths.Count == 0)
        {
            return;
        }

        var changed = new HashSet<string>(photoPaths, StringComparer.OrdinalIgnoreCase);

        // WhenAny never throws: a failed save leaves the file as it is, which is then what is shown.
        await Task.WhenAny(_editing.PendingSaves).ConfigureAwait(false);
        _uiDispatcher.Post(() => _RedrawEdited(changed));
    }

    /// <summary>
    /// Reads the drives for the folder tree the first time the screen is shown.
    /// </summary>
    /// <remarks>
    /// While <see cref="IsFirstPhotoPending"/> is set, the drives are read once the photo is shown. When no folder is
    /// open yet, the folder viewed last time (<see cref="AppSettings.LastViewedFolder"/>) is opened again; when there
    /// is none, or it is gone, the Pictures folder of the user (<see cref="IAppPaths.PicturesDirectory"/>) is opened
    /// when it exists.
    /// </remarks>
    public void EnsureRootsLoaded()
    {
        if (_rootsRequested)
        {
            return;
        }

        _rootsRequested = true;

        // Decided one turn later: opening the screen for a photo calls this before the photo is asked for.
        _uiDispatcher.Post(() =>
        {
            if (IsFirstPhotoPending)
            {
                _rootsDeferred = true;
            }
            else
            {
                _ = _LoadRootsAsync();
            }

            if (_folder is not null)
            {
                return;
            }

            if (_settings.Current.LastViewedFolder is { Length: > 0 } last)
            {
                _restoringFolder = last;
                OpenFolder(last);
            }
            else
            {
                _OpenPictures();
            }
        });
    }

    /// <summary>
    /// Tells that a row of the grid came on screen, so its thumbnails are decoded.
    /// </summary>
    /// <param name="row">The row that is now built on screen.</param>
    public void ShowRow(ViewingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!_shownRows.Add(row))
        {
            return;
        }

        foreach (var cell in row.Cells)
        {
            cell.VisibleCount++;
            _RequestThumbnail(cell);
        }
    }

    /// <summary>
    /// Tells that a row of the grid left the screen, so the decoding of its thumbnails is dropped.
    /// </summary>
    /// <param name="row">The row that is no longer built.</param>
    public void HideRow(ViewingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!_shownRows.Remove(row))
        {
            return;
        }

        foreach (var cell in row.Cells)
        {
            cell.VisibleCount = Math.Max(0, cell.VisibleCount - 1);
            if (cell.VisibleCount == 0)
            {
                _loader.Cancel(cell);
            }
        }
    }

    /// <summary>
    /// Changes the photos chosen in the grid after a click on a cell: a plain click chooses that cell alone, Ctrl+click
    /// adds or removes it, Shift+click chooses every cell from the last one clicked to it.
    /// </summary>
    /// <param name="cell">The clicked cell.</param>
    /// <param name="toggle"><see langword="true"/> for Ctrl+click, or the tick box of the cell.</param>
    /// <param name="extend"><see langword="true"/> for Shift+click.</param>
    public void SelectCell(ViewingPhotoCell cell, bool toggle, bool extend)
    {
        ArgumentNullException.ThrowIfNull(cell);
        var index = _cells.IndexOf(cell);
        if (index < 0)
        {
            return;
        }

        var anchorIndex = _anchor is null ? -1 : _cells.IndexOf(_anchor);
        if (extend && anchorIndex >= 0)
        {
            // The range replaces the choice, as in Windows Explorer; Ctrl+Shift adds it. The anchor stays put.
            var range = _cells.GetRange(Math.Min(anchorIndex, index), Math.Abs(anchorIndex - index) + 1);
            _SetSelection(toggle ? _selected.Concat(range) : range);
            return;
        }

        _anchor = cell;
        if (!toggle)
        {
            _SetSelection([cell]);
        }
        else if (cell.IsSelected)
        {
            _SetSelection(_selected.Where(other => !ReferenceEquals(other, cell)));
        }
        else
        {
            _SetSelection(_selected.Append(cell));
        }
    }

    /// <summary>
    /// Sets the width of the grid area and works out the number of columns and the size of a cell from it.
    /// </summary>
    /// <param name="width">The width of the grid area in pixels.</param>
    /// <remarks>
    /// The size chosen with <see cref="SizeIndex"/> is the smallest a cell may be; cells grow so that a full row,
    /// with <see cref="CellGap"/> between cells, fills the width. A width that is zero, negative or not a number is
    /// ignored.
    /// </remarks>
    public void SetGridWidth(double width)
    {
        if (!double.IsFinite(width) || width <= 0)
        {
            return;
        }

        _gridWidth = width;
        _ApplyGridLayout();
    }

    /// <summary>
    /// Starts a drag selection that picks the cells the pointer passes over.
    /// </summary>
    /// <param name="add"><see langword="true"/> to keep the current choice, <see langword="false"/> to start empty.</param>
    /// <remarks>
    /// The choice at this moment is remembered so that <see cref="CancelDragSelection"/> can put it back.
    /// </remarks>
    public void BeginDragSelection(bool add)
    {
        _dragBase = _selected.ToList();
        if (!add)
        {
            _SetSelection([]);
        }
    }

    /// <summary>
    /// Adds to the choice every cell that a line segment in the content of the grid crosses.
    /// </summary>
    /// <param name="x1">The x coordinate where the segment starts.</param>
    /// <param name="y1">The y coordinate where the segment starts.</param>
    /// <param name="x2">The x coordinate where the segment ends.</param>
    /// <param name="y2">The y coordinate where the segment ends.</param>
    /// <remarks>
    /// The coordinates are in the content of the grid, scrolling included. The cells crossed are worked out from
    /// <see cref="ColumnCount"/>, <see cref="CellSize"/> and <see cref="CellGap"/>, so cells that are not built on
    /// screen count too; a segment that stays in the gap between cells crosses none. Cells already chosen stay chosen.
    /// Without <see cref="BeginDragSelection"/>, the choice at the first call is the one kept and restored on cancel.
    /// </remarks>
    public void SelectAlong(double x1, double y1, double x2, double y2)
    {
        _dragBase ??= _selected.ToList();
        var hit = _CellsAlong(x1, y1, x2, y2);
        if (hit.Count == 0)
        {
            return;
        }

        _SetSelection(_selected.Concat(hit));
    }

    /// <summary>
    /// Ends a drag selection and puts back the choice made when the drag began.
    /// </summary>
    public void CancelDragSelection()
    {
        if (_dragBase is not { } choice)
        {
            return;
        }

        _dragBase = null;
        _SetSelection(_ShownOnly(choice));
    }

    /// <summary>
    /// Stops listing and decoding.
    /// </summary>
    public void Dispose()
    {
        Export.PropertyChanged -= _OnExportPropertyChanged;
        _settings.Changed -= _OnSettingsChanged;
        _listCancellation?.Cancel();
        _listCancellation?.Dispose();
        _listCancellation = null;
        _loader.CancelAll();
        _CancelImage();
        _cache.Prefetch([], null);
        _PrefetchEdited([], 0);
    }

    /// <summary>
    /// Hides or shows the folder tree.
    /// </summary>
    [RelayCommand]
    private void ToggleTree() => IsTreeVisible = !IsTreeVisible;

    /// <summary>
    /// Opens the folder being viewed in File Explorer, or, while a photo is shown alone, the folder that holds it with
    /// the photo chosen; from the folder button above the tree. Only reads: nothing is written anywhere.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanOpenInExplorer))]
    private void OpenInExplorer()
    {
        if (_folder is not { } folder)
        {
            return;
        }

        var path = IsSingle && CurrentCell is { } cell ? cell.Path : folder;
        bool shown;
        try
        {
            shown = _fileExplorer.Show(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidOperationException or System.Security.SecurityException)
        {
            shown = false;
        }

        StatusMessage = shown ? string.Empty : Strings.Viewing_OpenInExplorerFailed;
    }

    /// <summary>
    /// Tells whether there is a folder to open in File Explorer.
    /// </summary>
    /// <returns><see langword="true"/> when a folder is open.</returns>
    private bool _CanOpenInExplorer() => _folder is not null;

    /// <summary>
    /// Shows the photo before the current one, from the ← key or the left arrow button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanGoPrevious))]
    private void Previous() => _ShowPhoto(_currentIndex - 1);

    /// <summary>
    /// Shows the photo after the current one, from the → key or the right arrow button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanGoNext))]
    private void Next() => _ShowPhoto(_currentIndex + 1);

    /// <summary>
    /// Shows the first photo in the order that is shown, from the Home key.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanGoFirst))]
    private void FirstPhoto() => _ShowPhoto(0);

    /// <summary>
    /// Shows the last photo in the order that is shown, from the End key.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanGoLast))]
    private void LastPhoto() => _ShowPhoto(_cells.Count - 1);

    /// <summary>
    /// Works out how many rows one page of the grid scrolls by.
    /// </summary>
    /// <param name="viewportHeight">The height of the visible part of the grid.</param>
    /// <returns>The number of visible rows minus one, and at least 1.</returns>
    public int PageRows(double viewportHeight)
    {
        // A height that is not a usable number still scrolls by one row, so the key always moves the grid.
        if (double.IsNaN(viewportHeight) || viewportHeight <= 0)
        {
            return 1;
        }

        var rows = Math.Floor(viewportHeight / (CellSize + CellGap)) - 1;
        return rows >= 1 ? (int)Math.Min(rows, int.MaxValue) : 1;
    }

    /// <summary>
    /// Tells whether <see cref="FirstPhotoCommand"/> can run.
    /// </summary>
    /// <returns><see langword="true"/> when a photo is shown alone and it is not the first one.</returns>
    private bool _CanGoFirst() => _CanGoPrevious();

    /// <summary>
    /// Tells whether <see cref="LastPhotoCommand"/> can run.
    /// </summary>
    /// <returns><see langword="true"/> when a photo is shown alone and it is not the last one.</returns>
    private bool _CanGoLast() => _CanGoNext();

    /// <summary>
    /// Goes back from the photo shown alone to the grid, from the "Lưới" button.
    /// </summary>
    [RelayCommand]
    private void BackToGrid() => _CloseSingle();

    /// <summary>
    /// Enters or leaves full screen, from the F key or its buttons.
    /// </summary>
    [RelayCommand]
    private void ToggleFullScreen()
    {
        if (IsSingle)
        {
            IsFullScreen = !IsFullScreen;
        }
    }

    /// <summary>
    /// Asks to edit the photo shown alone, from the E key or the "Chỉnh" button. A photo on a memory card is view-only.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanEdit))]
    private void Edit()
    {
        if (_CanEdit() && CurrentCell is { } cell)
        {
            EditRequested?.Invoke(cell.Path);
        }
    }

    /// <summary>
    /// Hides or shows the information panel, from the I key or the "Thông tin" button.
    /// </summary>
    [RelayCommand]
    private void ToggleInfo() => IsInfoVisible = !IsInfoVisible;

    /// <summary>
    /// Selects the photo under the pointer before its context menu opens.
    /// </summary>
    /// <param name="cell">The photo that was right-clicked.</param>
    /// <remarks>
    /// A photo outside the choice becomes the only one chosen; a photo already chosen keeps the whole choice, so the
    /// menu acts on the photo clicked without losing the other chosen photos.
    /// </remarks>
    public void SelectForContextMenu(ViewingPhotoCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (!cell.IsSelected)
        {
            SelectCell(cell, toggle: false, extend: false);
        }
    }

    /// <summary>
    /// Opens the "Open with" box of Windows for a photo.
    /// </summary>
    /// <param name="cell">The photo, or <see langword="null"/> for the photo shown alone.</param>
    /// <returns>A task that completes when the box has been requested.</returns>
    /// <remarks>The main file of the photo is opened: the JPEG of a RAW+JPEG pair.</remarks>
    [RelayCommand]
    private async Task OpenWithAsync(ViewingPhotoCell? cell)
    {
        if ((cell ?? CurrentCell) is not { } target)
        {
            return;
        }

        bool opened;
        try
        {
            opened = await _fileExplorer.OpenWithAsync(target.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidOperationException or System.Security.SecurityException)
        {
            opened = false;
        }

        StatusMessage = opened ? string.Empty : Strings.Viewing_OpenWithFailed;
    }

    /// <summary>
    /// Copies the image of a photo to the clipboard.
    /// </summary>
    /// <param name="cell">The photo, or <see langword="null"/> for the photo shown alone.</param>
    /// <returns>A task that completes when the image has been copied.</returns>
    /// <remarks>
    /// The photo is decoded whole and its saved edit applied in the background, so the copy is the edited version at
    /// full resolution. Only reads: no file is written.
    /// </remarks>
    [RelayCommand]
    private async Task CopyImageAsync(ViewingPhotoCell? cell)
    {
        if ((cell ?? CurrentCell) is not { } target)
        {
            return;
        }

        var path = target.Path;
        var image = await Task.Run(() => _BuildCopyImageAsync(path));
        if (image is null)
        {
            StatusMessage = Strings.Viewing_CopyImageFailed;
            return;
        }

        bool copied;
        try
        {
            copied = await _imageClipboard.SetImageAsync(image);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException
                                       or UnauthorizedAccessException)
        {
            copied = false;
        }

        StatusMessage = copied ? Strings.Viewing_CopyImageDone : Strings.Viewing_CopyImageFailed;
    }

    /// <summary>
    /// Decodes a photo whole and applies its saved edit, for the clipboard.
    /// </summary>
    /// <param name="path">The full path of the main file of the photo.</param>
    /// <returns>The image to copy, or <see langword="null"/> when the photo cannot be decoded or edited.</returns>
    /// <remarks>Runs off the user interface thread.</remarks>
    private async Task<PixelImage?> _BuildCopyImageAsync(string path)
    {
        DecodeResult result;
        try
        {
            result = await _decoder.DecodeAsync(path, null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidDataException or System.Security.SecurityException)
        {
            return null;
        }

        if (result.Image is not { } decoded)
        {
            return null;
        }

        PhotoEdit edit;
        try
        {
            edit = _editStore.Load(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidDataException or System.Security.SecurityException)
        {
            // An edit file that cannot be read counts as no edit, as everywhere else on this screen.
            edit = PhotoEdit.Default;
        }

        return edit == PhotoEdit.Default ? decoded : _Render(path, decoded, edit);
    }

    /// <summary>
    /// Shows the information panel of a photo, opening the photo first when in the grid.
    /// </summary>
    /// <param name="cell">The photo, or <see langword="null"/> for the photo shown alone.</param>
    /// <remarks>A panel already shown stays shown.</remarks>
    [RelayCommand]
    private void ShowInfo(ViewingPhotoCell? cell)
    {
        if ((cell ?? CurrentCell) is not { } target)
        {
            return;
        }

        if (!IsSingle)
        {
            OpenPhoto(target);
        }

        IsInfoVisible = true;
    }

    /// <summary>
    /// Puts or removes the "Pick" mark of the photo shown alone, from the P key or the "Chọn" button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanPick))]
    private void TogglePick()
    {
        if (!_CanPick() || CurrentCell is not { } cell || _folder is not { } folder)
        {
            return;
        }

        var picked = !cell.IsPicked;
        try
        {
            _pickStore.Set(folder, cell.FileName, picked);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            StatusMessage = Strings.Viewing_PickFailed;
            return;
        }

        cell.IsPicked = picked;
        StatusMessage = string.Empty;
        _UpdateActions();
        if (IsPickedOnly)
        {
            _RefreshFilter();
        }
    }

    /// <summary>
    /// Moves the photo shown alone, with its RAW pair, to the Recycle Bin after asking the user, from the Delete key or
    /// the "Xoá" button. Never deletes a file for good.
    /// </summary>
    /// <returns>A task that completes when the photo is gone, or the user cancelled, or moving it failed.</returns>
    [RelayCommand(CanExecute = nameof(_CanDelete))]
    private async Task DeleteAsync()
    {
        if (!_CanDelete() || CurrentCell is not { } cell || _folder is not { } folder)
        {
            return;
        }

        // The question names exactly the files that will go, so they are fixed now, before the user answers.
        var paths = cell.Item.AllPaths;
        var message = paths.Count > 1
            ? string.Format(CultureInfo.CurrentCulture, Strings.Viewing_DeletePairMessage, _FileName(paths[0]), _FileName(paths[1]))
            : string.Format(CultureInfo.CurrentCulture, Strings.Viewing_DeleteMessage, _FileName(paths[0]));
        if (!await _dialogs.ConfirmAsync(Strings.Viewing_DeleteTitle, message, Strings.Viewing_DeleteConfirm))
        {
            return;
        }

        try
        {
            await Task.Run(() => _recycleBin.Send(paths));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                       or ArgumentException or System.Security.SecurityException)
        {
            if (ReferenceEquals(CurrentCell, cell))
            {
                StatusMessage = Strings.Viewing_DeleteFailed;
            }

            // One file of a pair may be gone already; list again so the grid shows what is really there.
            if (_SamePath(folder, _folder))
            {
                _ = _ListAsync(folder, keepCells: true, photoPath: null);
            }

            return;
        }

        // Another folder may have been opened while the question was shown or the files were moved.
        if (!_SamePath(folder, _folder) || !_allCells.Contains(cell))
        {
            return;
        }

        _SetCells(_allCells.Where(other => !ReferenceEquals(other, cell)).ToList());
        _UpdateTexts();
        _FollowCurrent();
    }

    /// <summary>
    /// Chooses every photo shown in the grid, from Ctrl+A or the "Chọn tất cả" button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanSelectAll))]
    private void SelectAll()
    {
        if (_CanSelectAll())
        {
            _SetSelection(_cells);
        }
    }

    /// <summary>
    /// Chooses every photo of the grid that carries the "Pick" mark, from the "Chọn ảnh đã đánh dấu" button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanSelectPicked))]
    private void SelectPicked()
    {
        if (_CanSelectPicked())
        {
            _SetSelection(_cells.Where(cell => cell.IsPicked));
        }
    }

    /// <summary>
    /// Chooses no photo, from the "Bỏ chọn" button of the bar.
    /// </summary>
    [RelayCommand]
    private void ClearSelection() => _SetSelection([]);

    /// <summary>
    /// Opens the box that applies a preset to the chosen photos, from the "Áp preset" button of the bar.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanBatch))]
    private void OpenBatch()
    {
        if (!_CanBatch())
        {
            return;
        }

        BatchPresets = _presetCatalog.All.Select(preset => new ViewingBatchPreset(preset)).ToList();
        SelectedBatchPreset = null;
        BatchStrength = 100;
        IsBatchDialogOpen = true;
        _UpdateBatchDialog();
    }

    /// <summary>
    /// Closes the batch box without applying anything.
    /// </summary>
    [RelayCommand]
    private void CloseBatch() => IsBatchDialogOpen = false;

    /// <summary>
    /// Applies the preset chosen in the batch box to every chosen JPEG, in the background; the other photos are
    /// skipped and counted. The whole batch can then be undone with one click.
    /// </summary>
    /// <returns>A task that completes when the result is shown.</returns>
    [RelayCommand(CanExecute = nameof(_CanApplyBatch))]
    private async Task ApplyBatchAsync()
    {
        if (!_CanApplyBatch() || SelectedBatchPreset is not { } item)
        {
            return;
        }

        var preset = item.Preset;
        var percent = _BatchPercent;
        var paths = _SelectedPaths();
        IsBatchDialogOpen = false;
        _batchBusy = true;
        BatchMessage = string.Empty;
        _UpdateSelection();

        BatchResult? result;
        try
        {
            // An edit the editing screen is still writing must land before the batch reads it, or it would win.
            await Task.WhenAny(_editing.PendingSaves);
            result = await Task.Run(() => _presetBatch.Apply(paths, preset, percent));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            result = null;
        }

        _batchBusy = false;
        if (result is { } done)
        {
            _lastBatchPaths = paths;
            _lastBatchCount = done.Applied;
            BatchMessage = string.Format(
                CultureInfo.CurrentCulture, Strings.Viewing_BatchDone, preset.Name, done.Applied, done.Skipped, done.Failed);
            _editing.ReloadEdits(paths);
            _ = RefreshEditedAsync(paths);
        }
        else
        {
            BatchMessage = Strings.Viewing_BatchFailed;
        }

        CanUndoBatch = _presetBatch.CanUndo;
        _UpdateSelection();
    }

    /// <summary>
    /// Brings every photo of the last batch back to the edit it had before, with one click.
    /// </summary>
    /// <returns>A task that completes when the result is shown.</returns>
    [RelayCommand(CanExecute = nameof(_CanUndoBatchNow))]
    private async Task UndoBatchAsync()
    {
        if (!_CanUndoBatchNow())
        {
            return;
        }

        var paths = _lastBatchPaths;
        var count = _lastBatchCount;
        _batchBusy = true;
        _UpdateSelection();

        bool undone;
        try
        {
            await Task.WhenAny(_editing.PendingSaves);
            await Task.Run(_presetBatch.UndoLast);
            undone = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            undone = false;
        }

        _batchBusy = false;
        BatchMessage = undone
            ? string.Format(CultureInfo.CurrentCulture, Strings.Viewing_BatchUndone, count)
            : Strings.Viewing_BatchFailed;
        CanUndoBatch = _presetBatch.CanUndo;
        _editing.ReloadEdits(paths);
        _ = RefreshEditedAsync(paths);
        _UpdateSelection();
    }

    /// <summary>
    /// Hides the result of the last batch; its undo button stays while the batch can be undone.
    /// </summary>
    [RelayCommand]
    private void CloseBatchMessage() => BatchMessage = string.Empty;

    /// <summary>
    /// Opens the export box for the chosen photos, from the "Xuất" button of the bar.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanExport))]
    private void ExportSelected()
    {
        if (_CanExport())
        {
            Export.Open(_SelectedPaths());
        }
    }

    /// <summary>
    /// Tells whether every photo of the grid can be chosen.
    /// </summary>
    /// <returns><see langword="true"/> when the grid is shown and has photos.</returns>
    private bool _CanSelectAll() => !IsSingle && _cells.Count > 0;

    /// <summary>
    /// Tells whether the picked photos of the grid can be chosen.
    /// </summary>
    /// <returns><see langword="true"/> when the grid is shown and a photo in it carries the "Pick" mark.</returns>
    private bool _CanSelectPicked() => !IsSingle && _cells.Exists(cell => cell.IsPicked);

    /// <summary>
    /// Tells whether a preset can be applied to the chosen photos.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when two or more photos are chosen, the folder is not on a card, its edits can be saved
    /// and no batch is running.
    /// </returns>
    private bool _CanBatch() => SelectedCount >= 2 && !_state.OnCard && _state.CanEdit && !_batchBusy;

    /// <summary>
    /// Tells whether the batch box can apply its preset.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the box is open, a preset is chosen, a chosen photo is a JPEG and no batch runs.
    /// </returns>
    private bool _CanApplyBatch() =>
        IsBatchDialogOpen && SelectedBatchPreset is not null && _batchEditableCount > 0 && !_batchBusy;

    /// <summary>
    /// Tells whether the last batch can be undone now.
    /// </summary>
    /// <returns><see langword="true"/> when a batch can be undone and none is running.</returns>
    private bool _CanUndoBatchNow() => CanUndoBatch && !_batchBusy;

    /// <summary>
    /// Tells whether the chosen photos can be exported.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when two or more photos are chosen, the folder is not on a card and no export runs.
    /// </returns>
    private bool _CanExport() => SelectedCount >= 2 && !_state.OnCard && !Export.IsRunning;

    /// <summary>
    /// Gets the intensity of the batch box as a whole percentage from 0 to 100.
    /// </summary>
    private int _BatchPercent => (int)Math.Clamp(Math.Round(BatchStrength, MidpointRounding.AwayFromZero), 0, 100);

    /// <summary>
    /// Gets the paths of the chosen photos in grid order; the JPEG of a pair.
    /// </summary>
    /// <returns>The paths.</returns>
    private List<string> _SelectedPaths() => _cells.Where(cell => cell.IsSelected).Select(cell => cell.Path).ToList();

    /// <summary>
    /// Makes a set of cells the chosen ones.
    /// </summary>
    /// <param name="cells">The cells to choose, all among the cells shown; may be built from the current choice.</param>
    private void _SetSelection(IEnumerable<ViewingPhotoCell> cells)
    {
        var wanted = new HashSet<ViewingPhotoCell>(cells, ReferenceEqualityComparer.Instance);
        foreach (var cell in _selected)
        {
            if (!wanted.Contains(cell))
            {
                cell.IsSelected = false;
            }
        }

        _selected.Clear();
        foreach (var cell in wanted)
        {
            cell.IsSelected = true;
            _selected.Add(cell);
        }

        _UpdateSelection();
    }

    /// <summary>
    /// Drops from the choice the cells no longer shown, for example after another folder or the "picked" filter.
    /// </summary>
    private void _PruneSelection()
    {
        if (_selected.Count == 0 && _anchor is null)
        {
            return;
        }

        var shown = _cells.ToHashSet(ReferenceEqualityComparer.Instance);
        _selected.RemoveWhere(cell =>
        {
            if (shown.Contains(cell))
            {
                return false;
            }

            cell.IsSelected = false;
            return true;
        });
        if (_anchor is not null && !shown.Contains(_anchor))
        {
            _anchor = null;
        }
    }

    /// <summary>
    /// Recomputes the bar of the chosen photos: its count, the state and tooltips of its buttons, and of the
    /// selection buttons of the toolbar. Closes the batch box when fewer than two photos are left.
    /// </summary>
    private void _UpdateSelection()
    {
        SelectedCount = _selected.Count;
        SelectionText = string.Format(CultureInfo.CurrentCulture, Strings.Viewing_SelectionCount, _selected.Count);
        SelectAllHint = _cells.Count > 0 ? Strings.Viewing_SelectAllTip : Strings.Viewing_NoPhotosReason;
        SelectPickedHint = _cells.Exists(cell => cell.IsPicked) ? Strings.Viewing_SelectPickedTip : Strings.Viewing_NoPickedReason;
        BatchHint = _state.OnCard ? Strings.Viewing_OnCardReason
            : !_state.CanEdit ? Strings.Viewing_BatchReadOnlyReason
            : _batchBusy ? Strings.Viewing_BatchBusyReason
            : Strings.Viewing_BatchApplyTip;
        ExportHint = _state.OnCard ? Strings.Viewing_OnCardReason
            : Export.IsRunning ? Strings.Export_BusyReason
            : Strings.Viewing_ExportTip;
        UndoBatchHint = string.Format(CultureInfo.CurrentCulture, Strings.Viewing_BatchUndoTip, _lastBatchCount);
        if (IsBatchDialogOpen && (_selected.Count < 2 || IsSingle))
        {
            IsBatchDialogOpen = false;
        }

        SelectAllCommand.NotifyCanExecuteChanged();
        SelectPickedCommand.NotifyCanExecuteChanged();
        OpenBatchCommand.NotifyCanExecuteChanged();
        ExportSelectedCommand.NotifyCanExecuteChanged();
        UndoBatchCommand.NotifyCanExecuteChanged();
        _UpdateBatchDialog();
    }

    /// <summary>
    /// Recomputes the title, the note and the apply button of the batch box from the chosen photos.
    /// </summary>
    private void _UpdateBatchDialog()
    {
        if (!IsBatchDialogOpen)
        {
            // Nothing to show; stepping through photos alone should not walk the whole grid each time.
            ApplyBatchCommand.NotifyCanExecuteChanged();
            return;
        }

        var paths = _SelectedPaths();
        _batchEditableCount = paths.Count(path => EditRules.CanEdit(FileKinds.FromPath(path)));
        var skipped = paths.Count - _batchEditableCount;
        var culture = CultureInfo.CurrentCulture;
        BatchTitle = string.Format(culture, Strings.Viewing_BatchTitle, _batchEditableCount);
        BatchNote = skipped > 0
            ? string.Format(culture, Strings.Viewing_BatchSkipNote, skipped) + " " + Strings.Viewing_BatchNote
            : Strings.Viewing_BatchNote;
        ApplyBatchLabel = string.Format(culture, Strings.Viewing_BatchConfirm, _batchEditableCount);
        ApplyBatchHint = _batchEditableCount == 0 ? Strings.Viewing_BatchNoJpegReason
            : SelectedBatchPreset is null ? Strings.Viewing_BatchNoPresetReason
            : _batchBusy ? Strings.Viewing_BatchBusyReason
            : Strings.Viewing_BatchNote;
        ApplyBatchCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Updates the apply button when another preset is chosen in the batch box.
    /// </summary>
    /// <param name="value">The chosen preset.</param>
    partial void OnSelectedBatchPresetChanged(ViewingBatchPreset? value) => _UpdateBatchDialog();

    /// <summary>
    /// Follows the export that runs, which disables the "Xuất" button of the bar.
    /// </summary>
    /// <param name="sender">The export view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnExportPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExportViewModel.IsRunning))
        {
            _UpdateSelection();
        }
    }

    /// <summary>
    /// Tells whether the photo shown alone can be edited.
    /// </summary>
    /// <returns><see langword="true"/> when a photo is shown alone and it is not on a memory card.</returns>
    private bool _CanEdit() => IsSingle && CurrentCell is not null && !_state.OnCard;

    /// <summary>
    /// Tells whether the "Pick" mark of the photo shown alone can be changed.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when a photo is shown alone, it is not on a memory card and its folder can hold marks.
    /// </returns>
    private bool _CanPick() => IsSingle && CurrentCell is not null && !_state.OnCard && _state.CanPick;

    /// <summary>
    /// Tells whether the photo shown alone can be moved to the Recycle Bin.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when a photo is shown alone, it is not on a memory card and its drive has a Recycle Bin.
    /// </returns>
    private bool _CanDelete() => IsSingle && CurrentCell is not null && !_state.OnCard && _state.CanRecycle;

    /// <summary>
    /// Tells whether there is a photo before the current one.
    /// </summary>
    /// <returns><see langword="true"/> when a photo is shown alone and it is not the first one.</returns>
    private bool _CanGoPrevious() => IsSingle && _currentIndex > 0;

    /// <summary>
    /// Tells whether there is a photo after the current one.
    /// </summary>
    /// <returns><see langword="true"/> when a photo is shown alone and it is not the last one.</returns>
    private bool _CanGoNext() => IsSingle && _currentIndex >= 0 && _currentIndex < _cells.Count - 1;

    /// <summary>
    /// Opens the folder chosen in the tree.
    /// </summary>
    /// <param name="value">The chosen folder.</param>
    partial void OnSelectedFolderChanged(FolderNode? value)
    {
        // The user chose another folder while the tree was expanding: the new choice wins.
        if (value is not null && _revealTarget is { } target && !_SamePath(value.Path, target))
        {
            _revealTarget = null;
        }

        // Choosing again a network folder that could not be reached tries again.
        if (value is { IsPlaceholder: false } node && (!_SamePath(node.Path, _folder) || IsNetworkUnreachable))
        {
            _ = _ListAsync(node.Path, keepCells: false, photoPath: null);
        }
    }

    /// <summary>
    /// Tries again to open a folder of the tree that could not be reached, when the user clicks it while it is
    /// already the chosen one. Does nothing for a folder that is open normally.
    /// </summary>
    /// <param name="node">The clicked folder.</param>
    [RelayCommand]
    private void RetryFolder(FolderNode? node)
    {
        if (node is not { IsPlaceholder: false })
        {
            return;
        }

        if (IsNetworkUnreachable && _SamePath(node.Path, _folder))
        {
            _ = _ListAsync(node.Path, keepCells: false, photoPath: null);
        }
    }

    /// <summary>
    /// Asks for the path of a shared folder of a NAS, keeps it in the settings, puts it at the end of the tree and
    /// opens it; from the "add network location" item under the tree. No password is asked or kept: Windows signs in.
    /// </summary>
    /// <returns>A task that completes when the location is opened, or the user cancelled, or the path was wrong.</returns>
    [RelayCommand]
    private async Task AddNetworkLocationAsync()
    {
        var text = await _dialogs.PromptAsync(
            Strings.Settings_NetworkTitle, Strings.Settings_NetworkNote, Strings.Settings_NetworkPrompt, Strings.Settings_NetworkAdd);
        if (text is null)
        {
            return;
        }

        if (!NetworkPath.TryNormalize(text, out var path))
        {
            StatusMessage = Strings.Settings_NetworkInvalid;
            return;
        }

        var current = _settings.Current;
        var existing = current.NetworkLocations.FirstOrDefault(saved => NetworkPath.Same(saved, path));
        if (existing is null)
        {
            try
            {
                _settings.Save(current with { NetworkLocations = [.. current.NetworkLocations, path] });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                           or System.Security.SecurityException)
            {
                StatusMessage = string.Format(CultureInfo.CurrentCulture, Strings.Settings_SaveFailed, ex.Message);
                return;
            }
        }
        else
        {
            path = existing;
        }

        StatusMessage = string.Empty;
        _SyncNetworkRoots();
        OpenFolder(path);
    }

    /// <summary>
    /// Takes a shared folder the user added out of the settings and the tree; from the menu of its item. Nothing is
    /// deleted on the NAS.
    /// </summary>
    /// <param name="node">The network location to take out.</param>
    [RelayCommand]
    private void RemoveNetworkLocation(FolderNode? node)
    {
        if (node is not { IsNetworkLocation: true })
        {
            return;
        }

        var current = _settings.Current;
        var kept = current.NetworkLocations.Where(saved => !NetworkPath.Same(saved, node.Path)).ToList();
        if (kept.Count != current.NetworkLocations.Count)
        {
            try
            {
                _settings.Save(current with { NetworkLocations = kept });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                           or System.Security.SecurityException)
            {
                StatusMessage = string.Format(CultureInfo.CurrentCulture, Strings.Settings_SaveFailed, ex.Message);
                return;
            }
        }

        _SyncNetworkRoots();
    }

    /// <summary>
    /// Follows settings changed elsewhere, such as a network location added or removed on the settings screen.
    /// </summary>
    /// <param name="sender">The settings store.</param>
    /// <param name="e">Empty event data.</param>
    private void _OnSettingsChanged(object? sender, EventArgs e) => _uiDispatcher.Post(_SyncNetworkRoots);

    /// <summary>
    /// Makes the network locations at the end of the tree match <see cref="AppSettings.NetworkLocations"/>: removed
    /// ones go, new ones are added after the others. Does nothing before the drives are read, since they are read
    /// together with the locations.
    /// </summary>
    private void _SyncNetworkRoots()
    {
        if (!_rootsLoaded)
        {
            return;
        }

        var wanted = _settings.Current.NetworkLocations;
        foreach (var node in Roots.Where(node => node.IsNetworkLocation).ToList())
        {
            if (!wanted.Any(path => NetworkPath.Same(path, node.Path)))
            {
                if (SelectedFolder is { } selected && _IsSameOrInside(selected.Path, node.Path))
                {
                    SelectedFolder = null;
                }

                Roots.Remove(node);
            }
        }

        foreach (var path in wanted)
        {
            if (!Roots.Any(node => node.IsNetworkLocation && NetworkPath.Same(node.Path, path)))
            {
                Roots.Add(_NetworkLocationNode(path));
            }
        }
    }

    /// <summary>
    /// Builds the item of the tree of a shared folder the user added.
    /// </summary>
    /// <param name="path">The network path, as kept in the settings.</param>
    /// <returns>The item, with a placeholder child so it can be expanded.</returns>
    private FolderNode _NetworkLocationNode(string path) =>
        new(path, NetworkPath.DisplayName(path), _OnFolderExpanded) { IsNetwork = true, IsNetworkLocation = true };

    /// <summary>
    /// Tells whether a path is on the network, from its text or from the drive it is on. Runs off the user interface
    /// thread, since asking a drive for its type may take a moment.
    /// </summary>
    /// <param name="path">The full path of a folder.</param>
    /// <returns><see langword="true"/> when the path is on the network.</returns>
    private bool _IsNetwork(string path)
    {
        if (NetworkPath.LooksLikeUnc(path))
        {
            return true;
        }

        try
        {
            return _files.IsNetworkPath(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// Tells whether a folder can be read now: always for a local folder, and for a network folder when it answers
    /// within <see cref="_networkTimeout"/>. Runs off the user interface thread.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <returns>Whether the folder is on the network, and whether it can be read.</returns>
    private (bool Network, bool Reachable) _CheckReach(string path)
    {
        if (!_IsNetwork(path))
        {
            return (false, true);
        }

        try
        {
            return (true, _files.CanReach(path, _networkTimeout));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            return (true, false);
        }
    }

    /// <summary>
    /// Shows or clears the "not reachable" text on the items of the tree for a folder, among those already read.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <param name="reachable"><see langword="false"/> to show the text; <see langword="true"/> to clear it.</param>
    private void _MarkReach(string path, bool reachable)
    {
        var text = reachable ? string.Empty : Strings.Viewing_NetworkUnreachable;
        var stack = new Stack<FolderNode>(Roots);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.IsPlaceholder)
            {
                continue;
            }

            if (_SamePath(node.Path, path))
            {
                node.StatusText = text;
            }
            else if (_IsSameOrInside(path, node.Path))
            {
                foreach (var child in node.Children)
                {
                    stack.Push(child);
                }
            }
        }
    }

    /// <summary>
    /// Keeps the new order in the settings and lists the open folder again in that order, keeping the thumbnails
    /// already decoded.
    /// </summary>
    /// <param name="value">The new order.</param>
    partial void OnSortIndexChanged(int value)
    {
        if (_loadingSort)
        {
            return;
        }

        _SaveSort();
        if (_folder is not null)
        {
            _ = _ListAsync(_folder, keepCells: true, photoPath: null);
        }
    }

    /// <summary>
    /// Keeps the new direction in the settings and turns the grid around, keeping the photo shown alone and the
    /// chosen photos.
    /// </summary>
    /// <param name="value">The new direction.</param>
    partial void OnIsSortDescendingChanged(bool value)
    {
        if (_loadingSort)
        {
            return;
        }

        _SaveSort();

        // A listing still running reads the direction when it ends; a folder already listed only needs reversing.
        if (_folder is null || IsLoading)
        {
            return;
        }

        var cells = new List<ViewingPhotoCell>(_allCells);
        cells.Reverse();
        _SetCells(cells);
        _FollowCurrent();
        _Prefetch();
    }

    /// <summary>
    /// Turns the order of the grid around, from the button next to the order list.
    /// </summary>
    [RelayCommand]
    private void ToggleSortDirection() => IsSortDescending = !IsSortDescending;

    /// <summary>
    /// Keeps the order and direction of the grid in the settings; a failure to write only loses them.
    /// </summary>
    private void _SaveSort()
    {
        var current = _settings.Current;
        var sort = SortIndex == 1 ? PhotoSort.Name : PhotoSort.TakenAt;
        if (current.ViewSort == sort && current.ViewSortDescending == IsSortDescending)
        {
            return;
        }

        _SaveSettings(current with { ViewSort = sort, ViewSortDescending = IsSortDescending });
    }

    /// <summary>
    /// Works out the columns and the cell size again from the new smallest size; thumbnails on screen are decoded
    /// again when their decoding step changes.
    /// </summary>
    /// <param name="value">The new size position.</param>
    partial void OnSizeIndexChanged(int value) => _ApplyGridLayout();

    /// <summary>
    /// Builds the rows again for the new number of columns.
    /// </summary>
    /// <param name="value">The new number of columns.</param>
    partial void OnColumnCountChanged(int value)
    {
        if (!_applyingLayout)
        {
            _BuildRows();
        }
    }

    /// <summary>
    /// Sets <see cref="ColumnCount"/> and <see cref="CellSize"/> from the width of the grid and the chosen smallest
    /// size, and builds the rows again when either changed.
    /// </summary>
    /// <remarks>
    /// While the width is not known, the cells take the smallest size and the column count is kept.
    /// </remarks>
    private void _ApplyGridLayout()
    {
        var minimum = _cellSizes[Math.Clamp(SizeIndex, 0, _cellSizes.Length - 1)];
        var columns = ColumnCount;
        var size = minimum;
        if (_gridWidth > 0)
        {
            columns = Math.Max(1, (int)Math.Floor((_gridWidth + CellGap) / (minimum + CellGap)));
            size = Math.Max(1, (int)Math.Floor((_gridWidth - (CellGap * (columns - 1))) / columns));
        }

        if (columns == ColumnCount && size == CellSize)
        {
            return;
        }

        _applyingLayout = true;
        try
        {
            ColumnCount = columns;
            CellSize = size;
        }
        finally
        {
            _applyingLayout = false;
        }

        foreach (var cell in _allCells)
        {
            cell.Size = size;
        }

        _BuildRows();
    }

    /// <summary>
    /// Gets the long edge thumbnails are decoded at for the current cell size.
    /// </summary>
    /// <returns>The first step not smaller than <see cref="CellSize"/>, or the largest step for bigger cells.</returns>
    private int _DecodeEdge()
    {
        foreach (var edge in _decodeEdges)
        {
            if (edge >= CellSize)
            {
                return edge;
            }
        }

        return _decodeEdges[^1];
    }

    /// <summary>
    /// Lists the cells shown in the grid that a line segment crosses or touches, edges included.
    /// </summary>
    /// <param name="x1">The x coordinate where the segment starts.</param>
    /// <param name="y1">The y coordinate where the segment starts.</param>
    /// <param name="x2">The x coordinate where the segment ends.</param>
    /// <param name="y2">The y coordinate where the segment ends.</param>
    /// <returns>The cells hit, row by row.</returns>
    private List<ViewingPhotoCell> _CellsAlong(double x1, double y1, double x2, double y2)
    {
        var hit = new List<ViewingPhotoCell>();
        var rows = Rows;
        double size = CellSize;
        var step = size + CellGap;
        if (rows.Count == 0 || step <= 0
            || !double.IsFinite(x1) || !double.IsFinite(y1) || !double.IsFinite(x2) || !double.IsFinite(y2))
        {
            return hit;
        }

        // Only the cells inside the bounding box of the segment can be crossed; the rest is skipped.
        var firstRow = Math.Max(0, (int)Math.Floor(Math.Min(y1, y2) / step));
        var lastRow = (int)Math.Min(rows.Count - 1, Math.Floor(Math.Max(y1, y2) / step));
        var firstColumn = Math.Max(0, (int)Math.Floor(Math.Min(x1, x2) / step));
        var lastColumnLimit = Math.Floor(Math.Max(x1, x2) / step);
        for (var row = firstRow; row <= lastRow; row++)
        {
            var cells = rows[row].Cells;
            var lastColumn = (int)Math.Min(cells.Count - 1, lastColumnLimit);
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                if (_SegmentTouchesBox(x1, y1, x2, y2, column * step, row * step, size))
                {
                    hit.Add(cells[column]);
                }
            }
        }

        return hit;
    }

    /// <summary>
    /// Tells whether a line segment crosses or touches a square, by clipping the segment to it (Liang–Barsky).
    /// </summary>
    /// <param name="x1">The x coordinate where the segment starts.</param>
    /// <param name="y1">The y coordinate where the segment starts.</param>
    /// <param name="x2">The x coordinate where the segment ends.</param>
    /// <param name="y2">The y coordinate where the segment ends.</param>
    /// <param name="left">The left edge of the square.</param>
    /// <param name="top">The top edge of the square.</param>
    /// <param name="size">The length of a side of the square.</param>
    /// <returns><see langword="true"/> when some point of the segment lies in the square, edges included.</returns>
    private static bool _SegmentTouchesBox(
        double x1, double y1, double x2, double y2, double left, double top, double size)
    {
        var dx = x2 - x1;
        var dy = y2 - y1;
        var low = 0.0;
        var high = 1.0;
        return _Clip(-dx, x1 - left, ref low, ref high)
            && _Clip(dx, left + size - x1, ref low, ref high)
            && _Clip(-dy, y1 - top, ref low, ref high)
            && _Clip(dy, top + size - y1, ref low, ref high);
    }

    /// <summary>
    /// Narrows the part of a segment kept by one edge of a box, one step of Liang–Barsky clipping.
    /// </summary>
    /// <param name="p">The change of the distance to the edge per unit of the segment parameter, negated.</param>
    /// <param name="q">The distance from the start of the segment to the edge, positive inside.</param>
    /// <param name="low">The smallest segment parameter kept so far.</param>
    /// <param name="high">The largest segment parameter kept so far.</param>
    /// <returns><see langword="false"/> when nothing of the segment is left inside.</returns>
    private static bool _Clip(double p, double q, ref double low, ref double high)
    {
        if (p == 0)
        {
            // The segment runs parallel to this edge: it is kept whole or dropped whole.
            return q >= 0;
        }

        var t = q / p;
        if (p < 0)
        {
            if (t > high)
            {
                return false;
            }

            low = Math.Max(low, t);
        }
        else
        {
            if (t < low)
            {
                return false;
            }

            high = Math.Min(high, t);
        }

        return true;
    }

    /// <summary>
    /// Keeps only the cells still shown in the grid, for example after the "picked" filter changed during a drag.
    /// </summary>
    /// <param name="cells">The cells to filter.</param>
    /// <returns>The cells among <paramref name="cells"/> that are shown.</returns>
    private IEnumerable<ViewingPhotoCell> _ShownOnly(List<ViewingPhotoCell> cells)
    {
        if (cells.Count == 0)
        {
            return cells;
        }

        var shown = _cells.ToHashSet(ReferenceEqualityComparer.Instance);
        return cells.Where(shown.Contains);
    }

    /// <summary>
    /// Shows only the picked photos, or all of them again.
    /// </summary>
    /// <param name="value">The new state of the filter.</param>
    partial void OnIsPickedOnlyChanged(bool value) => _RefreshFilter();

    /// <summary>
    /// Fills the information panel when it is shown.
    /// </summary>
    /// <param name="value">The new visibility of the panel.</param>
    partial void OnIsInfoVisibleChanged(bool value) => _UpdateInfo();

    /// <summary>
    /// Reads the drives in the background and puts them at the top of the tree.
    /// </summary>
    /// <returns>A task that completes when the drives are shown.</returns>
    private async Task _LoadRootsAsync()
    {
        // Both the screen and an expanding tree may ask; the drives are read once.
        if (Interlocked.Exchange(ref _rootsStarted, 1) != 0)
        {
            return;
        }

        IReadOnlyList<(string Root, string Label, bool Network)> roots;
        try
        {
            // Asking whether a drive is ready, for its name or its type, can take a moment for network or empty card
            // drives, so they are read here too and never on the UI thread.
            roots = await Task.Run(() => _photoFolder.ListRoots()
                .Select(root => (root, _files.GetVolumeLabel(root), _IsNetwork(root)))
                .ToList()).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            roots = [];
        }

        _uiDispatcher.Post(() =>
        {
            Roots.Clear();
            foreach (var (root, label, network) in roots)
            {
                Roots.Add(new FolderNode(root, _RootName(root, label), _OnFolderExpanded) { IsDrive = true, IsNetwork = network });
            }

            // The shared folders the user added come after the drives.
            foreach (var path in _settings.Current.NetworkLocations)
            {
                Roots.Add(_NetworkLocationNode(path));
            }

            _rootsLoaded = true;
            _ContinueReveal();
        });
    }

    /// <summary>
    /// Reads the subfolders of a folder that was expanded for the first time.
    /// </summary>
    /// <param name="node">The expanded folder.</param>
    private void _OnFolderExpanded(FolderNode node) => _ = _LoadChildrenAsync(node);

    /// <summary>
    /// Reads the subfolders of a folder in the background and replaces its placeholder with them.
    /// </summary>
    /// <param name="node">The folder to fill.</param>
    /// <returns>A task that completes when the subfolders are shown.</returns>
    private async Task _LoadChildrenAsync(FolderNode node)
    {
        IReadOnlyList<string> folders;
        bool reachable;
        try
        {
            (reachable, folders) = await Task.Run(() => _ReadSubfolders(node.Path)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // A drive that was removed or a folder that vanished simply has no subfolders.
            reachable = true;
            folders = [];
        }

        _uiDispatcher.Post(() =>
        {
            if (!reachable)
            {
                // Folded back with its placeholder, so expanding or choosing it again tries again.
                node.StatusText = Strings.Viewing_NetworkUnreachable;
                node.ResetChildren();
                if (_revealTarget is { } target && _IsSameOrInside(target, node.Path))
                {
                    _revealTarget = null;
                }

                return;
            }

            node.StatusText = string.Empty;
            node.Children.Clear();
            foreach (var folder in folders)
            {
                node.Children.Add(new FolderNode(folder, _FolderName(folder), _OnFolderExpanded));
            }

            // The tree may be expanding through this folder towards the open one.
            _ContinueReveal();
        });
    }

    /// <summary>
    /// Reads the subfolders of a folder, first checking that a network folder answers. Runs off the user interface
    /// thread.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <returns>
    /// Whether the folder could be reached, and its subfolders; a network folder that does not answer or refuses
    /// access is not read and counts as not reachable.
    /// </returns>
    private (bool Reachable, IReadOnlyList<string> Folders) _ReadSubfolders(string path)
    {
        var (network, reachable) = _CheckReach(path);
        if (!reachable)
        {
            return (false, []);
        }

        try
        {
            return (true, _photoFolder.ListSubfolders(path));
        }
        catch (UnauthorizedAccessException) when (network)
        {
            return (false, []);
        }
    }

    /// <summary>
    /// Starts expanding the tree from its drive down to a folder, then chooses it. Replaces any expanding that has
    /// not finished; the folders already expanded stay so.
    /// </summary>
    /// <param name="folder">The full path of the folder that was opened.</param>
    private void _RevealFolder(string folder)
    {
        _revealTarget = folder;

        // The old choice no longer matches the open folder; the tree shows none until the new one is reached.
        if (SelectedFolder is { } selected && !_SamePath(selected.Path, folder))
        {
            SelectedFolder = null;
        }

        _ContinueReveal();
    }

    /// <summary>
    /// Goes on expanding the tree towards <see cref="_revealTarget"/> as far as the subfolders already read allow,
    /// asking for the next ones when needed. Called again each time the drives or subfolders of a folder are read.
    /// </summary>
    /// <remarks>
    /// Waits while the drives are not read or a photo opened by path is not on screen yet, so the first photo is not
    /// slowed down. A folder that is not in the tree (hidden, network, unknown drive) stops at the deepest level
    /// reached and leaves no folder chosen.
    /// </remarks>
    private void _ContinueReveal()
    {
        if (_revealTarget is not { } target || IsFirstPhotoPending)
        {
            return;
        }

        if (!_rootsLoaded)
        {
            // A folder opened before the screen asked for the drives still needs them; this runs again once read.
            _ = _LoadRootsAsync();
            return;
        }

        IEnumerable<FolderNode> level = Roots;
        while (true)
        {
            var next = level.FirstOrDefault(node => !node.IsPlaceholder && _IsSameOrInside(target, node.Path));
            if (next is null)
            {
                _revealTarget = null;
                SelectedFolder = null;
                return;
            }

            if (_SamePath(next.Path, target))
            {
                _revealTarget = null;
                SelectedFolder = next;
                return;
            }

            // Expanding reads the subfolders the first time; this method runs again once they are shown.
            next.IsExpanded = true;
            if (next.Children.Count == 1 && next.Children[0].IsPlaceholder)
            {
                return;
            }

            level = next.Children;
        }
    }

    /// <summary>
    /// Keeps the folder that was just listed as the one to open again when the app starts. Nothing is written when it
    /// is already the one kept.
    /// </summary>
    /// <param name="folder">The full path of the folder that was listed.</param>
    private void _RememberFolder(string folder)
    {
        var current = _settings.Current;
        if (current.LastViewedFolder is { } saved && _SamePath(folder, saved))
        {
            return;
        }

        _SaveSettings(current with { LastViewedFolder = folder });
    }

    /// <summary>
    /// Saves the settings with a new folder viewed last or a new order; a failure to write only loses that change.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    private void _SaveSettings(AppSettings settings)
    {
        try
        {
            _settings.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or System.Security.SecurityException)
        {
            // Not worth telling the user: the next start simply does not know about this change.
        }
    }

    /// <summary>
    /// Lists the photos of a folder and shows them as soon as the list is ready; thumbnails come later.
    /// </summary>
    /// <param name="folder">The folder to list.</param>
    /// <param name="keepCells">
    /// <see langword="true"/> to keep the cells and thumbnails of files listed before (same folder, new order), and
    /// the photo shown alone.
    /// </param>
    /// <param name="photoPath">
    /// The photo to show alone once the list is ready; <see langword="null"/> to show the grid.
    /// </param>
    /// <returns>A task that completes when the list is shown or listing failed.</returns>
    private async Task _ListAsync(string folder, bool keepCells, string? photoPath)
    {
        if (IsFirstPhotoPending)
        {
            // Another folder or order was chosen before the photo opened by path came: that folder is not wanted.
            _deferredFolder = null;
            _RunDeferred();
        }

        if (_restoringFolder is { } restoring && !_SamePath(folder, restoring))
        {
            _restoringFolder = null;
        }

        _listCancellation?.Cancel();
        _listCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _listCancellation = cancellation;
        var version = ++_listVersion;
        var sort = SortIndex == 1 ? PhotoSort.Name : PhotoSort.TakenAt;

        _folder = folder;
        _hasError = false;
        IsNetworkUnreachable = false;
        IsLoading = true;
        if (!keepCells)
        {
            _provisionalCell = null;
            _pendingPhotoPath = photoPath;
            _state = _FolderState.Unknown;
            _CloseSingle();
            CurrentCell = null;
            StatusMessage = string.Empty;
            _SetCells([]);

            // Edits and edited photos of the folder left are not needed any more.
            _edited.Clear();
        }

        _UpdateTexts();

        IReadOnlyList<PhotoItem> items;
        _FolderState state;
        var network = false;
        try
        {
            // A network folder that does not answer would hang the listing: ask first, within a time limit.
            bool reachable;
            (network, reachable) = await Task.Run(() => _CheckReach(folder), cancellation.Token);
            if (!reachable)
            {
                if (version == _listVersion)
                {
                    _ShowUnreachable(folder);
                }

                return;
            }

            // Reading the capture time of thousands of files takes a while; keep it off the user interface thread.
            items = await Task.Run(() => _photoFolder.ListAsync(folder, sort, cancellation.Token), cancellation.Token);
            state = await Task.Run(() => _ReadFolderState(folder), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (UnauthorizedAccessException) when (network)
        {
            // Windows has no sign-in for this share yet; File Explorer asks for one.
            if (version == _listVersion)
            {
                _ShowUnreachable(folder);
            }

            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            if (version == _listVersion)
            {
                IsLoading = false;
                _hasError = true;
                _pendingPhotoPath = null;
                _state = _FolderState.Unknown;
                _CloseSingle();
                CurrentCell = null;
                _SetCells([]);
                _UpdateTexts();
                _ForgetMissingLastFolder(folder);
            }

            return;
        }

        // Another folder or order was chosen while this one was being listed.
        if (version != _listVersion)
        {
            return;
        }

        var old = keepCells ? _allCells.ToDictionary(cell => cell.Path, StringComparer.Ordinal) : [];
        var cells = new List<ViewingPhotoCell>(items.Count);
        foreach (var item in items)
        {
            var cell = old.TryGetValue(item.Primary.Path, out var kept) && kept.Item == item
                ? kept
                : new ViewingPhotoCell(item, CellSize);
            cell.IsPicked = state.Picked.Contains(cell.FileName);
            cells.Add(cell);
        }

        // The library only sorts ascending; the descending order is the same list turned around.
        if (IsSortDescending)
        {
            cells.Reverse();
        }

        IsLoading = false;
        _state = state;
        _SetCells(cells);
        _UpdateTexts();
        _AfterList();
        _UpdateActions();
        _restoringFolder = null;
        _RememberFolder(folder);
        if (network)
        {
            _MarkReach(folder, reachable: true);
        }
    }

    /// <summary>
    /// Shows that the network folder being opened could not be reached or read: an empty grid with the hint to open
    /// it in File Explorer, and the "not reachable" text on its item of the tree. The folder stays the open one, so
    /// choosing it again tries again.
    /// </summary>
    /// <param name="folder">The network folder that could not be read.</param>
    private void _ShowUnreachable(string folder)
    {
        IsLoading = false;
        _hasError = false;
        IsNetworkUnreachable = true;
        _pendingPhotoPath = null;
        _restoringFolder = null;
        _state = _FolderState.Unknown;
        _CloseSingle();
        CurrentCell = null;
        _SetCells([]);
        _UpdateTexts();
        _UpdateActions();
        _MarkReach(folder, reachable: false);
    }

    /// <summary>
    /// After the folder viewed last time could not be listed at start-up: forgets that folder and opens the Pictures
    /// folder of the user instead, or shows the empty screen as when no folder was opened when there is none. Does
    /// nothing for any other folder.
    /// </summary>
    /// <param name="folder">The folder that could not be listed.</param>
    private void _ForgetMissingLastFolder(string folder)
    {
        if (_restoringFolder is not { } restoring || !_SamePath(folder, restoring))
        {
            return;
        }

        _restoringFolder = null;
        _folder = null;
        _hasError = false;
        if (_revealTarget is { } target && _SamePath(target, folder))
        {
            _revealTarget = null;
        }

        _UpdateTexts();
        if (_settings.Current.LastViewedFolder is not null)
        {
            _SaveSettings(_settings.Current with { LastViewedFolder = null });
        }

        _OpenPictures();
    }

    /// <summary>
    /// Opens the Pictures folder of the user when the system has one and it exists; otherwise the empty screen stays.
    /// </summary>
    private void _OpenPictures()
    {
        var pictures = _paths.PicturesDirectory;
        if (string.IsNullOrEmpty(pictures))
        {
            return;
        }

        bool exists;
        try
        {
            exists = _files.DirectoryExists(pictures);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            exists = false;
        }

        if (exists)
        {
            OpenFolder(pictures);
        }
    }

    /// <summary>
    /// Reads what can be done with the photos of a folder: whether it is on a card, can hold "Pick" marks and has a
    /// Recycle Bin, and which photos are picked. Runs off the user interface thread.
    /// </summary>
    /// <param name="folder">The folder that was listed.</param>
    /// <returns>The state of the folder; an action that cannot be checked counts as not allowed.</returns>
    private _FolderState _ReadFolderState(string folder)
    {
        var onCard = _Check(() => _cardGuard.IsOnCard(folder), whenFailed: true);
        var canPick = !onCard && _Check(() => _pickStore.CanWrite(folder), whenFailed: false);
        var canRecycle = !onCard && _Check(() => _recycleBin.IsAvailable(folder), whenFailed: false);
        var canEdit = !onCard && _Check(() => _editStore.CanWrite(folder), whenFailed: false);
        IReadOnlySet<string> picked;
        try
        {
            picked = _pickStore.Load(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            picked = new HashSet<string>();
        }

        return new _FolderState(picked, onCard, canPick, canRecycle, canEdit);
    }

    /// <summary>
    /// Asks a question about a folder, turning a failure to answer into a safe answer.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="whenFailed">The answer used when the question throws.</param>
    /// <returns>The answer of <paramref name="question"/>, or <paramref name="whenFailed"/>.</returns>
    private static bool _Check(Func<bool> question, bool whenFailed)
    {
        try
        {
            return question();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            return whenFailed;
        }
    }

    /// <summary>
    /// After a new list: shows the photo asked for by <see cref="OpenFolder"/>, or finds the photo shown alone at its
    /// new place, going back to the grid when it is gone.
    /// </summary>
    private void _AfterList()
    {
        if (_pendingPhotoPath is { } wanted)
        {
            _pendingPhotoPath = null;
            var index = _cells.FindIndex(cell => cell.Item.AllPaths.Any(path => _SamePath(path, wanted)));
            if (index >= 0)
            {
                _ShowPhoto(index);
            }

            return;
        }

        if (CurrentCell is not { } current)
        {
            return;
        }

        var found = _cells.FindIndex(cell => string.Equals(cell.Path, current.Path, StringComparison.Ordinal));
        if (found < 0 && ReferenceEquals(current, _provisionalCell))
        {
            // A photo opened by path may be the RAW of a pair, or spelled with another case.
            found = _cells.FindIndex(cell => cell.Item.AllPaths.Any(path => _SamePath(path, current.Path)));
        }

        _provisionalCell = null;
        if (found < 0)
        {
            _CloseSingle();
            CurrentCell = null;
            return;
        }

        if (!IsSingle)
        {
            CurrentCell = _cells[found];
            return;
        }

        // Same photo at a new place: keep the decoded image, only the position, the arrows and the neighbours change.
        _currentIndex = found;
        CurrentCell = _cells[found];
        _UpdateSingleTexts();

        // The information read for the stand-in cell may have come after it was replaced.
        _EnsureMetadata();
        _Prefetch();
    }

    /// <summary>
    /// Shows a photo opened by path alone at once, with a stand-in cell, and keeps the listing of its folder and the
    /// reading of the drives until it is on screen.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="kind">The kind of the photo.</param>
    /// <param name="folder">The folder that holds it.</param>
    private void _OpenPhotoFirst(string path, FileKind kind, string folder)
    {
        _deferredFolder = null;
        _listCancellation?.Cancel();
        _listCancellation?.Dispose();
        _listCancellation = null;
        _listVersion++;
        _pendingPhotoPath = null;
        _CloseSingle();
        CurrentCell = null;

        _folder = folder;
        _hasError = false;
        IsNetworkUnreachable = false;
        IsLoading = true;

        // Nothing may be picked or deleted until the folder of the photo is listed and checked.
        _state = _FolderState.Unknown;
        var cell = new ViewingPhotoCell(
            new PhotoItem(new FileEntry(path, 0, DateTime.MinValue), kind, null, DateTime.MinValue), CellSize);
        _provisionalCell = cell;
        _SetCells([cell]);
        _UpdateTexts();

        _deferredFolder = folder;
        IsFirstPhotoPending = true;
        _ShowPhoto(0);
    }

    /// <summary>
    /// Starts the work kept back while a photo opened by path was being decoded: listing its folder and reading the
    /// drives. Does nothing when nothing waits.
    /// </summary>
    private void _RunDeferred()
    {
        if (!IsFirstPhotoPending)
        {
            return;
        }

        IsFirstPhotoPending = false;
        var folder = _deferredFolder;
        _deferredFolder = null;
        if (folder is not null)
        {
            _ = _ListAsync(folder, keepCells: true, photoPath: null);
        }

        if (_rootsDeferred)
        {
            _rootsDeferred = false;
            _ = _LoadRootsAsync();
        }

        // The photo is on screen: the tree may now expand to its folder.
        _ContinueReveal();
    }

    /// <summary>
    /// Asks the cache to decode the two photos after the one shown alone and the one before it, at the size a new
    /// photo starts at; stops decoding ahead when no photo is shown alone.
    /// </summary>
    private void _Prefetch()
    {
        if (!IsSingle || _currentIndex < 0)
        {
            _cache.Prefetch([], null);
            _PrefetchEdited([], 0);
            return;
        }

        var paths = new List<string>(3);
        foreach (var offset in (ReadOnlySpan<int>)[1, 2, -1])
        {
            var index = _currentIndex + offset;
            if (index >= 0 && index < _cells.Count)
            {
                paths.Add(_cells[index].Path);
            }
        }

        _cache.Prefetch(paths, _FitEdge);
        _PrefetchEdited(paths, _FitEdge);
    }

    /// <summary>
    /// Applies, in the background, the saved edits of the photos decoded ahead, so stepping to one of them shows it at
    /// once. Stops the applying asked for before.
    /// </summary>
    /// <param name="paths">The full paths of the photos decoded ahead; empty to stop.</param>
    /// <param name="edge">The long edge they are decoded at.</param>
    private void _PrefetchEdited(List<string> paths, int edge)
    {
        _prefetchEditCancellation?.Cancel();
        _prefetchEditCancellation = null;
        var editable = paths.Where(_IsEditable).ToList();
        if (editable.Count == 0)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        _prefetchEditCancellation = cancellation;
        _ = _PrefetchEditedAsync(editable, edge, cancellation);
    }

    /// <summary>
    /// Waits for each photo decoded ahead in turn and applies its saved edit, keeping the result for later.
    /// </summary>
    /// <param name="paths">The full paths of the photos that can be edited, the most likely first.</param>
    /// <param name="edge">The long edge they are decoded at.</param>
    /// <param name="cancellation">Stops the work; forgotten on the user interface thread once it ends.</param>
    /// <returns>A task that completes when every photo is done or the work was stopped.</returns>
    /// <remarks>
    /// The source is not disposed: it holds no timer or wait handle, and the user interface thread may still cancel
    /// it while this ends on another thread.
    /// </remarks>
    private async Task _PrefetchEditedAsync(List<string> paths, int edge, CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        try
        {
            await Task.Run(
                async () =>
                {
                    foreach (var path in paths)
                    {
                        token.ThrowIfCancellationRequested();
                        var result = await _cache.GetAsync(path, edge, token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        _ApplyEdit(path, edge, result);
                    }
                },
                token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Another photo was shown; its neighbours are prepared instead.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Nothing prepared: the photo is decoded and edited when it is shown.
        }

        _uiDispatcher.Post(() =>
        {
            if (ReferenceEquals(_prefetchEditCancellation, cancellation))
            {
                _prefetchEditCancellation = null;
            }
        });
    }

    /// <summary>
    /// Shows the photo at a position of the grid alone, fitted to the screen, and starts decoding it.
    /// </summary>
    /// <param name="index">The position in the grid; out of range does nothing.</param>
    private void _ShowPhoto(int index)
    {
        if (index < 0 || index >= _cells.Count)
        {
            return;
        }

        var sameCell = IsSingle && index == _currentIndex;
        _currentIndex = index;
        CurrentCell = _cells[index];
        IsSingle = true;
        _UpdateSingleTexts();
        _EnsureMetadata();
        if (sameCell)
        {
            return;
        }

        // A new photo starts fitted to the screen. The previous decoding is dropped by _RequestImage once the new one
        // and the photos ahead are asked for, so fast stepping shows the latest without throwing away a neighbour.
        StatusMessage = string.Empty;
        _pendingEdge = 0;
        _wantFull = false;
        _loadedEdge = 0;
        CurrentMessage = string.Empty;
        IsFullResolution = false;
        CurrentImage = null;
        _RequestImage(prefetch: true);
    }

    /// <summary>
    /// Goes back to the grid and forgets the decoded photo.
    /// </summary>
    private void _CloseSingle()
    {
        IsFullScreen = false;
        if (!IsSingle)
        {
            return;
        }

        IsSingle = false;
        _currentIndex = -1;
        StatusMessage = string.Empty;
        _CancelImage();
        _cache.Prefetch([], null);
        _PrefetchEdited([], 0);
        _loadedEdge = 0;
        _wantFull = false;
        CurrentMessage = string.Empty;
        IsFullResolution = false;
        CurrentImage = null;
        _UpdateSingleTexts();

        // Back to the grid before the photo opened by path came: the grid needs its folder now.
        _RunDeferred();
    }

    /// <summary>
    /// Recomputes the title of the photo shown alone and the state of the arrow buttons.
    /// </summary>
    private void _UpdateSingleTexts()
    {
        PhotoTitle = IsSingle && CurrentCell is { } cell
            // The place in the folder is unknown until the folder of a photo opened by path is listed.
            ? ReferenceEquals(cell, _provisionalCell)
                ? cell.FileName
                : string.Create(_vietnamese, $"{cell.FileName} · {_currentIndex + 1}/{_cells.Count}")
            : string.Empty;
        PositionText = IsSingle && CurrentCell is { } shown && !ReferenceEquals(shown, _provisionalCell)
            ? string.Format(CultureInfo.CurrentCulture, Strings.Viewing_Position, _currentIndex + 1, _cells.Count)
            : string.Empty;
        PreviousHint = _CanGoPrevious() ? Strings.Viewing_PreviousHint : Strings.Viewing_FirstPhotoReason;
        NextHint = _CanGoNext() ? Strings.Viewing_NextHint : Strings.Viewing_LastPhotoReason;
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        FirstPhotoCommand.NotifyCanExecuteChanged();
        LastPhotoCommand.NotifyCanExecuteChanged();
        _UpdateActions();
        _UpdateInfo();
    }

    /// <summary>
    /// Recomputes the state, text and tooltips of the "Pick", delete and "Chỉnh" buttons of the photo shown alone.
    /// </summary>
    private void _UpdateActions()
    {
        var picked = IsSingle && CurrentCell is { IsPicked: true };
        PickLabel = picked ? Strings.Viewing_Picked : Strings.Viewing_Pick;
        PickHint = _state.OnCard ? Strings.Viewing_OnCardReason
            : !_state.CanPick ? Strings.Viewing_PickReadOnlyReason
            : picked ? Strings.Viewing_UnpickTip
            : Strings.Viewing_PickTip;
        DeleteHint = _state.OnCard ? Strings.Viewing_OnCardReason
            : !_state.CanRecycle ? Strings.Viewing_NoRecycleBinReason
            : Strings.Viewing_DeleteTip;
        EditHint = _state.OnCard ? Strings.Viewing_OnCardReason : Strings.Viewing_EditTip;
        TogglePickCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();

        // The bar of the chosen photos depends on the same folder state, the "Pick" marks and the single view.
        _UpdateSelection();
    }

    /// <summary>
    /// Shows only the picked cells when the filter is on, or all cells, then follows the photo shown alone.
    /// </summary>
    private void _RefreshFilter()
    {
        _cells = _Filter(_allCells);
        _BuildRows();
        _UpdateTexts();
        _FollowCurrent();
    }

    /// <summary>
    /// After the shown cells changed: keeps the photo shown alone at its new place, or shows the photo that took its
    /// place when it is no longer shown, or goes back to the grid when no photo is left.
    /// </summary>
    private void _FollowCurrent()
    {
        if (CurrentCell is not { } current)
        {
            return;
        }

        var index = _cells.IndexOf(current);
        if (!IsSingle)
        {
            if (index < 0)
            {
                CurrentCell = null;
            }

            return;
        }

        if (index >= 0)
        {
            _currentIndex = index;
            _UpdateSingleTexts();
            return;
        }

        if (_cells.Count == 0)
        {
            _CloseSingle();
            CurrentCell = null;
            return;
        }

        var next = Math.Clamp(_currentIndex, 0, _cells.Count - 1);
        _currentIndex = -1;
        _ShowPhoto(next);
    }

    /// <summary>
    /// Picks the cells shown in the grid from all listed cells, following the "picked" filter.
    /// </summary>
    /// <param name="cells">All listed cells, in grid order.</param>
    /// <returns>The cells to show; <paramref name="cells"/> itself when the filter is off.</returns>
    private List<ViewingPhotoCell> _Filter(List<ViewingPhotoCell> cells) =>
        IsPickedOnly ? cells.Where(cell => cell.IsPicked).ToList() : cells;

    /// <summary>
    /// Fills the information panel for the photo shown alone, reading the file in the background the first time.
    /// </summary>
    private void _UpdateInfo()
    {
        var version = ++_infoVersion;
        if (!IsInfoVisible || !IsSingle || CurrentCell is not { } cell)
        {
            InfoRows = [];
            return;
        }

        InfoRows = _InfoRows(cell);
        if (cell.Metadata is null)
        {
            _ = _ReadMetadataAsync(cell, version);
        }
    }

    /// <summary>
    /// Reads the information of a photo off the user interface thread, then shows it unless another photo is shown.
    /// </summary>
    /// <param name="cell">The cell of the photo.</param>
    /// <param name="version">The request number; a newer request makes this result stale.</param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _ReadMetadataAsync(ViewingPhotoCell cell, int version)
    {
        PhotoMetadata metadata;
        try
        {
            metadata = await Task.Run(() =>
            {
                using var stream = _files.OpenRead(cell.Path);
                return _metadataReader.Read(stream, cell.FileName);
            }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // A file that cannot be read simply shows the items known from the folder listing.
            metadata = new PhotoMetadata();
        }

        _uiDispatcher.Post(() =>
        {
            cell.Metadata = metadata;
            if (version == _infoVersion && ReferenceEquals(CurrentCell, cell))
            {
                InfoRows = _InfoRows(cell);
            }

            // The photo may already be shown, worked out without the size of the file.
            if (IsSingle && ReferenceEquals(CurrentCell, cell) && CurrentImage is not null)
            {
                CurrentSourceScale = _SourceScale(cell, _shownDecodedEdge, IsFullResolution);
            }
        });
    }

    /// <summary>
    /// Starts reading the information of the photo shown alone when it is not known yet and the information panel
    /// does not read it already, so its size in the file is known for <see cref="CurrentSourceScale"/>.
    /// </summary>
    private void _EnsureMetadata()
    {
        if (IsSingle && !IsInfoVisible && CurrentCell is { Metadata: null } cell)
        {
            // A version that never matches, so the hidden information panel is left empty.
            _ = _ReadMetadataAsync(cell, -1);
        }
    }

    /// <summary>
    /// Works out how many times longer the long edge of a photo in the file is than the long edge of its decoded image.
    /// </summary>
    /// <param name="cell">The cell of the photo; <see langword="null"/> when none is shown.</param>
    /// <param name="decodedEdge">The long edge of the decoded image, before any edit is applied.</param>
    /// <param name="full"><see langword="true"/> when the decoded image has every pixel of the file.</param>
    /// <returns>The ratio, at least 1; 1 when the image is whole or the size of the file is unknown.</returns>
    private static double _SourceScale(ViewingPhotoCell? cell, int decodedEdge, bool full)
    {
        if (full || decodedEdge <= 0
            || cell?.Metadata is not { Width: int width and > 0, Height: int height and > 0 })
        {
            return 1;
        }

        // The long edge is the same whichever way the photo is turned, so the orientation does not matter here.
        return Math.Max(1, (double)Math.Max(width, height) / decodedEdge);
    }

    /// <summary>
    /// Gets the long edge a photo is decoded at when it is fitted to the screen.
    /// </summary>
    private int _FitEdge => _displayEdge > 0 ? _displayEdge : _DefaultDisplayEdge;

    /// <summary>
    /// Gets the photo shown alone from the cache at the size needed now, unless the image shown or the request
    /// running already has that many pixels. A photo already in memory is shown at once.
    /// </summary>
    /// <param name="prefetch"><see langword="true"/> to also ask the cache to decode the neighbours ahead.</param>
    private void _RequestImage(bool prefetch)
    {
        if (CurrentCell is not { } cell)
        {
            return;
        }

        var wanted = _wantFull ? _FullEdge : _FitEdge;
        if (Math.Max(_loadedEdge, _pendingEdge) >= wanted)
        {
            if (prefetch)
            {
                _Prefetch();
            }

            return;
        }

        var previous = _imageCancellation;
        _imageCancellation = null;
        _pendingEdge = 0;
        var version = ++_imageVersion;
        var cancellation = new CancellationTokenSource();
        int? maxLongEdge = wanted == _FullEdge ? null : wanted;

        // The cache only takes its lock briefly here; the decoding itself runs on the thread pool.
        var path = cell.Path;
        var task = _cache.GetAsync(path, maxLongEdge, cancellation.Token);
        if (prefetch)
        {
            _Prefetch();
        }

        // Dropped only now, so a photo the old request shares with the new neighbours keeps decoding.
        previous?.Cancel();

        if (task.IsCompletedSuccessfully && _TryShowAtOnce(path, task.Result, wanted))
        {
            cancellation.Dispose();
            return;
        }

        _imageCancellation = cancellation;
        _pendingEdge = wanted;
        _ = _AwaitImageAsync(task, path, wanted, version, cancellation);
    }

    /// <summary>
    /// Shows a photo already decoded without waiting, when its edit is known: a photo that cannot be edited, an edit
    /// left as it was, or an edited version kept from before.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="result">The result of the decoder.</param>
    /// <param name="edge">The long edge that was asked for, or <see cref="_FullEdge"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the photo was shown; <see langword="false"/> when its edit must be read or applied
    /// in the background first.
    /// </returns>
    private bool _TryShowAtOnce(string path, DecodeResult result, int edge)
    {
        if (result.Image is null || !_IsEditable(path))
        {
            _ApplyImage(result, edge, edited: null);
            return true;
        }

        if (!_edited.TryGetEdit(path, out var edit))
        {
            return false;
        }

        if (edit == PhotoEdit.Default)
        {
            _ApplyImage(result, edge, edited: null);
            return true;
        }

        if (_edited.Find(path, edge, edit) is { } image)
        {
            _ApplyImage(result, edge, image);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Tells whether the editing screen can open a photo, so its saved edit is applied when it is shown.
    /// </summary>
    /// <param name="path">The full path of the photo; the JPEG of a pair.</param>
    /// <returns><see langword="true"/> for a JPEG.</returns>
    private static bool _IsEditable(string path) => EditRules.CanEdit(FileKinds.FromPath(path));

    /// <summary>
    /// Reads the saved edit of a photo and remembers it; an edit file that cannot be read counts as no edit.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <returns>The saved edit, or <see cref="PhotoEdit.Default"/> when there is none or it cannot be read.</returns>
    /// <remarks>Runs off the user interface thread.</remarks>
    private PhotoEdit _LoadEdit(string path)
    {
        // Taken before reading, so an edit read before a change was announced is not remembered after it.
        var generation = _edited.Generation;
        PhotoEdit edit;
        try
        {
            edit = _editStore.Load(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidDataException or System.Security.SecurityException)
        {
            // The original is shown; a damaged edit file is no reason to stop the user.
            edit = PhotoEdit.Default;
        }

        _edited.SetEdit(path, edit, generation);
        return edit;
    }

    /// <summary>
    /// Applies the saved edit of a photo to its decoded image, with the grain seed the editing screen uses.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="image">The decoded image.</param>
    /// <param name="edit">The edit, not <see cref="PhotoEdit.Default"/>.</param>
    /// <returns>The edited image, or <see langword="null"/> when the edit cannot be applied.</returns>
    private PixelImage? _Render(string path, PixelImage image, PhotoEdit edit)
    {
        try
        {
            return _renderer.Render(image, edit, ColorPipeline.GrainSeed(System.IO.Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // An edit the renderer refuses shows the original rather than nothing.
            return null;
        }
    }

    /// <summary>
    /// Applies the saved edit of a photo shown alone, or decoded ahead, to its decoded image, using and keeping the
    /// edited versions in memory.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="edge">The long edge that was asked for, or <see cref="_FullEdge"/>.</param>
    /// <param name="result">The result of the decoder.</param>
    /// <returns>
    /// The edited image; <see langword="null"/> when the original is to be shown: the photo cannot be edited, has no
    /// edit, or could not be decoded.
    /// </returns>
    /// <remarks>Runs off the user interface thread.</remarks>
    private PixelImage? _ApplyEdit(string path, int edge, DecodeResult result)
    {
        if (result.Image is not { } image || !_IsEditable(path))
        {
            return null;
        }

        var generation = _edited.Generation;
        var edit = _LoadEdit(path);
        if (edit == PhotoEdit.Default)
        {
            return null;
        }

        if (_edited.Find(path, edge, edit) is { } kept)
        {
            return kept;
        }

        var rendered = _Render(path, image, edit);
        if (rendered is not null)
        {
            _edited.Add(path, edge, edit, rendered, generation);
        }

        return rendered;
    }

    /// <summary>
    /// Applies the saved edit of a photo to its decoded thumbnail.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="image">The decoded thumbnail.</param>
    /// <returns>The edited thumbnail, or <paramref name="image"/> itself when there is nothing to apply.</returns>
    /// <remarks>Runs on the background thread of the thumbnail loader.</remarks>
    private PixelImage _ApplyThumbnailEdit(string path, PixelImage image)
    {
        if (!_IsEditable(path))
        {
            return image;
        }

        var edit = _LoadEdit(path);
        return edit == PhotoEdit.Default ? image : _Render(path, image, edit) ?? image;
    }

    /// <summary>
    /// Forgets the edits of photos that changed and draws them again: the photo shown alone and its neighbours, and
    /// the thumbnails on screen. Called on the user interface thread.
    /// </summary>
    /// <param name="changed">The full paths of the photos whose edit changed, compared without regard to case.</param>
    private void _RedrawEdited(HashSet<string> changed)
    {
        _edited.Forget(changed);

        var edge = _DecodeEdge();
        foreach (var cell in _allCells)
        {
            if (!changed.Contains(cell.Path))
            {
                continue;
            }

            if (cell.VisibleCount > 0)
            {
                // The old thumbnail stays until the new one replaces it, so the cell does not flash empty.
                _loader.Cancel(cell);
                _loader.Request(cell, cell.Path, edge, result => _ApplyThumbnail(cell, edge, result));
            }
            else
            {
                _loader.Cancel(cell);
                _DropThumbnail(cell);
            }
        }

        if (!IsSingle)
        {
            return;
        }

        if (CurrentCell is { } current && changed.Contains(current.Path))
        {
            // Asked again at the same size; the image shown stays until the edited one replaces it.
            _loadedEdge = 0;
            _pendingEdge = 0;
            _RequestImage(prefetch: true);
        }
        else
        {
            _Prefetch();
        }
    }

    /// <summary>
    /// Drops the decoding of the photo shown alone that is running, if any.
    /// </summary>
    private void _CancelImage()
    {
        // Disposed by the decoding itself once it ends, on the user interface thread.
        _imageCancellation?.Cancel();
        _imageCancellation = null;
        _pendingEdge = 0;
        _imageVersion++;
    }

    /// <summary>
    /// Waits off the user interface thread for the photo shown alone and applies its saved edit, then shows it unless
    /// another photo or size was asked for meanwhile.
    /// </summary>
    /// <param name="task">The request to the cache.</param>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="edge">The long edge wanted, or <see cref="_FullEdge"/> for the whole image.</param>
    /// <param name="version">The request number; a newer request makes this result stale.</param>
    /// <param name="cancellation">Cancels the request; disposed here once it ends.</param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _AwaitImageAsync(
        Task<DecodeResult> task, string path, int edge, int version, CancellationTokenSource cancellation)
    {
        DecodeResult? result = null;
        PixelImage? edited = null;
        try
        {
            var decoded = await task.ConfigureAwait(false);

            // The decoding may have been found ready, so the edit is read and applied on the thread pool explicitly.
            var token = cancellation.Token;
            edited = await Task.Run(() => _ApplyEdit(path, edge, decoded), token).ConfigureAwait(false);
            result = decoded;
        }
        catch (OperationCanceledException)
        {
            // Another photo or size was asked for; nothing to show.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            result = new DecodeResult(null, DecodeError.Corrupt);
        }

        _uiDispatcher.Post(() =>
        {
            cancellation.Dispose();
            if (version != _imageVersion || result is null)
            {
                return;
            }

            _imageCancellation = null;
            _pendingEdge = 0;
            _ApplyImage(result, edge, edited);
        });
    }

    /// <summary>
    /// Shows a decoded photo, with its saved edit applied when it has one, or the sentence that says why it cannot be
    /// shown.
    /// </summary>
    /// <param name="result">The result of the decoder.</param>
    /// <param name="edge">The long edge that was asked for, or <see cref="_FullEdge"/>.</param>
    /// <param name="edited">
    /// The decoded image with the saved edit applied, shown instead of it; <see langword="null"/> to show the decoded
    /// image as it is.
    /// </param>
    /// <remarks>
    /// Whether every pixel is shown follows the decoded image, since a crop makes the edited one smaller. The first
    /// photo opened by path, once shown or found broken, lets the kept-back start-up work run.
    /// </remarks>
    private void _ApplyImage(DecodeResult result, int edge, PixelImage? edited)
    {
        if (result.Image is not { } image)
        {
            // Asking again would fail the same way, whatever the size.
            _loadedEdge = _FullEdge;
            if (CurrentImage is null)
            {
                IsFullResolution = false;
                CurrentMessage = _SingleErrorMessage(result.Error, CurrentCell?.Item.Kind ?? FileKind.Unsupported);
            }

            // Otherwise only the sharper version failed; keep showing the one that worked.
            _RunDeferred();
            return;
        }

        // A result smaller than asked for is the whole image.
        var full = edge == _FullEdge || Math.Max(image.Width, image.Height) < edge;
        _loadedEdge = full ? _FullEdge : edge;
        _shownDecodedEdge = Math.Max(image.Width, image.Height);
        CurrentMessage = string.Empty;
        CurrentSourceScale = _SourceScale(CurrentCell, _shownDecodedEdge, full);
        IsFullResolution = full;
        CurrentImage = edited ?? image;
        _RunDeferred();
    }

    /// <summary>
    /// Replaces the listed cells, dropping thumbnails of cells that are gone, and shows those that pass the filter.
    /// </summary>
    /// <param name="cells">The new cells, in grid order.</param>
    private void _SetCells(List<ViewingPhotoCell> cells)
    {
        var kept = cells.ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var cell in _allCells.Where(cell => !kept.Contains(cell)))
        {
            _loader.Cancel(cell);
            _DropThumbnail(cell);
        }

        _allCells = cells;
        _cells = _Filter(cells);
        _BuildRows();
    }

    /// <summary>
    /// Groups the cells into rows of <see cref="ColumnCount"/> cells and forgets which rows were on screen; the view
    /// reports the new rows it builds.
    /// </summary>
    private void _BuildRows()
    {
        foreach (var row in _shownRows)
        {
            foreach (var cell in row.Cells)
            {
                cell.VisibleCount = 0;
            }
        }

        _shownRows.Clear();
        _loader.CancelAll();

        var columns = Math.Max(1, ColumnCount);
        var height = CellSize + CellGap;
        var rows = new List<ViewingRow>((_cells.Count + columns - 1) / columns);
        for (var start = 0; start < _cells.Count; start += columns)
        {
            rows.Add(new ViewingRow(_cells.GetRange(start, Math.Min(columns, _cells.Count - start)), height));
        }

        Rows = rows;
        _PruneSelection();
        _UpdateSelection();
    }

    /// <summary>
    /// Asks for the thumbnail of a cell at the decoding step of the current size, unless it already has one.
    /// </summary>
    /// <param name="cell">The cell on screen.</param>
    private void _RequestThumbnail(ViewingPhotoCell cell)
    {
        var edge = _DecodeEdge();
        if (cell.LoadedEdge == edge || (cell.LoadedEdge != 0 && cell.HasMessage))
        {
            _Touch(cell);
            return;
        }

        _loader.Request(cell, cell.Path, edge, result => _ApplyThumbnail(cell, edge, result));
    }

    /// <summary>
    /// Shows a decoded thumbnail, or the sentence that says why there is none.
    /// </summary>
    /// <param name="cell">The cell that asked.</param>
    /// <param name="edge">The long edge that was asked for.</param>
    /// <param name="result">The result of the decoder.</param>
    private void _ApplyThumbnail(ViewingPhotoCell cell, int edge, DecodeResult result)
    {
        _DropThumbnail(cell);
        cell.LoadedEdge = edge;
        var networkLost = _networkLostPhotos.TryRemove(cell.Path, out _);
        if (result.Image is { } image)
        {
            cell.Message = string.Empty;
            cell.Thumbnail = image;
            _thumbnailBytes += image.Bgra.Length;
            _thumbnailOrder.AddLast(cell.ThumbnailNode);
            _TrimThumbnails();
        }
        else
        {
            cell.Message = networkLost && result.Error == DecodeError.Corrupt
                ? Strings.Viewing_NetworkReadFailed
                : _ErrorMessage(result.Error, cell.Item.Kind);
        }
    }

    /// <summary>
    /// Finds out why a photo could not be read: when it is on the network and its folder cannot be reached now, the
    /// photo is noted so its cell tells about the connection instead of a corrupt file. Runs on the background thread
    /// of the thumbnail loader.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    private void _NoteUnreadable(string path)
    {
        var (network, reachable) = _CheckReach(_ParentFolder(path));
        if (network && !reachable)
        {
            _networkLostPhotos[path] = 0;
        }
        else
        {
            _networkLostPhotos.TryRemove(path, out _);
        }
    }

    /// <summary>
    /// Marks a cell's thumbnail as just used, so it is dropped last.
    /// </summary>
    /// <param name="cell">The cell that came on screen.</param>
    private void _Touch(ViewingPhotoCell cell)
    {
        if (cell.ThumbnailNode.List is not null)
        {
            _thumbnailOrder.Remove(cell.ThumbnailNode);
            _thumbnailOrder.AddLast(cell.ThumbnailNode);
        }
    }

    /// <summary>
    /// Removes the thumbnail of a cell and forgets its size.
    /// </summary>
    /// <param name="cell">The cell to clear.</param>
    private void _DropThumbnail(ViewingPhotoCell cell)
    {
        if (cell.ThumbnailNode.List is not null)
        {
            _thumbnailOrder.Remove(cell.ThumbnailNode);
        }

        if (cell.Thumbnail is { } image)
        {
            _thumbnailBytes -= image.Bgra.Length;
            cell.Thumbnail = null;
        }

        cell.LoadedEdge = 0;
    }

    /// <summary>
    /// Drops the oldest thumbnails of cells off screen while the thumbnails take more than the memory limit.
    /// </summary>
    private void _TrimThumbnails()
    {
        var node = _thumbnailOrder.First;
        while (_thumbnailBytes > _MaxThumbnailBytes && node is not null)
        {
            var next = node.Next;
            if (node.Value.VisibleCount == 0)
            {
                _DropThumbnail(node.Value);
            }

            node = next;
        }
    }

    /// <summary>
    /// Recomputes the title, the count and the message shown instead of the grid.
    /// </summary>
    private void _UpdateTexts()
    {
        FolderTitle = _folder ?? Strings.Viewing_NoFolder;
        Summary = _folder is null || IsLoading || _hasError || IsNetworkUnreachable ? string.Empty
            // The count keeps its Vietnamese grouping ("1.234") so the screen looks the same as before.
            : string.Format(CultureInfo.CurrentCulture, Strings.Viewing_Summary, _cells.Count.ToString("N0", _vietnamese));
        EmptyMessage = _folder is null ? Strings.Viewing_EmptyNoFolder
            : IsLoading ? Strings.Viewing_EmptyLoading
            : IsNetworkUnreachable ? Strings.Viewing_NetworkUnreachableHint
            : _hasError ? Strings.Viewing_EmptyError
            : _allCells.Count == 0 ? Strings.Viewing_EmptyNoPhotos
            : _cells.Count == 0 ? Strings.Viewing_EmptyNoPicked
            : string.Empty;
        OpenInExplorerHint = _folder is null ? Strings.Viewing_NoFolder : Strings.Viewing_OpenInExplorer;
        OpenInExplorerCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Builds the lines of the information panel from the folder listing and, once read, the information in the file.
    /// </summary>
    /// <param name="cell">The cell of the photo shown alone.</param>
    /// <returns>The lines, without the items the file does not have.</returns>
    private static List<ViewingInfoRow> _InfoRows(ViewingPhotoCell cell)
    {
        var item = cell.Item;
        var culture = CultureInfo.CurrentCulture;
        var rows = new List<ViewingInfoRow>
        {
            new(Strings.Viewing_InfoFileName, string.Join(", ", item.AllPaths.Select(_FileName))),
        };

        var folder = System.IO.Path.GetDirectoryName(item.Primary.Path);
        if (!string.IsNullOrEmpty(folder))
        {
            rows.Add(new(Strings.Viewing_InfoFolder, folder));
        }

        var size = _FileSize(item.Primary.Length);
        if (item.PairedRaw is { } raw)
        {
            size += " + " + _FileSize(raw.Length);
        }

        rows.Add(new(Strings.Viewing_InfoFileSize, size));

        if (cell.Metadata is not { } metadata)
        {
            return rows;
        }

        if (metadata.Width is int width && width > 0 && metadata.Height is int height && height > 0)
        {
            // Orientations 5 to 8 turn the photo a quarter, so it is shown with width and height swapped.
            var turned = metadata.Orientation is >= 5 and <= 8;
            rows.Add(new(
                Strings.Viewing_InfoDimensions,
                string.Format(culture, Strings.Viewing_InfoDimensionsValue, turned ? height : width, turned ? width : height)));
        }

        if (metadata.TakenAt is { } takenAt)
        {
            // The time written in the photo is shown as it is, never moved to another time zone.
            rows.Add(new(Strings.Viewing_InfoTakenAt, takenAt.ToString("G", culture)));
        }

        if (_Camera(metadata.Make, metadata.Model) is { } camera)
        {
            rows.Add(new(Strings.Viewing_InfoCamera, camera));
        }

        if (!string.IsNullOrWhiteSpace(metadata.Lens))
        {
            rows.Add(new(Strings.Viewing_InfoLens, metadata.Lens.Trim()));
        }

        if (metadata.FocalLengthMm is double focal && focal > 0)
        {
            rows.Add(new(
                Strings.Viewing_InfoFocalLength,
                string.Format(culture, Strings.Viewing_InfoFocalLengthValue, focal.ToString("0.#", culture))));
        }

        if (metadata.FNumber is double fNumber && fNumber > 0)
        {
            rows.Add(new(
                Strings.Viewing_InfoAperture,
                string.Format(culture, Strings.Viewing_InfoApertureValue, fNumber.ToString("0.#", culture))));
        }

        if (metadata.ExposureSeconds is double exposure && exposure > 0)
        {
            var text = exposure < 1
                ? string.Format(culture, Strings.Viewing_InfoExposureFraction, Math.Round(1 / exposure).ToString("0", culture))
                : string.Format(culture, Strings.Viewing_InfoExposureSeconds, exposure.ToString("0.#", culture));
            rows.Add(new(Strings.Viewing_InfoExposure, text));
        }

        if (metadata.Iso is int iso && iso > 0)
        {
            rows.Add(new(Strings.Viewing_InfoIso, iso.ToString(culture)));
        }

        return rows;
    }

    /// <summary>
    /// Writes a file size for the information panel, for example "8,2 MB".
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The size in megabytes with one decimal, or in kilobytes below one megabyte.</returns>
    private static string _FileSize(long bytes)
    {
        const double kilobyte = 1024;
        const double megabyte = kilobyte * 1024;
        var culture = CultureInfo.CurrentCulture;
        return bytes >= megabyte
            ? string.Format(culture, Strings.Viewing_InfoMegabytes, (bytes / megabyte).ToString("0.0", culture))
            : string.Format(culture, Strings.Viewing_InfoKilobytes, Math.Ceiling(bytes / kilobyte).ToString("0", culture));
    }

    /// <summary>
    /// Joins the maker and the model of a camera, without saying the maker twice when the model already starts with it.
    /// </summary>
    /// <param name="make">The maker, or <see langword="null"/>.</param>
    /// <param name="model">The model, or <see langword="null"/>.</param>
    /// <returns>The camera name, or <see langword="null"/> when both are missing.</returns>
    private static string? _Camera(string? make, string? model)
    {
        var maker = make?.Trim() ?? string.Empty;
        var name = model?.Trim() ?? string.Empty;
        if (maker.Length == 0)
        {
            return name.Length == 0 ? null : name;
        }

        if (name.Length == 0)
        {
            return maker;
        }

        return name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? name : maker + " " + name;
    }

    /// <summary>
    /// Gets the file name part of a path.
    /// </summary>
    /// <param name="path">The full path of a file.</param>
    /// <returns>The name after the last separator.</returns>
    private static string _FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>
    /// Builds the sentence shown in a cell whose file cannot be shown.
    /// </summary>
    /// <param name="error">The error of the decoder.</param>
    /// <param name="kind">The kind of the file.</param>
    /// <returns>A short sentence for the user.</returns>
    private static string _ErrorMessage(DecodeError error, FileKind kind) => error switch
    {
        DecodeError.NoEmbeddedPreview => Strings.Viewing_NoEmbeddedPreview,
        DecodeError.NotSupported => kind switch
        {
            FileKind.Raw => Strings.Viewing_RawNotSupported,
            FileKind.Heic => Strings.Viewing_HeicNotSupported,
            _ => Strings.Viewing_KindNotSupported,
        },
        _ => Strings.Viewing_Corrupt,
    };

    /// <summary>
    /// Builds the sentence shown instead of a photo opened alone that cannot be shown.
    /// </summary>
    /// <param name="error">The error of the decoder.</param>
    /// <param name="kind">The kind of the file.</param>
    /// <returns>A sentence for the user.</returns>
    private static string _SingleErrorMessage(DecodeError error, FileKind kind) =>
        error is DecodeError.Corrupt or DecodeError.None
            ? Strings.Viewing_SingleCorrupt
            : _ErrorMessage(error, kind);

    /// <summary>
    /// Builds the name of a drive shown in the tree, for example "Windows (C:)", or "Ổ C:" when it has no name.
    /// </summary>
    /// <param name="root">The root folder of the drive.</param>
    /// <param name="label">The name of the drive, or an empty string when it has none.</param>
    /// <returns>The name shown in the tree.</returns>
    private static string _RootName(string root, string label)
    {
        var trimmed = root.TrimEnd('\\', '/');
        if (trimmed.Length == 0)
        {
            return root;
        }

        return string.IsNullOrWhiteSpace(label)
            ? string.Format(CultureInfo.CurrentCulture, Strings.Viewing_DriveName, trimmed)
            : string.Format(CultureInfo.CurrentCulture, Strings.Viewing_DriveLabeled, label, trimmed);
    }

    /// <summary>
    /// Gets the last part of a folder path.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <returns>The folder name, or the whole path when it has no separator.</returns>
    private static string _FolderName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var name = trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
        return name.Length == 0 ? path : name;
    }

    /// <summary>
    /// Gets the folder that holds a file, accepting both <c>\</c> and <c>/</c> as separators whatever the system.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>
    /// The folder, keeping the trailing separator of a drive root such as <c>C:\</c>; <paramref name="path"/> itself
    /// when it has no separator.
    /// </returns>
    private static string _ParentFolder(string path)
    {
        // Path.GetDirectoryName only knows the separators of the system it runs on.
        var index = path.LastIndexOfAny(['\\', '/']);
        if (index < 0)
        {
            return path;
        }

        var folder = path[..index];
        return folder.Length == 0 || folder.EndsWith(':') ? path[..(index + 1)] : folder;
    }

    /// <summary>
    /// Compares two folder paths, ignoring case and trailing separators.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both name the same folder.</returns>
    private static bool _SamePath(string first, string? second) =>
        second is not null
        && string.Equals(
            first.Replace('\\', '/').TrimEnd('/'),
            second.Replace('\\', '/').TrimEnd('/'),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells whether a folder is another folder or lies somewhere below it, ignoring case and trailing separators.
    /// </summary>
    /// <param name="path">The folder to place.</param>
    /// <param name="ancestor">The folder that may hold it.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="path"/> is <paramref name="ancestor"/> or one of its subfolders.
    /// </returns>
    private static bool _IsSameOrInside(string path, string ancestor)
    {
        var inner = path.Replace('\\', '/').TrimEnd('/');
        var outer = ancestor.Replace('\\', '/').TrimEnd('/');
        return string.Equals(inner, outer, StringComparison.OrdinalIgnoreCase)
               || inner.StartsWith(outer + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What can be done with the photos of the open folder, read once per listing.
    /// </summary>
    /// <param name="Picked">The file names of the picked photos, compared without regard to case.</param>
    /// <param name="OnCard">Whether the folder is on a memory card, so its photos are view-only.</param>
    /// <param name="CanPick">Whether "Pick" marks can be saved in the folder.</param>
    /// <param name="CanRecycle">Whether the drive of the folder has a Recycle Bin.</param>
    /// <param name="CanEdit">Whether edits, and so presets applied to a batch, can be saved in the folder.</param>
    private sealed record _FolderState(
        IReadOnlySet<string> Picked, bool OnCard, bool CanPick, bool CanRecycle, bool CanEdit)
    {
        /// <summary>
        /// Gets the state used while a folder is being listed: nothing picked and nothing allowed.
        /// </summary>
        public static _FolderState Unknown { get; } = new(new HashSet<string>(), false, false, false, false);
    }

    /// <summary>
    /// Runs the actions posted through another dispatcher one at a time, so thumbnail results never overlap even with
    /// a dispatcher that runs them at once on the thread that posts.
    /// </summary>
    private sealed class _SerialDispatcher : IUiDispatcher
    {
        private readonly IUiDispatcher _inner;
        private readonly Lock _gate = new();

        /// <summary>
        /// Creates a dispatcher that posts through another one.
        /// </summary>
        /// <param name="inner">The dispatcher of the user interface thread.</param>
        public _SerialDispatcher(IUiDispatcher inner) => _inner = inner;

        /// <inheritdoc/>
        public void Post(Action action) => _inner.Post(() =>
        {
            lock (_gate)
            {
                action();
            }
        });
    }

    /// <summary>
    /// Decodes thumbnails through another decoder, then hands each decoded image to a function that applies the saved
    /// edit of the photo, still on the background thread.
    /// </summary>
    private sealed class _EditedDecoder : IImageDecoder
    {
        private readonly IImageDecoder _inner;
        private readonly Func<string, PixelImage, PixelImage> _apply;
        private readonly Action<string> _onUnreadable;

        /// <summary>
        /// Creates a decoder in front of another one.
        /// </summary>
        /// <param name="inner">Decodes the files.</param>
        /// <param name="apply">
        /// Gets the image to show from the path of the photo and its decoded image; may return the image itself.
        /// </param>
        /// <param name="onUnreadable">
        /// Called, still on the background thread, with the path of a photo that could not be read, so the reason can
        /// be found out before the result reaches the user interface thread.
        /// </param>
        public _EditedDecoder(
            IImageDecoder inner, Func<string, PixelImage, PixelImage> apply, Action<string> onUnreadable)
        {
            _inner = inner;
            _apply = apply;
            _onUnreadable = onUnreadable;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// A file that cannot be read, including one whose read fails with an I/O error, is reported as
        /// <see cref="DecodeError.Corrupt"/> after the reason was checked.
        /// </remarks>
        public async Task<DecodeResult> DecodeAsync(string path, int? maxLongEdge, CancellationToken ct)
        {
            DecodeResult result;
            try
            {
                result = await _inner.DecodeAsync(path, maxLongEdge, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The loader shows this as a corrupt file too; a share that went away usually fails this way.
                result = new DecodeResult(null, DecodeError.Corrupt);
            }

            if (result.Image is not { } image)
            {
                if (result.Error == DecodeError.Corrupt)
                {
                    ct.ThrowIfCancellationRequested();
                    _onUnreadable(path);
                }

                return result;
            }

            // The cell may have been scrolled away while decoding; applying the edit would be wasted.
            ct.ThrowIfCancellationRequested();
            var shown = _apply(path, image);
            return ReferenceEquals(shown, image) ? result : new DecodeResult(shown, result.Error);
        }
    }

    /// <summary>
    /// The saved edits read last, by photo, and a few photos shown alone or decoded ahead with their edit applied,
    /// keyed by photo, long edge and edit. Every member can be called from any thread.
    /// </summary>
    /// <remarks>
    /// <see cref="Generation"/> changes whenever edits are forgotten, so a value read before is not kept after.
    /// </remarks>
    private sealed class _EditedImages
    {
        /// <summary>
        /// The most edited photos kept: the one shown, its neighbours and the ones just left.
        /// </summary>
        private const int _MaxImages = 6;

        /// <summary>
        /// The largest total size of the edited photos kept, in bytes; the newest one is always kept.
        /// </summary>
        private const long _MaxBytes = 384L * 1024 * 1024;

        private readonly Lock _gate = new();
        private readonly Dictionary<string, PhotoEdit> _edits = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The edited photos, used the longest time ago first.
        /// </summary>
        private readonly LinkedList<_Entry> _images = new();

        private long _bytes;
        private int _generation;

        /// <summary>
        /// Gets the number that changes each time edits are forgotten.
        /// </summary>
        public int Generation => Volatile.Read(ref _generation);

        /// <summary>
        /// Gets the edit of a photo read last, if it is still known.
        /// </summary>
        /// <param name="path">The full path of the photo.</param>
        /// <param name="edit">The edit read last; <see cref="PhotoEdit.Default"/> when unknown.</param>
        /// <returns><see langword="true"/> when the edit is known.</returns>
        public bool TryGetEdit(string path, out PhotoEdit edit)
        {
            lock (_gate)
            {
                if (_edits.TryGetValue(path, out var known))
                {
                    edit = known;
                    return true;
                }
            }

            edit = PhotoEdit.Default;
            return false;
        }

        /// <summary>
        /// Remembers the edit read for a photo, unless edits were forgotten since it was read.
        /// </summary>
        /// <param name="path">The full path of the photo.</param>
        /// <param name="edit">The edit read.</param>
        /// <param name="generation">The value of <see cref="Generation"/> before reading.</param>
        public void SetEdit(string path, PhotoEdit edit, int generation)
        {
            lock (_gate)
            {
                if (generation == _generation)
                {
                    _edits[path] = edit;
                }
            }
        }

        /// <summary>
        /// Gets a photo with its edit applied, kept from before, and marks it as just used.
        /// </summary>
        /// <param name="path">The full path of the photo.</param>
        /// <param name="edge">The long edge it was decoded at, or the value that stands for every pixel.</param>
        /// <param name="edit">The edit applied.</param>
        /// <returns>The edited photo, or <see langword="null"/> when it is not kept.</returns>
        public PixelImage? Find(string path, int edge, PhotoEdit edit)
        {
            var key = new _Key(path, edge, edit);
            lock (_gate)
            {
                for (var node = _images.First; node is not null; node = node.Next)
                {
                    if (node.Value.Key == key)
                    {
                        _images.Remove(node);
                        _images.AddLast(node);
                        return node.Value.Image;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Keeps a photo with its edit applied, unless edits were forgotten since the edit was read, then drops the
        /// photos used the longest time ago beyond the limits.
        /// </summary>
        /// <param name="path">The full path of the photo.</param>
        /// <param name="edge">The long edge it was decoded at, or the value that stands for every pixel.</param>
        /// <param name="edit">The edit applied.</param>
        /// <param name="image">The edited photo.</param>
        /// <param name="generation">The value of <see cref="Generation"/> before the edit was read.</param>
        public void Add(string path, int edge, PhotoEdit edit, PixelImage image, int generation)
        {
            var key = new _Key(path, edge, edit);
            lock (_gate)
            {
                if (generation != _generation || _images.Any(entry => entry.Key == key))
                {
                    return;
                }

                _images.AddLast(new _Entry(key, image));
                _bytes += image.Bgra.LongLength;
                while (_images.Count > 1 && (_images.Count > _MaxImages || _bytes > _MaxBytes))
                {
                    _bytes -= _images.First!.Value.Image.Bgra.LongLength;
                    _images.RemoveFirst();
                }
            }
        }

        /// <summary>
        /// Forgets the edits and edited photos of some photos, whose edit changed.
        /// </summary>
        /// <param name="paths">The full paths of the photos, compared without regard to case.</param>
        public void Forget(HashSet<string> paths)
        {
            lock (_gate)
            {
                _generation++;
                foreach (var path in paths)
                {
                    _edits.Remove(path);
                }

                var node = _images.First;
                while (node is not null)
                {
                    var next = node.Next;
                    if (paths.Contains(node.Value.Key.Path))
                    {
                        _bytes -= node.Value.Image.Bgra.LongLength;
                        _images.Remove(node);
                    }

                    node = next;
                }
            }
        }

        /// <summary>
        /// Forgets every edit and edited photo, for example when another folder is opened.
        /// </summary>
        public void Clear()
        {
            lock (_gate)
            {
                _generation++;
                _edits.Clear();
                _images.Clear();
                _bytes = 0;
            }
        }

        /// <summary>
        /// Identifies an edited photo.
        /// </summary>
        /// <param name="Path">The full path of the photo.</param>
        /// <param name="Edge">The long edge it was decoded at.</param>
        /// <param name="Edit">The edit applied.</param>
        private readonly record struct _Key(string Path, int Edge, PhotoEdit Edit);

        /// <summary>
        /// One edited photo kept in memory.
        /// </summary>
        /// <param name="Key">The photo, size and edit.</param>
        /// <param name="Image">The edited photo.</param>
        private sealed record _Entry(_Key Key, PixelImage Image);
    }
}
