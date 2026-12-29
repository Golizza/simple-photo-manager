using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// State of the editing screen: the photo being edited, its ten sliders, undo and redo, the original shown while held,
/// and saving the edit on its own.
/// </summary>
/// <remarks>
/// <para>
/// The photo is decoded at the size shown on screen, never above 1920 px on its long edge. Every change is rendered on
/// a background thread; while one render runs, only the newest change waits, so dragging a slider never queues old
/// values and an older result never replaces a newer one.
/// </para>
/// <para>
/// One drag of a slider, from press to release, is one undo step: the view calls <see cref="BeginChange"/> and
/// <see cref="EndChange"/> around it. The edit is saved 300 ms after the last change and at once when the photo is
/// left.
/// </para>
/// <para>
/// The preset strip shows every preset on a small copy of the photo, made on a background thread and dropped when
/// another photo is opened. A preset is applied at the intensity of the strip, always scaled from the preset itself,
/// so dragging the intensity never compounds. Preset files are written only through <see cref="INewFiles"/>.
/// </para>
/// </remarks>
public sealed partial class EditingViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// A photo number no opened photo ever has, for results that belong to no photo on screen.
    /// </summary>
    private const int _NoPhotoVersion = -1;

    /// <summary>
    /// The longest edge the photo is decoded and rendered at while editing (docs/architecture.md §11).
    /// </summary>
    private const int _MaxPreviewEdge = 1920;

    /// <summary>
    /// The smallest number of rows a band of the parallel colour pass gets, so tiny images are not split.
    /// </summary>
    private const int _MinRowsPerBand = 32;

    /// <summary>
    /// How small the stage must become, against the size the photo was decoded at, before it is decoded again smaller.
    /// </summary>
    private const double _ShrinkRatio = 0.75;

    /// <summary>
    /// The smallest side of the crop frame, as a fraction of the frame of the photo, so it never collapses.
    /// </summary>
    private const double _MinCropFraction = 0.01;

    /// <summary>
    /// The number of decimals the crop frame is kept at, so turning it four times gives back exactly the same values.
    /// </summary>
    private const int _CropDecimals = 9;

    /// <summary>
    /// The largest straighten angle either way, in degrees (docs/requirement.md §4.3).
    /// </summary>
    private const double _MaxStraighten = 15.0;

    /// <summary>
    /// How long to wait after the last change before the edit is saved.
    /// </summary>
    private static readonly TimeSpan _autoSaveDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// How long to wait before each new try of the edits that could not be saved over the network; the last one
    /// repeats until they are saved.
    /// </summary>
    private static readonly TimeSpan[] _retryDelays =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    /// <summary>
    /// The whole frame of the photo, the crop of a photo that is not cropped.
    /// </summary>
    private static readonly NormalizedRect _wholeFrame = new(0, 0, 1, 1);

    /// <summary>
    /// The long edge of the small copy of the photo the preset previews are made from.
    /// </summary>
    private const int _ThumbnailEdge = 240;

    /// <summary>
    /// The intensity a preset is applied at until the user drags the intensity slider.
    /// </summary>
    private const int _FullStrength = 100;

    /// <summary>
    /// The name of an exported preset file without its extension; a taken name gets "_1", "_2" and so on.
    /// </summary>
    private const string _PresetFileStem = "presets-spm";

    /// <summary>
    /// The extension of an exported preset file.
    /// </summary>
    private const string _PresetFileExtension = ".json";

    /// <summary>
    /// The largest preset file read on import; anything larger is not a preset file of this app.
    /// </summary>
    private const long _MaxPresetFileBytes = 1024 * 1024;

    /// <summary>
    /// How many free names are tried for an exported file before giving up.
    /// </summary>
    private const int _MaxExportNames = 1000;

    private readonly IEditStore _editStore;
    private readonly IPhotoRenderer _renderer;
    private readonly ImageCache _cache;
    private readonly IPhotoFolder _photoFolder;
    private readonly ICardGuard _cardGuard;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly IPresetCatalog _presetCatalog;
    private readonly IDialogs _dialogs;
    private readonly IReadOnlyFiles _files;
    private readonly INewFiles _newFiles;
    private readonly IOriginalSaver _originalSaver;

    /// <summary>
    /// The photos whose edit was written since the viewing screen asked last, compared without regard to case.
    /// </summary>
    private readonly HashSet<string> _changedPhotos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Guards <see cref="_changedPhotos"/>, which the viewing screen may read from another thread.
    /// </summary>
    private readonly Lock _changedGate = new();

    /// <summary>
    /// The undo history of every photo edited in this session, by full path.
    /// </summary>
    private readonly Dictionary<string, EditHistory> _histories = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The edits of photos on the network whose save failed, by full path, kept until a later try saves them or the
    /// app closes. Only touched on the user interface thread.
    /// </summary>
    private readonly Dictionary<string, PhotoEdit> _unsaved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The number of tries of <see cref="_unsaved"/> made since it was last empty; picks the wait in
    /// <see cref="_retryDelays"/>.
    /// </summary>
    private int _retryAttempt;

    /// <summary>
    /// Set while a try of <see cref="_unsaved"/> waits or runs, so a new failure does not plan a second one.
    /// </summary>
    private bool _retryPlanned;

    /// <summary>
    /// The number of the last write added to the save chain.
    /// </summary>
    private long _saveSequence;

    /// <summary>
    /// The number of the newest write still queued for each photo, by full path; a result of an older write does not
    /// decide whether the photo is unsaved.
    /// </summary>
    private readonly Dictionary<string, long> _lastSaveOfPhoto = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Guards <see cref="_pendingRender"/> and <see cref="_rendering"/>, shared with the render thread.
    /// </summary>
    private readonly Lock _renderGate = new();

    /// <summary>
    /// Pixel buffers of replaced results, reused by the render thread so dragging does not allocate a new image per
    /// frame.
    /// </summary>
    private readonly ConcurrentBag<byte[]> _freeBuffers = [];

    private readonly EditingSlider _exposure;
    private readonly EditingSlider _contrast;
    private readonly EditingSlider _highlights;
    private readonly EditingSlider _shadows;
    private readonly EditingSlider _warmth;
    private readonly EditingSlider _tint;
    private readonly EditingSlider _saturation;
    private readonly EditingSlider _fade;
    private readonly EditingSlider _vignette;
    private readonly EditingSlider _grain;
    private readonly EditingSlider _straighten;

    /// <summary>
    /// The geometry being changed in crop mode; <see langword="null"/> outside crop mode. The edit itself only takes it
    /// on "Xong".
    /// </summary>
    private GeometrySettings? _cropDraft;

    /// <summary>
    /// Whether the user changed anything since crop mode was opened, so "Xong" without a change adds no undo step.
    /// </summary>
    private bool _cropChanged;

    /// <summary>
    /// The paths of the photos ← and → step through: the editable photos of the folder, plus the one opened.
    /// </summary>
    private List<string> _paths = [];

    private int _index = -1;
    private int _photoVersion;
    private CancellationTokenSource? _photoCancellation;
    private FileKind _kind = FileKind.Unsupported;
    private uint _grainSeed;

    // What the folder of the photo allows; known once _stateLoaded is set.
    private bool _stateLoaded;
    private bool _onCard;
    private bool _canWrite;
    private bool _canSaveOriginal;
    private bool _hasBackup;

    /// <summary>
    /// Set while the photo file is being written by "Lưu vào ảnh gốc" or "Khôi phục ảnh gốc"; the sliders are locked
    /// meanwhile, so no edit is saved over the default the save leaves.
    /// </summary>
    private bool _originalBusy;

    private EditHistory? _history;
    private PhotoEdit _edit = PhotoEdit.Default;

    /// <summary>
    /// The edit known to be in the edit file; <see langword="null"/> when unknown, so the next save always writes.
    /// </summary>
    private PhotoEdit? _savedEdit;

    private bool _inGesture;
    private int _saveVersion;

    /// <summary>
    /// The saves in the order they were asked for; each one starts when the one before it is done.
    /// </summary>
    private Task _saveChain = Task.CompletedTask;

    private PixelImage? _source;
    private PixelImage? _rendered;
    private bool _sourceIsWhole;
    private int _requestedEdge;
    private int _viewportEdge;
    private int _renderVersion;
    private int _shownRenderVersion;

    // Shared with the render thread under _renderGate.
    private _RenderRequest? _pendingRender;
    private bool _rendering;

    // Only touched by the render thread: the photo after the geometry step, kept while only colours change.
    private PixelImage? _baseSource;
    private GeometrySettings? _baseGeometry;
    private PixelImage? _base;

    private bool _disposed;

    /// <summary>
    /// The preset last applied from the strip, kept while the photo still shows it at the intensity of the strip, so
    /// it stays the one in use even when its intensity is 0.
    /// </summary>
    private Guid? _appliedPresetId;

    /// <summary>
    /// The preset being renamed in the name box; <see langword="null"/> when the box names a new preset.
    /// </summary>
    private Guid? _renamingPresetId;

    /// <summary>
    /// Set while the view model moves the intensity slider itself, so the move is not taken as a drag.
    /// </summary>
    private bool _settingStrength;

    /// <summary>
    /// Set while a change of the preset catalog or a preset file runs in the background, so a second click waits.
    /// </summary>
    private bool _presetBusy;

    // The small copy of the photo the preset previews are made from, and the geometry the previews show.
    private bool _thumbnailRequested;
    private PixelImage? _thumbnailSource;
    private GeometrySettings? _thumbnailGeometry;
    private int _thumbnailVersion;

    /// <summary>
    /// The items whose preview is being made, so a second request does not make it again.
    /// </summary>
    private readonly HashSet<EditingPreset> _thumbnailPending = [];

    /// <summary>
    /// Creates the view model. Nothing is read until a photo is opened.
    /// </summary>
    /// <param name="editStore">Reads and writes the edit of a photo next to it.</param>
    /// <param name="renderer">Applies the geometry of an edit.</param>
    /// <param name="cache">Decodes the photo at the size shown, sharing photos already decoded by the viewing screen.</param>
    /// <param name="photoFolder">Lists the photos of the folder when the screen is opened without that list.</param>
    /// <param name="cardGuard">Tells whether a photo is on a memory card, where it is view-only.</param>
    /// <param name="uiDispatcher">Moves work coming from other threads to the user interface thread.</param>
    /// <param name="timeProvider">Waits before saving.</param>
    /// <param name="presetCatalog">The built-in and user-made presets of the strip.</param>
    /// <param name="dialogs">Asks before a preset is deleted and lets the user choose the folder of a preset file.</param>
    /// <param name="files">Reads a preset file on import and checks which export names are taken.</param>
    /// <param name="newFiles">Writes an exported preset file, never over an existing file.</param>
    /// <param name="export">The export box and progress, shared with the viewing screen.</param>
    /// <param name="originalSaver">Writes the edit into the photo file and brings the first original back.</param>
    public EditingViewModel(
        IEditStore editStore,
        IPhotoRenderer renderer,
        ImageCache cache,
        IPhotoFolder photoFolder,
        ICardGuard cardGuard,
        IUiDispatcher uiDispatcher,
        TimeProvider timeProvider,
        IPresetCatalog presetCatalog,
        IDialogs dialogs,
        IReadOnlyFiles files,
        INewFiles newFiles,
        ExportViewModel export,
        IOriginalSaver originalSaver)
    {
        _originalSaver = originalSaver;
        _editStore = editStore;
        _renderer = renderer;
        _cache = cache;
        _photoFolder = photoFolder;
        _cardGuard = cardGuard;
        _uiDispatcher = uiDispatcher;
        _timeProvider = timeProvider;
        _presetCatalog = presetCatalog;
        _dialogs = dialogs;
        _files = files;
        _newFiles = newFiles;
        Export = export;
        Export.PropertyChanged += _OnExportPropertyChanged;

        // Ranges and steps of docs/requirement.md §4.3.
        _exposure = new EditingSlider(Strings.Editing_Exposure, -2, 2, 0.05, 2, true, _OnSliderChanged);
        _contrast = new EditingSlider(Strings.Editing_Contrast, -100, 100, 1, 0, true, _OnSliderChanged);
        _highlights = new EditingSlider(Strings.Editing_Highlights, -100, 100, 1, 0, true, _OnSliderChanged);
        _shadows = new EditingSlider(Strings.Editing_Shadows, -100, 100, 1, 0, true, _OnSliderChanged);
        _warmth = new EditingSlider(Strings.Editing_Warmth, -100, 100, 1, 0, true, _OnSliderChanged);
        _tint = new EditingSlider(Strings.Editing_Tint, -100, 100, 1, 0, true, _OnSliderChanged);
        _saturation = new EditingSlider(Strings.Editing_Saturation, -100, 100, 1, 0, true, _OnSliderChanged);
        _fade = new EditingSlider(Strings.Editing_Fade, 0, 100, 1, 0, false, _OnSliderChanged);
        _vignette = new EditingSlider(Strings.Editing_Vignette, 0, 100, 1, 0, false, _OnSliderChanged);
        _grain = new EditingSlider(Strings.Editing_Grain, 0, 100, 1, 0, false, _OnSliderChanged);
        Sliders = [_exposure, _contrast, _highlights, _shadows, _warmth, _tint, _saturation, _fade, _vignette, _grain];
        _straighten = new EditingSlider(
            Strings.Editing_Straighten, -_MaxStraighten, _MaxStraighten, 0.1, 1, true, _OnStraightenChanged);
        CropAspects =
        [
            new CropAspectOption(CropAspect.Free, Strings.Editing_AspectFree, _SelectAspect),
            new CropAspectOption(CropAspect.Original, Strings.Editing_AspectOriginal, _SelectAspect),
            new CropAspectOption(CropAspect.Square, Strings.Editing_AspectSquare, _SelectAspect),
            new CropAspectOption(CropAspect.Ratio4x5, Strings.Editing_Aspect4x5, _SelectAspect),
            new CropAspectOption(CropAspect.Ratio3x2, Strings.Editing_Aspect3x2, _SelectAspect),
            new CropAspectOption(CropAspect.Ratio16x9, Strings.Editing_Aspect16x9, _SelectAspect),
            new CropAspectOption(CropAspect.Ratio9x16, Strings.Editing_Aspect9x16, _SelectAspect),
        ];
        _SyncPresets();
        _UpdateState();
    }

    /// <summary>
    /// Gets the ten adjustment sliders, in the order of docs/requirement.md §4.3.
    /// </summary>
    public IReadOnlyList<EditingSlider> Sliders { get; }

    /// <summary>
    /// Gets the sliders of the "Ánh sáng" group of the editing column: exposure, contrast, highlights and shadows.
    /// </summary>
    public IReadOnlyList<EditingSlider> LightSliders => [_exposure, _contrast, _highlights, _shadows];

    /// <summary>
    /// Gets the sliders of the "Màu sắc" group of the editing column: warmth, tint and saturation.
    /// </summary>
    public IReadOnlyList<EditingSlider> ColorSliders => [_warmth, _tint, _saturation];

    /// <summary>
    /// Gets the sliders of the "Hiệu ứng" group of the editing column: fade, vignette and grain.
    /// </summary>
    public IReadOnlyList<EditingSlider> EffectSliders => [_fade, _vignette, _grain];

    /// <summary>
    /// Gets the straighten slider of crop mode, −15.0° to +15.0° in steps of 0.1°.
    /// </summary>
    public EditingSlider StraightenSlider => _straighten;

    /// <summary>
    /// Gets the seven crop shapes of crop mode, in the order of docs/requirement.md §4.3.
    /// </summary>
    public IReadOnlyList<CropAspectOption> CropAspects { get; }

    /// <summary>
    /// Gets a value indicating whether crop mode is open: the whole photo is shown with the crop frame over it, and the
    /// changes are only kept on "Xong".
    /// </summary>
    [ObservableProperty]
    public partial bool IsCropping { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the light group of the editing column is open. It stays as set while the
    /// app runs, also when another photo is opened, and is never saved to the settings.
    /// </summary>
    [ObservableProperty]
    public partial bool IsLightGroupExpanded { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the colour group of the editing column is open. It stays as set while the
    /// app runs, also when another photo is opened, and is never saved to the settings.
    /// </summary>
    [ObservableProperty]
    public partial bool IsColorGroupExpanded { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the effects group of the editing column is open. It stays as set while
    /// the app runs, also when another photo is opened, and is never saved to the settings.
    /// </summary>
    [ObservableProperty]
    public partial bool IsEffectsGroupExpanded { get; set; } = true;

    /// <summary>
    /// Gets the crop frame in crop mode, as fractions of the image shown (the photo turned and straightened, not yet
    /// cropped).
    /// </summary>
    [ObservableProperty]
    public partial NormalizedRect CropRect { get; private set; } = new(0, 0, 1, 1);

    /// <summary>
    /// Gets the width-to-height ratio the crop frame keeps, measured in the fractions of <see cref="CropRect"/>; 0 when
    /// the crop is free.
    /// </summary>
    [ObservableProperty]
    public partial double CropRatio { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Cắt, xoay" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string CropHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Ngang/dọc" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string FlipAspectHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the export box and the progress of the export, shared with the viewing screen.
    /// </summary>
    public ExportViewModel Export { get; }

    /// <summary>
    /// Gets the tooltip of the "Xuất" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string ExportHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the label of the "Lưu vào ảnh gốc" button: "Đang lưu…" while the photo file is being written.
    /// </summary>
    [ObservableProperty]
    public partial string SaveOriginalLabel { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Lưu vào ảnh gốc" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SaveOriginalHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Khôi phục ảnh gốc" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string RestoreOriginalHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the edits still being written, in order; completes when the last one asked for is on disk.
    /// </summary>
    internal Task PendingSaves => _saveChain;

    /// <summary>
    /// Gets the number of photos whose edit could not be saved over the network and is kept in memory.
    /// </summary>
    public int UnsavedCount => _unsaved.Count;

    /// <summary>
    /// Asks whether the app may quit while edits are unsaved.
    /// </summary>
    /// <returns><see langword="true"/> when nothing is unsaved or the user chose to quit anyway.</returns>
    public Task<bool> ConfirmExitAsync()
    {
        if (UnsavedCount == 0)
        {
            return Task.FromResult(true);
        }

        var message = string.Format(CultureInfo.CurrentCulture, Strings.Editing_UnsavedOnExitMessage, UnsavedCount);
        return _dialogs.ConfirmAsync(
            Strings.Editing_UnsavedOnExitTitle, message, Strings.Editing_UnsavedOnExitConfirm);
    }

    /// <summary>
    /// Returns the photos whose edit was saved since the viewing screen asked last, and forgets them.
    /// </summary>
    /// <returns>The full paths of the photos saved since the last call; empty when there are none.</returns>
    internal IReadOnlyCollection<string> TakeChangedPhotos()
    {
        lock (_changedGate)
        {
            var changed = _changedPhotos.ToArray();
            _changedPhotos.Clear();
            return changed;
        }
    }

    /// <summary>
    /// Forgets the undo history kept in this session for photos whose edit was changed elsewhere, for example by a
    /// preset applied to a batch, and reads the photo open here again when it is one of them.
    /// </summary>
    /// <param name="photoPaths">The photos whose edit file changed.</param>
    internal void ReloadEdits(IReadOnlyCollection<string> photoPaths)
    {
        ArgumentNullException.ThrowIfNull(photoPaths);
        foreach (var path in photoPaths)
        {
            _histories.Remove(path);
        }

        // A retry would otherwise write the old edit over the new edit file.
        _ForgetUnsaved(photoPaths);

        // The edit in memory would otherwise be saved over the new one at the next change.
        if (PhotoPath is { } current && photoPaths.Any(path => _SamePath(path, current)))
        {
            _ShowPhoto(current);
        }
    }

    /// <summary>
    /// Forgets all undo history of the session and reads the photo open here again, after the hidden data next to
    /// photos was deleted.
    /// </summary>
    internal void ReloadAll()
    {
        _histories.Clear();
        _ForgetUnsaved(_unsaved.Keys.ToList());

        // The edit in memory and the saved-original state are gone from the disk; read the photo again from scratch.
        if (PhotoPath is { } current)
        {
            _ShowPhoto(current);
        }
    }

    /// <summary>
    /// Gets the full path of the photo being edited; <see langword="null"/> before any photo was opened.
    /// </summary>
    [ObservableProperty]
    public partial string? PhotoPath { get; private set; }

    /// <summary>
    /// Gets the line above the photo: its file name and its place among the photos that can be edited, for example
    /// "DSC01234.JPG · 3/120".
    /// </summary>
    [ObservableProperty]
    public partial string PhotoTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the file name of the photo being edited, shown in the toolbar; empty before any photo was opened.
    /// </summary>
    [ObservableProperty]
    public partial string PhotoFileName { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the place of the photo among the photos that can be edited, for example "3 / 120"; empty when there is only
    /// one photo or none.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhotoCounter))]
    public partial string PhotoCounter { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="PhotoCounter"/> has something to show.
    /// </summary>
    public bool HasPhotoCounter => PhotoCounter.Length > 0;

    /// <summary>
    /// Gets the image shown on the stage: the edited photo, or the original while <see cref="IsShowingOriginal"/> is
    /// set; <see langword="null"/> while it is being decoded or when it cannot be shown.
    /// </summary>
    /// <remarks>
    /// The view must copy the pixels when this property changes: the buffer of a replaced edited image is reused for a
    /// later result.
    /// </remarks>
    [ObservableProperty]
    public partial PixelImage? DisplayImage { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the original photo is shown instead of the edited one; set by the view
    /// while the \ key or the "Ảnh gốc" button is held.
    /// </summary>
    [ObservableProperty]
    public partial bool IsShowingOriginal { get; set; }

    /// <summary>
    /// Gets a value indicating whether the sliders can be used: the photo is shown and its edit can be saved.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeStrength))]
    public partial bool IsEditable { get; private set; }

    /// <summary>
    /// Gets the reason the photo cannot be edited, shown over the dimmed sliders; empty when it can be edited.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDisabledReason))]
    [NotifyPropertyChangedFor(nameof(DisabledTip))]
    public partial string DisabledReason { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="DisabledReason"/> is shown.
    /// </summary>
    public bool HasDisabledReason => DisabledReason.Length > 0;

    /// <summary>
    /// Gets the tooltip of the dimmed sliders: <see cref="DisabledReason"/>, or <see langword="null"/> for no tooltip.
    /// </summary>
    public string? DisabledTip => HasDisabledReason ? DisabledReason : null;

    /// <summary>
    /// Gets the sentence shown instead of the photo when there is none or it cannot be shown. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="Message"/> is shown.
    /// </summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>
    /// Gets the sentence that tells the user the edit could not be saved. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusMessage))]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="StatusMessage"/> is shown.
    /// </summary>
    public bool HasStatusMessage => StatusMessage.Length > 0;

    /// <summary>
    /// Gets a value indicating whether the photo differs from the original, so "Ảnh gốc" and "Về ảnh gốc" have
    /// something to show or undo.
    /// </summary>
    [ObservableProperty]
    public partial bool HasEdits { get; private set; }

    /// <summary>
    /// Gets the tooltip of the undo button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string UndoHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the redo button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string RedoHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Ảnh gốc" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string OriginalHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the tooltip of the "Về ảnh gốc" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string ResetHint { get; private set; } = string.Empty;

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
    /// Gets the time in milliseconds from the last change of a slider to the moment its result was handed to the
    /// view; 0 before the first result. Measured for the 50 ms target of docs/requirement.md §4.3.
    /// </summary>
    [ObservableProperty]
    public partial double LastUpdateMilliseconds { get; private set; }

    /// <summary>
    /// Gets the presets of the strip, built-in ones first.
    /// </summary>
    public ObservableCollection<EditingPreset> Presets { get; } = [];

    /// <summary>
    /// Gets or sets the intensity of the strip, from 0 to 100 %; set by the intensity slider. Changing it while a
    /// preset is in use applies that preset again at the new intensity, scaled from the preset itself.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PresetStrengthText))]
    [NotifyPropertyChangedFor(nameof(PresetStrengthResetHint))]
    public partial double PresetStrength { get; set; } = _FullStrength;

    /// <summary>
    /// Gets the tooltip of the reset button next to the intensity: how to bring it back to 100 %, or that it is already
    /// there.
    /// </summary>
    public string PresetStrengthResetHint =>
        _StrengthPercent == _FullStrength ? Strings.Editing_StrengthAtFull : Strings.Editing_StrengthResetTip;

    /// <summary>
    /// Gets the intensity as shown next to its slider, for example "50%".
    /// </summary>
    public string PresetStrengthText =>
        string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetStrengthValue, _StrengthPercent);

    /// <summary>
    /// Gets the preset the photo shows now at the intensity of the strip; <see langword="null"/> when none.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeStrength))]
    public partial EditingPreset? ActivePreset { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the intensity slider can be used: a preset is in use and the photo can be edited.
    /// </summary>
    public bool CanChangeStrength => ActivePreset is not null && IsEditable;

    /// <summary>
    /// Gets the tooltip of the intensity slider, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string StrengthHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether any of the ten sliders is away from its default, so there is something to save
    /// as a preset.
    /// </summary>
    [ObservableProperty]
    public partial bool HasAdjustments { get; private set; }

    /// <summary>
    /// Gets the tooltip of the "Lưu preset" button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string SavePresetHint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the box that asks for the name of a preset is shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsNamingPreset { get; private set; }

    /// <summary>
    /// Gets the title of the name box: a new preset or a new name.
    /// </summary>
    [ObservableProperty]
    public partial string PresetNameTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the line under the name field: what a new preset keeps, or why the name was refused.
    /// </summary>
    [ObservableProperty]
    public partial string PresetNameNote { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="PresetNameNote"/> tells why the name was refused.
    /// </summary>
    [ObservableProperty]
    public partial bool HasPresetNameError { get; private set; }

    /// <summary>
    /// Gets or sets the name typed in the name box.
    /// </summary>
    [ObservableProperty]
    public partial string PresetName { get; set; } = string.Empty;

    /// <summary>
    /// Gets the sentence that tells the result of the last preset action, for example a saved preset or a file that
    /// could not be read. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPresetMessage))]
    public partial string PresetMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="PresetMessage"/> is shown.
    /// </summary>
    public bool HasPresetMessage => PresetMessage.Length > 0;

    /// <summary>
    /// Opens a photo for editing, after saving the photo edited before.
    /// </summary>
    /// <param name="photoPath">The full path of the photo.</param>
    /// <param name="photos">
    /// The photos of its folder in the order of the viewing screen, for ← and →; <see langword="null"/> to list the
    /// folder here.
    /// </param>
    internal void Open(string photoPath, IReadOnlyList<PhotoItem>? photos)
    {
        ArgumentException.ThrowIfNullOrEmpty(photoPath);
        if (PhotoPath is { } current && _SamePath(current, photoPath))
        {
            // Same photo again, for example from the tab: keep it as it is, only follow the new order.
            if (photos is not null)
            {
                _paths = _EditablePaths(photos, current);
                _index = _paths.FindIndex(other => _SamePath(other, current));
                _UpdateState();
            }

            return;
        }

        _Flush();
        if (photos is not null)
        {
            _paths = _EditablePaths(photos, photoPath);
        }
        else
        {
            _paths = [photoPath];
        }

        _ShowPhoto(photoPath);
        if (photos is null)
        {
            _ = _ListFolderAsync(photoPath, _photoVersion);
        }
    }

    /// <summary>
    /// Saves the edit at once and stops showing the original; called when another screen is opened.
    /// </summary>
    internal void Leave()
    {
        IsShowingOriginal = false;
        if (IsCropping)
        {
            CancelCrop();
        }

        _Flush();
    }

    /// <summary>
    /// Moves the crop frame, from the view while the user drags it, a side or a corner. The frame is kept inside the
    /// image and at the chosen shape.
    /// </summary>
    /// <param name="rect">The new frame, as fractions of the image shown in crop mode.</param>
    public void SetCropRect(NormalizedRect rect)
    {
        if (_cropDraft is not { } draft)
        {
            return;
        }

        var crop = _Constrain(rect, CropRatio);
        if (crop == draft.Crop)
        {
            return;
        }

        _cropDraft = draft with { Crop = crop };
        _cropChanged = true;
        CropRect = crop;
    }

    /// <summary>
    /// Tells the size the photo is drawn at, so it is decoded and rendered with that many pixels, up to 1920 px.
    /// </summary>
    /// <param name="longEdge">The long edge of the stage in device pixels.</param>
    public void SetViewport(int longEdge)
    {
        if (longEdge <= 0 || longEdge == _viewportEdge)
        {
            return;
        }

        _viewportEdge = longEdge;
        if (PhotoPath is null || _requestedEdge == 0)
        {
            return;
        }

        // A larger stage needs a sharper photo. A much smaller one is worth a smaller photo, which renders faster;
        // small changes keep the photo already decoded, so resizing the window does not decode on every step.
        var edge = _PreviewEdge;
        var grew = edge > _requestedEdge && !_sourceIsWhole;
        var shrank = edge < _requestedEdge * _ShrinkRatio;
        if (grew || shrank)
        {
            _RequestImage(_photoVersion);
        }
    }

    /// <summary>
    /// Tells that the user pressed a slider: the values set until <see cref="EndChange"/> make one undo step.
    /// </summary>
    public void BeginChange() => _inGesture = true;

    /// <summary>
    /// Tells that the user released the slider pressed after <see cref="BeginChange"/>; the values set meanwhile
    /// become one undo step.
    /// </summary>
    public void EndChange()
    {
        if (!_inGesture)
        {
            return;
        }

        _inGesture = false;
        if (_history is not null && IsEditable)
        {
            _history.Push(_edit);
            _UpdateState();
        }
    }

    /// <summary>
    /// Saves the edit that waits and stops decoding and rendering. Waits a few seconds for the save, so closing the
    /// app keeps the last change.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Export.PropertyChanged -= _OnExportPropertyChanged;
        _Flush();
        _photoCancellation?.Cancel();
        _photoCancellation?.Dispose();
        _photoCancellation = null;
        try
        {
            _saveChain.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // A failed save was already reported; nothing more can be done while closing.
        }
    }

    /// <summary>
    /// Goes back one step of the edit, from Ctrl+Z or the undo button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanUndo))]
    private void Undo()
    {
        EndChange();
        if (_history is null || !_CanUndo())
        {
            return;
        }

        _SetEdit(_history.Undo());
    }

    /// <summary>
    /// Goes forward one step of the edit, from Ctrl+Y or the redo button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanRedo))]
    private void Redo()
    {
        EndChange();
        if (_history is null || !_CanRedo())
        {
            return;
        }

        _SetEdit(_history.Redo());
    }

    /// <summary>
    /// Brings every slider back to its default so the photo looks like the original, from the "Về ảnh gốc" button.
    /// One undo step.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanReset))]
    private void Reset()
    {
        EndChange();
        if (_history is null || !_CanReset())
        {
            return;
        }

        _history.Push(PhotoEdit.Default);
        _SetEdit(_history.Current);
    }

    /// <summary>
    /// Opens the editable photo before the current one, from the ← key or the left arrow button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanGoPrevious))]
    private void Previous() => _Step(-1);

    /// <summary>
    /// Opens the editable photo after the current one, from the → key or the right arrow button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanGoNext))]
    private void Next() => _Step(1);

    /// <summary>
    /// Applies a preset to the photo at the intensity of the strip: replaces the ten sliders, keeps crop and rotation.
    /// One undo step.
    /// </summary>
    /// <param name="preset">The preset clicked in the strip.</param>
    internal void ApplyPreset(EditingPreset preset)
    {
        EndChange();
        if (!IsEditable || _history is null)
        {
            return;
        }

        _appliedPresetId = preset.Id;
        _ApplyAdjustments(PresetScaling.Scale(preset.Settings, _StrengthPercent).Normalize());
    }

    /// <summary>
    /// Opens the name box to give a user-made preset a new name.
    /// </summary>
    /// <param name="preset">The preset to rename.</param>
    internal void StartRenamePreset(EditingPreset preset)
    {
        if (preset.IsBuiltIn)
        {
            return;
        }

        _renamingPresetId = preset.Id;
        _OpenNameBox(Strings.Editing_RenamePresetTitle, preset.Name, string.Empty);
    }

    /// <summary>
    /// Replaces the adjustments of a user-made preset with the ten sliders of the photo. Photos the preset was applied
    /// to before keep their edit.
    /// </summary>
    /// <param name="preset">The preset to update.</param>
    internal void UpdatePreset(EditingPreset preset)
    {
        if (preset.IsBuiltIn || !HasAdjustments)
        {
            return;
        }

        var id = preset.Id;
        var name = preset.Name;
        var settings = _edit.Adjustments;
        _RunPresetChange(
            () => _presetCatalog.Update(id, settings),
            error =>
            {
                if (error == PresetError.None)
                {
                    // The photo now shows the updated preset at full intensity.
                    _appliedPresetId = id;
                    _SetStrengthSilently(_FullStrength);
                    PresetMessage = string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetUpdated, name);
                }
                else
                {
                    PresetMessage = _PresetErrorText(error);
                }
            });
    }

    /// <summary>
    /// Deletes a user-made preset after the user confirms. Photos the preset was applied to keep their edit.
    /// </summary>
    /// <param name="preset">The preset to delete.</param>
    /// <returns>A task that completes when the preset was deleted or the user cancelled.</returns>
    internal async Task DeletePresetAsync(EditingPreset preset)
    {
        if (preset.IsBuiltIn || _presetBusy)
        {
            return;
        }

        var id = preset.Id;
        var name = preset.Name;
        var message = string.Format(CultureInfo.CurrentCulture, Strings.Editing_DeletePresetMessage, name);
        if (!await _dialogs.ConfirmAsync(Strings.Editing_DeletePresetTitle, message, Strings.Editing_DeletePresetConfirm))
        {
            return;
        }

        _RunPresetChange(
            () => _presetCatalog.Delete(id),
            error => PresetMessage = error == PresetError.None
                ? string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetDeleted, name)
                : _PresetErrorText(error));
    }

    /// <summary>
    /// Opens the name box to save the ten sliders of the photo as a new preset, from the "Lưu preset" button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanSavePreset))]
    private void SavePreset()
    {
        _renamingPresetId = null;
        _OpenNameBox(Strings.Editing_NewPresetTitle, string.Empty, Strings.Editing_NewPresetNote);
    }

    /// <summary>
    /// Saves the name typed in the name box: creates the new preset or renames the preset. A refused name keeps the
    /// box open with the reason.
    /// </summary>
    [RelayCommand]
    private void ConfirmPresetName()
    {
        if (!IsNamingPreset || _presetBusy)
        {
            return;
        }

        var name = PresetName;
        var renaming = _renamingPresetId;
        var settings = _edit.Adjustments;
        if (renaming is null && settings == AdjustmentSettings.Default)
        {
            // The sliders went back to their defaults while the box was open; there is nothing to save any more.
            _CloseNameBox();
            PresetMessage = Strings.Editing_NothingToSave;
            return;
        }

        // The catalog does not know the translated names, so a clash with one of them is found here.
        var typed = name.Trim();
        var isBuiltInName = Presets.Any(item => item.IsBuiltIn && _SameName(item.Name, typed));
        _RunPresetChange(
            () => isBuiltInName ? PresetError.DuplicateName
                : renaming is { } id ? _presetCatalog.Rename(id, name)
                : _presetCatalog.Create(name, settings),
            error =>
            {
                if (error is PresetError.EmptyName or PresetError.NameTooLong or PresetError.DuplicateName)
                {
                    PresetNameNote = _PresetErrorText(error);
                    HasPresetNameError = true;
                    return;
                }

                _CloseNameBox();
                if (error != PresetError.None)
                {
                    PresetMessage = _PresetErrorText(error);
                    return;
                }

                var trimmed = name.Trim();
                if (renaming is null)
                {
                    // The photo shows the new preset at full intensity, so it is the one in use.
                    _appliedPresetId = Presets.LastOrDefault(item => _SameName(item.Name, trimmed))?.Id;
                    _SetStrengthSilently(_FullStrength);
                    PresetMessage = string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetSaved, trimmed);
                }
                else
                {
                    PresetMessage = string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetRenamed, trimmed);
                }
            });
    }

    /// <summary>
    /// Closes the name box without saving.
    /// </summary>
    [RelayCommand]
    private void CancelPresetName() => _CloseNameBox();

    /// <summary>
    /// Writes the user-made presets to <c>presets-spm.json</c> in a folder the user chooses; a taken name gets "_1",
    /// "_2" and so on. The file is written only through <see cref="INewFiles"/>, so nothing is overwritten.
    /// </summary>
    /// <returns>A task that completes when the file was written or the user cancelled.</returns>
    [RelayCommand]
    private async Task ExportPresetsAsync()
    {
        if (_presetBusy)
        {
            return;
        }

        var ids = Presets.Where(item => !item.IsBuiltIn).Select(item => item.Id).ToList();
        if (ids.Count == 0)
        {
            PresetMessage = Strings.Editing_NothingToExport;
            return;
        }

        var folder = await _dialogs.PickFolderAsync(null);
        if (string.IsNullOrEmpty(folder) || _presetBusy)
        {
            return;
        }

        _presetBusy = true;
        try
        {
            var json = _presetCatalog.ExportJson(ids);
            var written = await Task.Run(() => _TryWritePresetFile(folder, json));
            PresetMessage = written is null
                ? Strings.Editing_PresetExportFailed
                : string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetsExported, ids.Count, written);
        }
        finally
        {
            _presetBusy = false;
        }
    }

    /// <summary>
    /// Adds the presets of the preset file in a folder the user chooses, read only through
    /// <see cref="IReadOnlyFiles"/>. A name that already exists gets " (2)", " (3)" and so on.
    /// </summary>
    /// <returns>A task that completes when the presets were added or the user cancelled.</returns>
    [RelayCommand]
    private async Task ImportPresetsAsync()
    {
        if (_presetBusy)
        {
            return;
        }

        var folder = await _dialogs.PickFolderAsync(null);
        if (string.IsNullOrEmpty(folder) || _presetBusy)
        {
            return;
        }

        _presetBusy = true;
        try
        {
            var (outcome, path) = await Task.Run(() => _ImportFrom(folder));
            _SyncPresets();
            PresetMessage = outcome switch
            {
                _ImportOutcome.Imported => string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetsImported, path),
                _ImportOutcome.Missing => string.Format(CultureInfo.CurrentCulture, Strings.Editing_PresetFileMissing, _PresetFileStem + _PresetFileExtension),
                _ImportOutcome.Invalid => _PresetErrorText(PresetError.InvalidFile),
                _ImportOutcome.ReadFailed => Strings.Editing_PresetImportFailed,
                _ => Strings.Editing_PresetWriteFailed,
            };
        }
        finally
        {
            _presetBusy = false;
        }
    }

    /// <summary>
    /// Saves the edit at once, then opens the export box for the photo, from the "Xuất" button, the main button of
    /// the screen.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanExport))]
    private void ExportPhoto()
    {
        if (!_CanExport() || PhotoPath is not { } path)
        {
            return;
        }

        // The export reads the edit file; the change made just before the click must be in it.
        _Flush();
        Export.Open([path]);
    }

    /// <summary>
    /// Asks, then writes the edit into the photo file, from the "Lưu vào ảnh gốc" button.
    /// </summary>
    /// <returns>The task that completes when the photo was saved, or the question was declined.</returns>
    [RelayCommand(CanExecute = nameof(_CanSaveToOriginal))]
    private async Task SaveToOriginalAsync()
    {
        if (!_CanSaveToOriginal() || PhotoPath is not { } path)
        {
            return;
        }

        var message = string.Format(
            CultureInfo.CurrentCulture, Strings.Editing_SaveOriginalMessage, System.IO.Path.GetFileName(path));
        if (!await _dialogs.ConfirmAsync(Strings.Editing_SaveOriginalTitle, message, Strings.Editing_SaveOriginalConfirm))
        {
            return;
        }

        // The photo may have changed while the question was open.
        if (!_CanSaveToOriginal() || PhotoPath is not { } still || !_SamePath(still, path))
        {
            return;
        }

        // The saver reads the edit file, so the last change must be in it before the sliders are locked.
        _Flush();
        await _RunOnOriginalAsync(path, () => _originalSaver.Save(path), Strings.Editing_SaveOriginalDone);
    }

    /// <summary>
    /// Asks, then puts the first original back into the photo file, from the "Khôi phục ảnh gốc" button.
    /// </summary>
    /// <returns>The task that completes when the photo was restored, or the question was declined.</returns>
    [RelayCommand(CanExecute = nameof(_CanRestoreOriginal))]
    private async Task RestoreOriginalAsync()
    {
        if (!_CanRestoreOriginal() || PhotoPath is not { } path)
        {
            return;
        }

        var message = string.Format(
            CultureInfo.CurrentCulture, Strings.Editing_RestoreOriginalMessage, System.IO.Path.GetFileName(path));
        if (!await _dialogs.ConfirmAsync(Strings.Editing_RestoreOriginalTitle, message, Strings.Editing_RestoreOriginal))
        {
            return;
        }

        if (!_CanRestoreOriginal() || PhotoPath is not { } still || !_SamePath(still, path))
        {
            return;
        }

        _Flush();
        await _RunOnOriginalAsync(path, () => _originalSaver.Restore(path), Strings.Editing_RestoreOriginalDone);
    }

    /// <summary>
    /// Locks the sliders, waits for the edits still being written, runs a write of the photo file on a background
    /// thread, then shows the photo again from the file.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="write">Writes the photo file; runs on a background thread.</param>
    /// <param name="done">The sentence shown when the write succeeded.</param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _RunOnOriginalAsync(string path, Func<SaveOriginalOutcome> write, string done)
    {
        _originalBusy = true;
        _UpdateState();

        SaveOriginalOutcome outcome;
        try
        {
            // WhenAny never throws: a failed save already told the user, and the file keeps what it has.
            await Task.WhenAny(_saveChain).ConfigureAwait(false);
            outcome = await Task.Run(write).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            outcome = SaveOriginalOutcome.Failed;
        }

        _uiDispatcher.Post(() => _FinishOriginal(path, outcome, done));
    }

    /// <summary>
    /// Shows the result of a write of the photo file: on success the cached pixels and the undo history of the photo
    /// are dropped and the photo is read again, so the sliders come back at 0.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="outcome">How the write ended.</param>
    /// <param name="done">The sentence shown when the write succeeded.</param>
    private void _FinishOriginal(string path, SaveOriginalOutcome outcome, string done)
    {
        _originalBusy = false;
        if (outcome == SaveOriginalOutcome.Saved)
        {
            _cache.Invalidate(path);

            // The pixels now carry the edit, so undo cannot go back over the save, and a retry of an edit kept in
            // memory would apply it a second time.
            _histories.Remove(path);
            _ForgetUnsaved([path]);
            lock (_changedGate)
            {
                _changedPhotos.Add(path);
            }
        }

        var current = PhotoPath is { } shown && _SamePath(shown, path);
        if (!current)
        {
            _UpdateState();
            return;
        }

        if (outcome == SaveOriginalOutcome.Saved)
        {
            _ShowPhoto(path);
        }
        else
        {
            _UpdateState();
        }

        StatusMessage = outcome switch
        {
            SaveOriginalOutcome.Saved => done,
            SaveOriginalOutcome.NothingToSave => Strings.Editing_SaveOriginalNothing,
            _ => Strings.Editing_SaveOriginalFailed,
        };
    }

    /// <summary>
    /// Tells whether the edit can be written into the photo file.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the photo can be edited, the saver allows it, it has an edit and no write of the
    /// photo file runs.
    /// </returns>
    private bool _CanSaveToOriginal() => IsEditable && !IsCropping && _canSaveOriginal && HasEdits && !_originalBusy;

    /// <summary>
    /// Tells whether the first original can be put back.
    /// </summary>
    /// <returns><see langword="true"/> when a photo is open, it has a backup and no write of the photo file runs.</returns>
    private bool _CanRestoreOriginal() =>
        PhotoPath is not null && _stateLoaded && !_onCard && !IsCropping && _hasBackup && !_originalBusy;

    /// <summary>
    /// Tells whether the photo can be exported.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when a photo is open, what its folder allows is known, it is not on a memory card and no
    /// export runs.
    /// </returns>
    private bool _CanExport() => PhotoPath is not null && _stateLoaded && !_onCard && !Export.IsRunning;

    /// <summary>
    /// Follows the export that runs, which disables the "Xuất" button.
    /// </summary>
    /// <param name="sender">The export view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnExportPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExportViewModel.IsRunning))
        {
            _UpdateState();
        }
    }

    /// <summary>
    /// Tells whether the ten sliders can be saved as a new preset.
    /// </summary>
    /// <returns><see langword="true"/> when a slider is away from its default.</returns>
    private bool _CanSavePreset() => HasAdjustments;

    /// <summary>
    /// Applies the preset in use again at the new intensity, scaled from the preset itself so values never compound.
    /// </summary>
    /// <param name="oldValue">The previous intensity, already normalized.</param>
    /// <param name="newValue">The new intensity.</param>
    /// <remarks>
    /// A value outside 0 … 100 or between two whole percentages is first brought to the closest whole percentage in
    /// range, so the preset is applied once, at that intensity. <see cref="double.NaN"/> keeps the old intensity.
    /// </remarks>
    partial void OnPresetStrengthChanged(double oldValue, double newValue)
    {
        if (double.IsNaN(newValue))
        {
            // Putting the old value back must not apply the preset again.
            var setting = _settingStrength;
            _settingStrength = true;
            try
            {
                PresetStrength = oldValue;
            }
            finally
            {
                _settingStrength = setting;
            }

            return;
        }

        var normalized = Math.Round(Math.Clamp(newValue, 0, _FullStrength), MidpointRounding.AwayFromZero);
        if (!normalized.Equals(newValue))
        {
            // The nested assignment runs this method again with the normalized value, which then applies it once.
            PresetStrength = normalized;
            return;
        }

        ResetPresetStrengthCommand.NotifyCanExecuteChanged();
        if (_settingStrength)
        {
            return;
        }

        if (ActivePreset is not { } preset || !IsEditable || _history is null)
        {
            _UpdatePresetState();
            return;
        }

        _appliedPresetId = preset.Id;
        _ApplyAdjustments(PresetScaling.Scale(preset.Settings, _StrengthPercent).Normalize());
    }

    /// <summary>
    /// Brings the intensity back to 100 %, from the reset button next to it. Goes the same way as a move of the
    /// intensity slider, so it applies the preset again and is one undo step.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanResetPresetStrength))]
    private void ResetPresetStrength()
    {
        if (!_CanResetPresetStrength())
        {
            return;
        }

        PresetStrength = _FullStrength;
    }

    /// <summary>
    /// Tells whether the intensity reset button has something to do.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the intensity slider can be used and the intensity, as shown, is not 100 %.
    /// </returns>
    private bool _CanResetPresetStrength() => CanChangeStrength && _StrengthPercent != _FullStrength;

    /// <summary>
    /// Updates the intensity reset button when the preset in use changes.
    /// </summary>
    /// <param name="value">The new preset in use.</param>
    partial void OnActivePresetChanged(EditingPreset? value) => ResetPresetStrengthCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// Updates the intensity reset button when the photo becomes editable or stops being so.
    /// </summary>
    /// <param name="value">The new state.</param>
    partial void OnIsEditableChanged(bool value) => ResetPresetStrengthCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// Gets the intensity of the strip as a whole percentage from 0 to 100.
    /// </summary>
    private int _StrengthPercent => (int)Math.Clamp(Math.Round(PresetStrength, MidpointRounding.AwayFromZero), 0, 100);

    /// <summary>
    /// Makes a set of adjustments the new edit, keeping the geometry, and moves the sliders to it. One undo step,
    /// unless a drag is in progress.
    /// </summary>
    /// <param name="adjustments">The normalized adjustments.</param>
    private void _ApplyAdjustments(AdjustmentSettings adjustments)
    {
        if (_history is null)
        {
            return;
        }

        var edit = _edit with { Adjustments = adjustments };
        if (edit == _edit)
        {
            _UpdatePresetState();
            return;
        }

        _edit = edit;
        _SetSliders(adjustments);
        if (!_inGesture)
        {
            _history.Push(edit);
        }

        _AfterEditChanged(save: true);
    }

    /// <summary>
    /// Moves the intensity slider without applying the preset again.
    /// </summary>
    /// <param name="percent">The new intensity.</param>
    private void _SetStrengthSilently(int percent)
    {
        _settingStrength = true;
        try
        {
            PresetStrength = percent;
        }
        finally
        {
            _settingStrength = false;
        }

        _UpdatePresetState();
    }

    /// <summary>
    /// Shows the name box.
    /// </summary>
    /// <param name="title">The title of the box.</param>
    /// <param name="name">The name the field starts with.</param>
    /// <param name="note">The line under the field.</param>
    private void _OpenNameBox(string title, string name, string note)
    {
        PresetNameTitle = title;
        PresetName = name;
        PresetNameNote = note;
        HasPresetNameError = false;
        PresetMessage = string.Empty;
        IsNamingPreset = true;
    }

    /// <summary>
    /// Hides the name box and forgets what it was for.
    /// </summary>
    private void _CloseNameBox()
    {
        IsNamingPreset = false;
        _renamingPresetId = null;
        PresetNameNote = string.Empty;
        HasPresetNameError = false;
    }

    /// <summary>
    /// Changes the preset catalog in the background, since it writes its file, then refreshes the strip and reports
    /// the result on the user interface thread. A file that cannot be written is reported as such.
    /// </summary>
    /// <param name="change">The change; returns the result of the catalog.</param>
    /// <param name="done">Shows the result of the catalog.</param>
    private void _RunPresetChange(Func<PresetError> change, Action<PresetError> done)
    {
        if (_presetBusy)
        {
            return;
        }

        _presetBusy = true;
        _ = _RunPresetChangeAsync(change, done);
    }

    /// <summary>
    /// Runs one change of the preset catalog off the user interface thread and posts its result back.
    /// </summary>
    /// <param name="change">The change; returns the result of the catalog.</param>
    /// <param name="done">Shows the result of the catalog.</param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _RunPresetChangeAsync(Func<PresetError> change, Action<PresetError> done)
    {
        var result = await Task.Run(() =>
        {
            try
            {
                return (PresetError?)change();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                           or System.Security.SecurityException)
            {
                return null;
            }
        }).ConfigureAwait(false);

        _uiDispatcher.Post(() =>
        {
            _presetBusy = false;
            _SyncPresets();
            if (result is { } error)
            {
                done(error);
            }
            else
            {
                _CloseNameBox();
                PresetMessage = Strings.Editing_PresetWriteFailed;
            }
        });
    }

    /// <summary>
    /// Writes an exported preset file under the first free name in a folder.
    /// </summary>
    /// <param name="folder">The folder chosen by the user.</param>
    /// <param name="json">The content of the file.</param>
    /// <returns>The full path of the file written, or <see langword="null"/> when it could not be written.</returns>
    private string? _TryWritePresetFile(string folder, string json)
    {
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json);
        try
        {
            for (var n = 0; n < _MaxExportNames; n++)
            {
                var name = n == 0
                    ? _PresetFileStem + _PresetFileExtension
                    : string.Create(CultureInfo.InvariantCulture, $"{_PresetFileStem}_{n}{_PresetFileExtension}");
                var path = System.IO.Path.Combine(folder, name);
                if (_files.FileExists(path))
                {
                    continue;
                }

                // A part file left by an earlier export that stopped half way would block the name.
                _newFiles.DiscardPart(path);
                try
                {
                    using (var stream = _newFiles.CreatePart(path))
                    {
                        stream.Write(bytes);
                    }

                    _newFiles.CommitPart(path, null);
                    return path;
                }
                catch (IOException) when (_files.FileExists(path))
                {
                    // Another program took the name meanwhile; try the next one.
                    _newFiles.DiscardPart(path);
                }
                catch (IOException)
                {
                    _newFiles.DiscardPart(path);
                    throw;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }

        return null;
    }

    /// <summary>
    /// Finds the preset file in a folder, reads it and adds its presets to the catalog. Runs off the user interface
    /// thread.
    /// </summary>
    /// <param name="folder">The folder chosen by the user.</param>
    /// <returns>What happened, and the full path of the file read when one was found.</returns>
    private (_ImportOutcome Outcome, string? Path) _ImportFrom(string folder)
    {
        FileEntry? file;
        string json;
        try
        {
            // The newest of presets-spm.json, presets-spm_1.json… is the last export.
            file = _files.Enumerate(folder, recursive: false)
                .Where(entry => _IsPresetFileName(System.IO.Path.GetFileName(entry.Path)))
                .OrderByDescending(entry => entry.LastWriteTimeUtc)
                .FirstOrDefault();
            if (file is null)
            {
                return (_ImportOutcome.Missing, null);
            }

            if (file.Length > _MaxPresetFileBytes)
            {
                return (_ImportOutcome.Invalid, file.Path);
            }

            using var stream = _files.OpenRead(file.Path);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            json = reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException or System.Security.SecurityException)
        {
            return (_ImportOutcome.ReadFailed, null);
        }

        try
        {
            return _presetCatalog.ImportJson(json) == PresetError.None
                ? (_ImportOutcome.Imported, file.Path)
                : (_ImportOutcome.Invalid, file.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or System.Security.SecurityException)
        {
            return (_ImportOutcome.WriteFailed, file.Path);
        }
    }

    /// <summary>
    /// Tells whether a file name is one an export writes: <c>presets-spm.json</c> or <c>presets-spm_N.json</c>.
    /// </summary>
    /// <param name="name">The file name without folder.</param>
    /// <returns><see langword="true"/> for the name of an exported preset file.</returns>
    private static bool _IsPresetFileName(string name)
    {
        if (!name.EndsWith(_PresetFileExtension, StringComparison.OrdinalIgnoreCase)
            || !name.StartsWith(_PresetFileStem, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var middle = name[_PresetFileStem.Length..^_PresetFileExtension.Length];
        return middle.Length == 0 || (middle.Length > 1 && middle[0] == '_' && middle[1..].All(char.IsAsciiDigit));
    }

    /// <summary>
    /// Turns a result of the preset catalog into the sentence shown to the user.
    /// </summary>
    /// <param name="error">The result.</param>
    /// <returns>The sentence; empty for <see cref="PresetError.None"/>.</returns>
    private static string _PresetErrorText(PresetError error) => error switch
    {
        PresetError.EmptyName => Strings.Editing_PresetEmptyName,
        PresetError.NameTooLong => Strings.Editing_PresetNameTooLong,
        PresetError.DuplicateName => Strings.Editing_PresetDuplicateName,
        PresetError.NotFound => Strings.Editing_PresetNotFound,
        PresetError.InvalidFile => Strings.Editing_PresetInvalidFile,
        _ => string.Empty,
    };

    /// <summary>
    /// Compares two preset names the way the catalog does, without case.
    /// </summary>
    /// <param name="first">The first name.</param>
    /// <param name="second">The second name.</param>
    /// <returns><see langword="true"/> when the names are the same apart from case.</returns>
    private static bool _SameName(string first, string second) =>
        string.Compare(first, second, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase) == 0;

    /// <summary>
    /// Brings the items of the strip in line with the catalog, keeping the item and its preview of every preset whose
    /// adjustments did not change, then makes the missing previews.
    /// </summary>
    private void _SyncPresets()
    {
        var known = Presets.ToDictionary(item => item.Id);
        var items = new List<EditingPreset>();
        foreach (var preset in _presetCatalog.All)
        {
            if (known.TryGetValue(preset.Id, out var item) && item.Settings == preset.Settings && item.IsBuiltIn == preset.BuiltIn)
            {
                item.Name = PresetNames.Display(preset);
            }
            else
            {
                item = new EditingPreset(this, preset);
            }

            items.Add(item);
        }

        if (!items.SequenceEqual(Presets))
        {
            Presets.Clear();
            foreach (var item in items)
            {
                Presets.Add(item);
            }
        }

        _UpdatePresetState();
        _RequestThumbnails();
    }

    /// <summary>
    /// Finds the preset in use, marks it, and updates the hints and commands of the strip.
    /// </summary>
    private void _UpdatePresetState()
    {
        HasAdjustments = _edit.Adjustments != AdjustmentSettings.Default;
        var percent = _StrengthPercent;
        EditingPreset? active = null;
        if (_appliedPresetId is { } id && Presets.FirstOrDefault(item => item.Id == id) is { } applied
            && _Shows(applied, percent))
        {
            active = applied;
        }
        else
        {
            // Moving a slider, undo or another photo left the preset applied last; another preset may still match.
            _appliedPresetId = null;
            if (HasAdjustments)
            {
                active = Presets.FirstOrDefault(item => _Shows(item, percent));
            }
        }

        ActivePreset = active;
        StrengthHint = !IsEditable && HasDisabledReason ? DisabledReason
            : active is null ? Strings.Editing_StrengthDisabled
            : Strings.Editing_StrengthHint;
        SavePresetHint = HasAdjustments ? Strings.Editing_SavePresetHint : Strings.Editing_NothingToSave;
        var updateHint = HasAdjustments ? Strings.Editing_PresetUpdateHint : Strings.Editing_PresetUpdateDefault;
        foreach (var item in Presets)
        {
            item.IsActive = ReferenceEquals(item, active);
            item.UpdateHint = updateHint;
            item.RefreshCommands();
        }

        SavePresetCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Tells whether the photo shows a preset at an intensity.
    /// </summary>
    /// <param name="item">The preset.</param>
    /// <param name="percent">The intensity.</param>
    /// <returns><see langword="true"/> when the ten sliders equal the scaled preset.</returns>
    private bool _Shows(EditingPreset item, int percent) =>
        PresetScaling.Scale(item.Settings, percent).Normalize() == _edit.Adjustments;

    /// <summary>
    /// Decodes the small copy of the photo the previews are made from, once per photo, after the photo itself.
    /// </summary>
    private void _RequestThumbnailSource()
    {
        if (_thumbnailRequested || PhotoPath is not { } path || _photoCancellation is not { } cancellation)
        {
            return;
        }

        _thumbnailRequested = true;
        _ = _LoadThumbnailSourceAsync(path, _photoVersion, cancellation.Token);
    }

    /// <summary>
    /// Waits off the user interface thread for the small copy of the photo, then makes the previews unless another
    /// photo was opened.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="version">The photo number; a newer photo makes this result stale.</param>
    /// <param name="token">Cancelled when another photo is opened.</param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _LoadThumbnailSourceAsync(string path, int version, CancellationToken token)
    {
        DecodeResult result;
        try
        {
            result = await _cache.GetAsync(path, _ThumbnailEdge, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException
                                       or InvalidOperationException)
        {
            return;
        }

        if (result.Image is not { Width: > 0, Height: > 0 } image)
        {
            return;
        }

        _uiDispatcher.Post(() =>
        {
            if (version != _photoVersion)
            {
                return;
            }

            _thumbnailSource = image;
            _RequestThumbnails();
        });
    }

    /// <summary>
    /// Makes, in the background, the preview of every preset that has none, on the small copy of the photo with the
    /// crop and rotation of the edit. A new geometry drops every preview first.
    /// </summary>
    private void _RequestThumbnails()
    {
        if (_thumbnailSource is not { } source || _photoCancellation is not { } cancellation)
        {
            return;
        }

        var geometry = _edit.Geometry;
        if (geometry != _thumbnailGeometry)
        {
            // Previews still being made show the old geometry; their results are dropped by the new version.
            _thumbnailGeometry = geometry;
            _thumbnailVersion++;
            _thumbnailPending.Clear();
            foreach (var item in Presets)
            {
                item.Thumbnail = null;
            }
        }

        var missing = Presets.Where(item => item.Thumbnail is null && _thumbnailPending.Add(item)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var version = _thumbnailVersion;
        var photoVersion = _photoVersion;
        var seed = _grainSeed;
        var token = cancellation.Token;
        _ = Task.Run(
            () =>
            {
                foreach (var item in missing)
                {
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    PixelImage image;
                    try
                    {
                        image = _renderer.Render(source, new PhotoEdit(item.Settings, geometry), seed);
                    }
                    catch (ArgumentException)
                    {
                        // A malformed image has no preview; the item shows its name alone.
                        return;
                    }

                    _uiDispatcher.Post(() =>
                    {
                        if (photoVersion == _photoVersion && version == _thumbnailVersion)
                        {
                            _thumbnailPending.Remove(item);
                            item.Thumbnail = image;
                        }
                    });
                }
            },
            token);
    }

    /// <summary>
    /// Opens crop mode from the "Cắt, xoay" button: the whole photo is shown, turned and straightened, with the crop
    /// frame of the edit over it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanStartCrop))]
    private void StartCrop()
    {
        EndChange();
        if (!_CanStartCrop())
        {
            return;
        }

        var geometry = _edit.Geometry;
        var draft = geometry with { QuarterTurns = ((geometry.QuarterTurns % 4) + 4) % 4 };
        var degrees = Math.Clamp(Math.Round(draft.StraightenDegrees, 1, MidpointRounding.AwayFromZero), -_MaxStraighten, _MaxStraighten);
        draft = draft with { StraightenDegrees = degrees };
        var ratio = _NormalizedRatio(draft);
        draft = draft with { Crop = _Constrain(draft.Crop, ratio) };

        IsShowingOriginal = false;
        _cropDraft = draft;
        _cropChanged = false;
        IsCropping = true;
        _straighten.SetSilently(draft.StraightenDegrees);
        _AfterDraftChanged();
        _UpdateState();
    }

    /// <summary>
    /// Turns the photo a quarter turn clockwise in crop mode, from the "Xoay 90°" button. The crop frame turns with it,
    /// so four turns give back the frame as it was.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsCropping))]
    private void Rotate()
    {
        if (_cropDraft is not { } draft)
        {
            return;
        }

        // The frame turns with the photo; a fixed shape is swapped so it still describes the turned frame. The
        // original ratio follows the turned photo by itself, and a square needs no swap.
        var crop = draft.Crop;
        var turned = new NormalizedRect(1 - crop.Y - crop.Height, crop.X, crop.Height, crop.Width);
        var swap = draft.Aspect is CropAspect.Ratio4x5 or CropAspect.Ratio3x2 or CropAspect.Ratio16x9 or CropAspect.Ratio9x16;
        draft = draft with
        {
            QuarterTurns = (draft.QuarterTurns + 1) % 4,
            AspectFlipped = swap ? !draft.AspectFlipped : draft.AspectFlipped,
        };
        _cropDraft = draft with { Crop = _Constrain(turned, _NormalizedRatio(draft)) };
        _cropChanged = true;
        _AfterDraftChanged();
    }

    /// <summary>
    /// Swaps the crop frame between landscape and portrait, from the "Ngang/dọc" button; for example 4:5 becomes 5:4.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanFlipAspect))]
    private void FlipAspect()
    {
        if (_cropDraft is not { } draft || !_CanFlipAspect())
        {
            return;
        }

        draft = draft with { AspectFlipped = !draft.AspectFlipped };
        _cropDraft = draft with { Crop = _FitCrop(draft) };
        _cropChanged = true;
        _AfterDraftChanged();
    }

    /// <summary>
    /// Keeps the changes of crop mode and leaves it, from the "Xong" button or Enter. One undo step, saved on its own.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsCropping))]
    private void ApplyCrop()
    {
        if (_cropDraft is not { } draft)
        {
            return;
        }

        var changed = _cropChanged && draft != _edit.Geometry;
        _cropDraft = null;
        _cropChanged = false;
        IsCropping = false;
        if (!changed || _history is null || !IsEditable)
        {
            _AfterEditChanged(save: false);
            return;
        }

        _edit = _edit with { Geometry = draft };
        _history.Push(_edit);
        _AfterEditChanged(save: true);
    }

    /// <summary>
    /// Leaves crop mode without keeping its changes, from the "Huỷ" button or Esc; the geometry is the one before crop
    /// mode was opened.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsCropping))]
    private void CancelCrop()
    {
        if (_cropDraft is null)
        {
            return;
        }

        _cropDraft = null;
        _cropChanged = false;
        IsCropping = false;
        _straighten.SetSilently(_edit.Geometry.StraightenDegrees);
        _AfterEditChanged(save: false);
    }

    /// <summary>
    /// Locks the crop frame to a shape and fits the largest frame of that shape in the middle of the image.
    /// </summary>
    /// <param name="aspect">The shape chosen.</param>
    private void _SelectAspect(CropAspect aspect)
    {
        if (_cropDraft is not { } draft)
        {
            return;
        }

        draft = draft with { Aspect = aspect, AspectFlipped = false };
        _cropDraft = draft with { Crop = aspect == CropAspect.Free ? draft.Crop : _FitCrop(draft) };
        _cropChanged = true;
        _AfterDraftChanged();
    }

    /// <summary>
    /// Reads the straighten slider after the user moved it in crop mode.
    /// </summary>
    /// <param name="slider">The straighten slider.</param>
    private void _OnStraightenChanged(EditingSlider slider)
    {
        if (_cropDraft is not { } draft)
        {
            // Outside crop mode the slider is not shown; a stray value is taken back.
            slider.SetSilently(_edit.Geometry.StraightenDegrees);
            return;
        }

        var degrees = Math.Clamp(Math.Round(slider.Value, 1, MidpointRounding.AwayFromZero), -_MaxStraighten, _MaxStraighten);
        if (slider.Value != degrees)
        {
            slider.SetSilently(degrees);
        }

        if (degrees == draft.StraightenDegrees)
        {
            return;
        }

        // The straightened frame keeps the shape of the photo, so the crop frame keeps its fractions.
        _cropDraft = draft with { StraightenDegrees = degrees };
        _cropChanged = true;
        _RequestRender();
    }

    /// <summary>
    /// Shows a new crop draft: its frame, its shape and the image it crops.
    /// </summary>
    private void _AfterDraftChanged()
    {
        if (_cropDraft is not { } draft)
        {
            return;
        }

        CropRatio = _NormalizedRatio(draft);
        CropRect = draft.Crop;
        foreach (var option in CropAspects)
        {
            option.IsSelected = option.Aspect == draft.Aspect;
        }

        FlipAspectHint = _CanFlipAspect() ? Strings.Editing_FlipAspectHint : Strings.Editing_FlipAspectUnavailable;
        FlipAspectCommand.NotifyCanExecuteChanged();
        _RequestRender();
    }

    /// <summary>
    /// Gets the size of the photo the crop frame is measured on: the photo decoded for the screen, whose shape is the
    /// shape of the photo.
    /// </summary>
    private PixelSize _SourceSize => _source is { } source ? new PixelSize(source.Width, source.Height) : new PixelSize(1, 1);

    /// <summary>
    /// Gets the geometry shown in crop mode: the turns and the straightening of a draft, without its crop.
    /// </summary>
    /// <param name="draft">The geometry being changed.</param>
    /// <returns>The same geometry, free and not cropped.</returns>
    private static GeometrySettings _Uncropped(GeometrySettings draft) =>
        draft with { Aspect = CropAspect.Free, AspectFlipped = false, Crop = _wholeFrame };

    /// <summary>
    /// Gets the largest crop frame of the shape of a draft, in the middle of the image, sized by
    /// <see cref="GeometryMath.OutputSize"/>.
    /// </summary>
    /// <param name="draft">The geometry being changed.</param>
    /// <returns>The frame as fractions of the image; the whole image when the crop is free.</returns>
    private NormalizedRect _FitCrop(GeometrySettings draft)
    {
        if (draft.Aspect == CropAspect.Free)
        {
            return _wholeFrame;
        }

        var frame = GeometryMath.OutputSize(_SourceSize, _Uncropped(draft));
        var largest = GeometryMath.OutputSize(_SourceSize, draft with { Crop = _wholeFrame });
        if (frame.Width <= 0 || frame.Height <= 0)
        {
            return _wholeFrame;
        }

        var width = Math.Min(1.0, (double)largest.Width / frame.Width);
        var height = Math.Min(1.0, (double)largest.Height / frame.Height);
        return _Round(new NormalizedRect((1 - width) / 2, (1 - height) / 2, width, height));
    }

    /// <summary>
    /// Gets the width-to-height ratio the crop frame of a draft keeps, in fractions of the image.
    /// </summary>
    /// <param name="draft">The geometry being changed.</param>
    /// <returns>The ratio, or 0 when the crop is free.</returns>
    private double _NormalizedRatio(GeometrySettings draft)
    {
        if (draft.Aspect == CropAspect.Free)
        {
            return 0;
        }

        var fit = _FitCrop(draft);
        return fit.Height > 0 ? fit.Width / fit.Height : 0;
    }

    /// <summary>
    /// Keeps a crop frame inside the image, not smaller than the smallest frame, and at a ratio.
    /// </summary>
    /// <param name="rect">The frame asked for, as fractions of the image.</param>
    /// <param name="ratio">The width-to-height ratio in fractions of the image, or 0 when free.</param>
    /// <returns>The frame that is used.</returns>
    private static NormalizedRect _Constrain(NormalizedRect rect, double ratio)
    {
        var width = _Limit(rect.Width, _MinCropFraction, 1);
        double height;
        if (ratio > 0)
        {
            width = Math.Max(width, _MinCropFraction * ratio);
            height = width / ratio;
            if (height > 1)
            {
                height = 1;
                width = Math.Min(1, ratio);
            }

            if (width > 1)
            {
                width = 1;
                height = 1 / ratio;
            }
        }
        else
        {
            height = _Limit(rect.Height, _MinCropFraction, 1);
        }

        var x = _Limit(rect.X, 0, 1 - width);
        var y = _Limit(rect.Y, 0, 1 - height);
        return _Round(new NormalizedRect(x, y, width, height));
    }

    /// <summary>
    /// Rounds the values of a crop frame to a fixed number of decimals, so arithmetic noise does not count as a change.
    /// </summary>
    /// <param name="rect">The frame.</param>
    /// <returns>The rounded frame.</returns>
    private static NormalizedRect _Round(NormalizedRect rect) => new(
        Math.Round(rect.X, _CropDecimals),
        Math.Round(rect.Y, _CropDecimals),
        Math.Round(rect.Width, _CropDecimals),
        Math.Round(rect.Height, _CropDecimals));

    /// <summary>
    /// Limits a value to a range; a value that is not a number becomes the low end.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="min">The low end.</param>
    /// <param name="max">The high end; when below <paramref name="min"/>, <paramref name="min"/> wins.</param>
    /// <returns>The limited value.</returns>
    private static double _Limit(double value, double min, double max) =>
        double.IsNaN(value) ? min : Math.Max(min, Math.Min(max, value));

    /// <summary>
    /// Tells whether crop mode can be opened.
    /// </summary>
    /// <returns><see langword="true"/> when the photo can be edited and crop mode is not open yet.</returns>
    private bool _CanStartCrop() => IsEditable && !IsCropping;

    /// <summary>
    /// Tells whether the crop frame can be swapped between landscape and portrait.
    /// </summary>
    /// <returns><see langword="true"/> in crop mode with a shape other than free and square.</returns>
    private bool _CanFlipAspect() =>
        _cropDraft is { Aspect: not (CropAspect.Free or CropAspect.Square) };

    /// <summary>
    /// Tells whether there is a step to undo.
    /// </summary>
    /// <returns><see langword="true"/> when the photo can be edited and its history has an earlier step.</returns>
    private bool _CanUndo() => IsEditable && !IsCropping && _history is { CanUndo: true };

    /// <summary>
    /// Tells whether there is a step to redo.
    /// </summary>
    /// <returns><see langword="true"/> when the photo can be edited and its history has a later step.</returns>
    private bool _CanRedo() => IsEditable && !IsCropping && _history is { CanRedo: true };

    /// <summary>
    /// Tells whether the edit can be brought back to the original.
    /// </summary>
    /// <returns><see langword="true"/> when the photo can be edited and differs from the original.</returns>
    private bool _CanReset() => IsEditable && !IsCropping && HasEdits;

    /// <summary>
    /// Tells whether there is an editable photo before the current one.
    /// </summary>
    /// <returns><see langword="true"/> when the current photo is not the first one.</returns>
    private bool _CanGoPrevious() => !IsCropping && _index > 0;

    /// <summary>
    /// Tells whether there is an editable photo after the current one.
    /// </summary>
    /// <returns><see langword="true"/> when the current photo is not the last one.</returns>
    private bool _CanGoNext() => !IsCropping && _index >= 0 && _index < _paths.Count - 1;

    /// <summary>
    /// Shows the original or the edited photo when the user holds or releases the original.
    /// </summary>
    /// <param name="value">The new state.</param>
    partial void OnIsShowingOriginalChanged(bool value) => _UpdateDisplay();

    /// <summary>
    /// Updates the buttons when crop mode opens or closes.
    /// </summary>
    /// <param name="value">The new state.</param>
    partial void OnIsCroppingChanged(bool value)
    {
        RotateCommand.NotifyCanExecuteChanged();
        FlipAspectCommand.NotifyCanExecuteChanged();
        ApplyCropCommand.NotifyCanExecuteChanged();
        CancelCropCommand.NotifyCanExecuteChanged();
        _UpdateState();
    }

    /// <summary>
    /// Saves the current photo, then opens the editable photo some places away.
    /// </summary>
    /// <param name="offset">-1 for the previous photo, 1 for the next one.</param>
    private void _Step(int offset)
    {
        var index = _index + offset;
        if (index < 0 || index >= _paths.Count)
        {
            return;
        }

        _Flush();
        _ShowPhoto(_paths[index]);
    }

    /// <summary>
    /// Starts showing a photo: resets the screen, then reads what the folder allows, the saved edit and the pixels in
    /// the background.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    private void _ShowPhoto(string path)
    {
        _photoCancellation?.Cancel();
        _photoCancellation?.Dispose();
        _photoCancellation = new CancellationTokenSource();
        var version = ++_photoVersion;

        PhotoPath = path;
        _index = _paths.FindIndex(other => _SamePath(other, path));
        _kind = FileKinds.FromPath(path);
        _grainSeed = ColorPipeline.GrainSeed(System.IO.Path.GetFileName(path));
        _stateLoaded = false;
        _onCard = false;
        _canWrite = false;
        _canSaveOriginal = false;
        _hasBackup = false;
        _inGesture = false;
        _cropDraft = null;
        _cropChanged = false;
        IsCropping = false;
        _history = null;
        _savedEdit = null;
        _source = null;
        _sourceIsWhole = false;
        _requestedEdge = 0;
        _rendered = null;
        _shownRenderVersion = _renderVersion;
        IsShowingOriginal = false;
        Message = string.Empty;
        StatusMessage = string.Empty;
        PresetMessage = string.Empty;
        _CloseNameBox();

        // The previews of the photo left are dropped; renders still running for it were cancelled above.
        _thumbnailRequested = false;
        _thumbnailSource = null;
        _thumbnailGeometry = null;
        _thumbnailVersion++;
        _thumbnailPending.Clear();
        foreach (var item in Presets)
        {
            item.Thumbnail = null;
        }

        // The session keeps the history of a photo edited before, so its sliders show at once; an edit that could not
        // be saved over the network stands in for the edit file, which does not have it.
        var unsaved = _unsaved.TryGetValue(path, out var kept) ? kept : null;
        _histories.TryGetValue(path, out var known);
        _edit = known?.Current ?? unsaved ?? PhotoEdit.Default;
        _SetSliders(_edit.Adjustments);
        if (unsaved is not null)
        {
            StatusMessage = Strings.Editing_SaveRetrying;
        }

        _UpdateDisplay();
        _UpdateState();

        _RequestImage(version);
        _ = _LoadStateAsync(path, version, unsaved);
    }

    /// <summary>
    /// Reads, off the user interface thread, whether the photo is on a card, whether its edit can be saved and the
    /// saved edit, then applies them unless another photo was opened meanwhile.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="version">The photo number; a newer photo makes this result stale.</param>
    /// <param name="unsaved">
    /// The edit kept in memory because it could not be saved over the network, used instead of reading the edit file;
    /// <see langword="null"/> when there is none.
    /// </param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _LoadStateAsync(string path, int version, PhotoEdit? unsaved)
    {
        var folder = System.IO.Path.GetDirectoryName(path) ?? path;
        var editable = EditRules.CanEdit(_kind);
        var (onCard, canWrite, edit, canSaveOriginal, hasBackup) = await Task.Run(() =>
        {
            var isOnCard = _Check(() => _cardGuard.IsOnCard(folder), whenFailed: true);
            var isWritable = !isOnCard && _Check(() => _editStore.CanWrite(folder), whenFailed: false);
            var canSave = isWritable && _Check(() => _originalSaver.CanSave(path), whenFailed: false);
            var backup = !isOnCard && _Check(() => _originalSaver.HasBackup(path), whenFailed: false);
            var saved = unsaved ?? PhotoEdit.Default;
            if (editable && !isOnCard && unsaved is null)
            {
                try
                {
                    saved = _editStore.Load(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                               or System.Security.SecurityException)
                {
                    // The store already turns a broken file into the default; anything else counts the same.
                    saved = PhotoEdit.Default;
                }
            }

            return (isOnCard, isWritable, saved, canSave, backup);
        }).ConfigureAwait(false);

        _uiDispatcher.Post(() =>
        {
            if (version != _photoVersion)
            {
                return;
            }

            _stateLoaded = true;
            _onCard = onCard;
            _canWrite = canWrite;
            _canSaveOriginal = canSaveOriginal;
            _hasBackup = hasBackup;

            // The edit file does not hold an edit kept in memory, so the next save must write whatever it is.
            _savedEdit = unsaved is null ? edit : null;
            if (!_histories.TryGetValue(path, out var history))
            {
                history = new EditHistory(edit);
                if (editable && !onCard)
                {
                    _histories[path] = history;
                }
            }

            _history = history;
            _SetEdit(history.Current, save: false);
        });
    }

    /// <summary>
    /// Lists the folder of the photo in the background to fill the photos ← and → step through.
    /// </summary>
    /// <param name="photoPath">The full path of the photo opened.</param>
    /// <param name="version">The photo number; a newer photo makes this result stale.</param>
    /// <returns>A task that completes when the list has been posted.</returns>
    private async Task _ListFolderAsync(string photoPath, int version)
    {
        var folder = System.IO.Path.GetDirectoryName(photoPath);
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        IReadOnlyList<PhotoItem> items;
        try
        {
            items = await Task.Run(() => _photoFolder.ListAsync(folder, PhotoSort.TakenAt, CancellationToken.None))
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException or OperationCanceledException)
        {
            return;
        }

        _uiDispatcher.Post(() =>
        {
            // Only the first photo of this opening needs the list; stepping keeps the list it came with.
            if (version != _photoVersion || PhotoPath is not { } current)
            {
                return;
            }

            _paths = _EditablePaths(items, current);
            _index = _paths.FindIndex(other => _SamePath(other, current));
            _UpdateState();
        });
    }

    /// <summary>
    /// Decodes the photo at the size shown now, unless the image decoded already has that many pixels.
    /// </summary>
    /// <param name="version">The photo number; a newer photo makes the result stale.</param>
    private void _RequestImage(int version)
    {
        if (PhotoPath is not { } path || _photoCancellation is not { } cancellation)
        {
            return;
        }

        var edge = _PreviewEdge;
        _requestedEdge = edge;
        _ = _LoadImageAsync(path, edge, version, cancellation.Token);
    }

    /// <summary>
    /// Waits off the user interface thread for the decoded photo, then shows it unless another photo was opened.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="edge">The long edge asked for.</param>
    /// <param name="version">The photo number; a newer photo makes this result stale.</param>
    /// <param name="token">Cancelled when another photo is opened.</param>
    /// <returns>A task that completes when the result has been posted.</returns>
    private async Task _LoadImageAsync(string path, int edge, int version, CancellationToken token)
    {
        DecodeResult result;
        try
        {
            result = await _cache.GetAsync(path, edge, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            result = new DecodeResult(null, DecodeError.Corrupt);
        }

        _uiDispatcher.Post(() =>
        {
            if (version != _photoVersion || edge != _requestedEdge)
            {
                return;
            }

            if (result.Image is not { } image || image.Width == 0 || image.Height == 0)
            {
                if (_source is null)
                {
                    Message = Strings.Editing_CannotOpen;
                    _UpdateState();
                }

                // Otherwise only the sharper version failed; keep editing the one that worked.
                return;
            }

            _source = image;
            _sourceIsWhole = Math.Max(image.Width, image.Height) < edge;
            Message = string.Empty;
            _UpdateState();
            _RequestRender();

            // The previews come after the photo, so they never delay it.
            _RequestThumbnailSource();
        });
    }

    /// <summary>
    /// Reads the sliders after the user moved one, and makes the result the new edit.
    /// </summary>
    /// <param name="slider">The slider that moved.</param>
    private void _OnSliderChanged(EditingSlider slider)
    {
        if (!IsEditable || _history is null)
        {
            // Values written while the photo cannot be edited are taken back.
            _SetSliders(_edit.Adjustments);
            return;
        }

        var adjustments = new AdjustmentSettings
        {
            Exposure = _exposure.Value,
            Contrast = (int)Math.Round(_contrast.Value, MidpointRounding.AwayFromZero),
            Highlights = (int)Math.Round(_highlights.Value, MidpointRounding.AwayFromZero),
            Shadows = (int)Math.Round(_shadows.Value, MidpointRounding.AwayFromZero),
            Warmth = (int)Math.Round(_warmth.Value, MidpointRounding.AwayFromZero),
            Tint = (int)Math.Round(_tint.Value, MidpointRounding.AwayFromZero),
            Saturation = (int)Math.Round(_saturation.Value, MidpointRounding.AwayFromZero),
            Fade = (int)Math.Round(_fade.Value, MidpointRounding.AwayFromZero),
            Vignette = (int)Math.Round(_vignette.Value, MidpointRounding.AwayFromZero),
            Grain = (int)Math.Round(_grain.Value, MidpointRounding.AwayFromZero),
        }.Normalize();

        // The slider may stop between two steps; show the value that is really used.
        if (slider.Value != _ValueOf(adjustments, slider))
        {
            slider.SetSilently(_ValueOf(adjustments, slider));
        }

        var edit = _edit with { Adjustments = adjustments };
        if (edit == _edit)
        {
            return;
        }

        _edit = edit;
        if (!_inGesture)
        {
            _history.Push(edit);
        }

        _AfterEditChanged(save: true);
    }

    /// <summary>
    /// Makes an edit the current one and moves the sliders to it, for undo, redo, reset and a newly opened photo.
    /// </summary>
    /// <param name="edit">The edit to show.</param>
    /// <param name="save"><see langword="false"/> when the edit comes from the edit file and needs no save.</param>
    private void _SetEdit(PhotoEdit edit, bool save = true)
    {
        _edit = edit;
        _SetSliders(edit.Adjustments);
        _AfterEditChanged(save);
    }

    /// <summary>
    /// Updates the buttons, renders the new edit and plans its save.
    /// </summary>
    /// <param name="save"><see langword="true"/> to save the edit 300 ms from now.</param>
    private void _AfterEditChanged(bool save)
    {
        _UpdateState();
        _RequestRender();
        if (_thumbnailSource is not null && _edit.Geometry != _thumbnailGeometry)
        {
            // Only crop and rotation change the previews; the sliders do not.
            _RequestThumbnails();
        }
        if (save)
        {
            _ScheduleSave();
        }
    }

    /// <summary>
    /// Moves every slider to a set of adjustments without reporting the moves as changes.
    /// </summary>
    /// <param name="adjustments">The values to show.</param>
    private void _SetSliders(AdjustmentSettings adjustments)
    {
        foreach (var slider in Sliders)
        {
            slider.SetSilently(_ValueOf(adjustments, slider));
        }
    }

    /// <summary>
    /// Gets the value of a set of adjustments that a slider shows.
    /// </summary>
    /// <param name="adjustments">The adjustments.</param>
    /// <param name="slider">One of the ten sliders.</param>
    /// <returns>The value of the slider's adjustment.</returns>
    private double _ValueOf(AdjustmentSettings adjustments, EditingSlider slider) =>
        ReferenceEquals(slider, _exposure) ? adjustments.Exposure
        : ReferenceEquals(slider, _contrast) ? adjustments.Contrast
        : ReferenceEquals(slider, _highlights) ? adjustments.Highlights
        : ReferenceEquals(slider, _shadows) ? adjustments.Shadows
        : ReferenceEquals(slider, _warmth) ? adjustments.Warmth
        : ReferenceEquals(slider, _tint) ? adjustments.Tint
        : ReferenceEquals(slider, _saturation) ? adjustments.Saturation
        : ReferenceEquals(slider, _fade) ? adjustments.Fade
        : ReferenceEquals(slider, _vignette) ? adjustments.Vignette
        : adjustments.Grain;

    /// <summary>
    /// Recomputes what can be done with the photo: whether the sliders work and why not, the titles and the tooltips
    /// and state of every button.
    /// </summary>
    private void _UpdateState()
    {
        DisabledReason = PhotoPath is null ? string.Empty
            : _onCard ? Strings.Editing_OnCardReason
            : !EditRules.CanEdit(_kind) ? Strings.Editing_OnlyJpegReason
            : _stateLoaded && !_canWrite ? Strings.Editing_ReadOnlyReason
            : string.Empty;
        IsEditable = PhotoPath is not null && _stateLoaded && _source is not null && _history is not null
                     && DisabledReason.Length == 0 && !_originalBusy;
        if (PhotoPath is null)
        {
            Message = Strings.Editing_NoPhoto;
        }

        HasEdits = _edit != PhotoEdit.Default;
        PhotoTitle = PhotoPath is not { } path ? string.Empty
            : _index >= 0 && _paths.Count > 1
                ? string.Format(CultureInfo.CurrentCulture, Strings.Editing_PhotoTitle, System.IO.Path.GetFileName(path), _index + 1, _paths.Count)
                : System.IO.Path.GetFileName(path);
        PhotoFileName = PhotoPath is { } file ? System.IO.Path.GetFileName(file) : string.Empty;
        PhotoCounter = PhotoPath is not null && _index >= 0 && _paths.Count > 1
            ? string.Format(CultureInfo.CurrentCulture, Strings.Editing_PhotoCounter, _index + 1, _paths.Count)
            : string.Empty;

        UndoHint = _CanUndo() ? Strings.Editing_UndoHint : Strings.Editing_NothingToUndo;
        RedoHint = _CanRedo() ? Strings.Editing_RedoHint : Strings.Editing_NothingToRedo;
        OriginalHint = !IsEditable && HasDisabledReason ? DisabledReason
            : HasEdits ? Strings.Editing_OriginalHint
            : Strings.Editing_NotEditedReason;
        ResetHint = !IsEditable && HasDisabledReason ? DisabledReason
            : HasEdits ? Strings.Editing_ResetHint
            : Strings.Editing_NotEditedReason;
        PreviousHint = _CanGoPrevious() ? Strings.Editing_PreviousHint : Strings.Editing_FirstPhotoReason;
        NextHint = _CanGoNext() ? Strings.Editing_NextHint : Strings.Editing_LastPhotoReason;
        CropHint = !IsEditable && HasDisabledReason ? DisabledReason : Strings.Editing_CropHint;
        ExportHint = PhotoPath is null ? Strings.Editing_NoPhoto
            : _onCard ? Strings.Editing_OnCardReason
            : Export.IsRunning ? Strings.Export_BusyReason
            : Strings.Editing_ExportTip;
        SaveOriginalLabel = _originalBusy ? Strings.Editing_SaveOriginalBusy : Strings.Editing_SaveOriginal;
        SaveOriginalHint = _originalBusy ? Strings.Editing_SaveOriginalBusy
            : HasDisabledReason ? DisabledReason
            : PhotoPath is not null && _stateLoaded && !_canSaveOriginal ? Strings.Editing_OnlyJpegReason
            : !HasEdits ? Strings.Editing_SaveOriginalNothing
            : Strings.Editing_SaveOriginalTip;
        RestoreOriginalHint = _originalBusy ? Strings.Editing_SaveOriginalBusy
            : _onCard ? Strings.Editing_OnCardReason
            : !_hasBackup ? Strings.Editing_NoBackupReason
            : Strings.Editing_RestoreOriginal;

        StartCropCommand.NotifyCanExecuteChanged();
        ExportPhotoCommand.NotifyCanExecuteChanged();
        SaveToOriginalCommand.NotifyCanExecuteChanged();
        RestoreOriginalCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        _UpdatePresetState();
    }

    /// <summary>
    /// Shows the original or the latest edited image.
    /// </summary>
    private void _UpdateDisplay() =>
        DisplayImage = IsShowingOriginal && !IsCropping && _source is not null ? _source : _rendered;

    /// <summary>
    /// Saves the edit 300 ms from now, unless another change comes first.
    /// </summary>
    private void _ScheduleSave()
    {
        var version = ++_saveVersion;
        _ = _SaveLaterAsync(version);
    }

    /// <summary>
    /// Waits for the autosave delay, then saves unless a newer change or a save in between made this one stale.
    /// </summary>
    /// <param name="version">The change number this wait belongs to.</param>
    /// <returns>A task that completes when the save has been asked for or dropped.</returns>
    private async Task _SaveLaterAsync(int version)
    {
        await Task.Delay(_autoSaveDelay, _timeProvider).ConfigureAwait(false);
        _uiDispatcher.Post(() =>
        {
            if (version == _saveVersion)
            {
                _SaveNow();
            }
        });
    }

    /// <summary>
    /// Ends a drag left open, drops the planned save and saves at once; called before leaving the photo.
    /// </summary>
    private void _Flush()
    {
        EndChange();
        _saveVersion++;
        _SaveNow();
    }

    /// <summary>
    /// Writes the current edit in the background when it differs from the one in the edit file. Saves run one after
    /// another in the order asked, so an older edit never overwrites a newer one.
    /// </summary>
    private void _SaveNow()
    {
        if (PhotoPath is not { } path || !IsEditable || _edit == _savedEdit)
        {
            return;
        }

        var edit = _edit;
        _savedEdit = edit;

        // Noted when the save is asked for; the viewing screen waits for PendingSaves before it reads the file.
        lock (_changedGate)
        {
            _changedPhotos.Add(path);
        }

        if (_unsaved.ContainsKey(path))
        {
            // A retry planned for this photo must write the newest edit, never an older one over it.
            _unsaved[path] = edit;
        }

        _QueueSave(path, edit, _photoVersion);
    }

    /// <summary>
    /// Adds a write of an edit to the end of the save chain, then reports its result on the user interface thread.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="edit">The edit to write.</param>
    /// <param name="version">The photo number when the save was asked for; a newer photo hides a local failure.</param>
    /// <returns>A task that completes once the result has been posted to the user interface thread.</returns>
    private Task _QueueSave(string path, PhotoEdit edit, int version)
    {
        var sequence = ++_saveSequence;
        _lastSaveOfPhoto[path] = sequence;
        var save = _saveChain.ContinueWith(
            _ => _Write(path, edit),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
        _saveChain = save;
        return save.ContinueWith(
            done =>
            {
                var saved = done.Result;

                // Asked here, off the user interface thread: a mapped drive may have to ask the system.
                var network = !saved && _IsNetworkPhoto(path);
                _uiDispatcher.Post(() => _AfterSave(path, edit, version, sequence, saved, network));
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    /// <summary>
    /// Shows the result of a write of an edit. A failed write of a photo on the network keeps the edit in memory and
    /// plans another try; a failed write of a local photo is only reported, as before.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="edit">The edit that was written.</param>
    /// <param name="version">The photo number when the save was asked for.</param>
    /// <param name="sequence">The number of the write; only the newest write of a photo decides what is unsaved.</param>
    /// <param name="saved">Whether the edit is in the edit file.</param>
    /// <param name="network">Whether the photo is on the network.</param>
    private void _AfterSave(string path, PhotoEdit edit, int version, long sequence, bool saved, bool network)
    {
        var newest = _lastSaveOfPhoto.TryGetValue(path, out var last) && last == sequence;
        if (newest)
        {
            _lastSaveOfPhoto.Remove(path);
        }

        var shown = version == _photoVersion;
        if (saved)
        {
            if (newest && _unsaved.Remove(path))
            {
                OnPropertyChanged(nameof(UnsavedCount));
                if (shown && StatusMessage == Strings.Editing_SaveRetrying)
                {
                    StatusMessage = string.Empty;
                }
            }

            return;
        }

        if (shown && _savedEdit == edit)
        {
            // Unknown what the file holds now; the next change or leaving the photo tries again.
            _savedEdit = null;
        }

        if (!network)
        {
            if (shown)
            {
                StatusMessage = Strings.Editing_SaveFailed;
            }

            return;
        }

        if (newest)
        {
            // A newer write of the photo is still queued otherwise, and its own result decides.
            var added = !_unsaved.ContainsKey(path);
            _unsaved[path] = edit;
            if (added)
            {
                OnPropertyChanged(nameof(UnsavedCount));
            }
        }

        if (shown)
        {
            StatusMessage = Strings.Editing_SaveRetrying;
        }

        _PlanRetry();
    }

    /// <summary>
    /// Plans the next try of the edits kept in memory, after 5 s, 15 s, 30 s and then every 30 s, unless one is already
    /// planned or running.
    /// </summary>
    private void _PlanRetry()
    {
        if (_retryPlanned || _disposed || _unsaved.Count == 0)
        {
            return;
        }

        _retryPlanned = true;
        var delay = _retryDelays[Math.Min(_retryAttempt, _retryDelays.Length - 1)];
        _ = _RetryLaterAsync(delay);
    }

    /// <summary>
    /// Waits, then writes again every edit kept in memory, in the save chain so it never passes a newer save.
    /// </summary>
    /// <param name="delay">How long to wait first.</param>
    /// <returns>A task that completes when the writes have been asked for.</returns>
    private async Task _RetryLaterAsync(TimeSpan delay)
    {
        await Task.Delay(delay, _timeProvider).ConfigureAwait(false);
        _uiDispatcher.Post(_RetryUnsaved);
    }

    /// <summary>
    /// Writes again every edit kept in memory; when all results are in, plans the next try if some are still unsaved.
    /// </summary>
    private void _RetryUnsaved()
    {
        if (_disposed || _unsaved.Count == 0)
        {
            _retryPlanned = false;
            _retryAttempt = 0;
            return;
        }

        Task last = Task.CompletedTask;
        foreach (var (path, edit) in _unsaved.ToList())
        {
            last = _QueueSave(path, edit, _CurrentVersionOf(path));
        }

        _ = last.ContinueWith(
            _ => _uiDispatcher.Post(_AfterRetry),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    /// <summary>
    /// Ends a try of the edits kept in memory: plans the next one with a longer wait while some are still unsaved.
    /// </summary>
    private void _AfterRetry()
    {
        _retryPlanned = false;
        if (_unsaved.Count == 0)
        {
            _retryAttempt = 0;
            return;
        }

        _retryAttempt++;
        _PlanRetry();
    }

    /// <summary>
    /// Gets the photo number to report a retried save with: the one shown when it is that photo, so the status line
    /// follows the result, and one no photo has otherwise.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <returns>The photo number.</returns>
    private int _CurrentVersionOf(string path) =>
        PhotoPath is { } shown && _SamePath(shown, path) ? _photoVersion : _NoPhotoVersion;

    /// <summary>
    /// Forgets the edits kept in memory of some photos, because their edit file was replaced in another way.
    /// </summary>
    /// <param name="photoPaths">The full paths of the photos.</param>
    private void _ForgetUnsaved(IEnumerable<string> photoPaths)
    {
        var removed = false;
        foreach (var path in photoPaths)
        {
            removed |= _unsaved.Remove(path);
        }

        if (removed)
        {
            OnPropertyChanged(nameof(UnsavedCount));
        }
    }

    /// <summary>
    /// Tells whether a photo is on the network, turning an unexpected failure of the check into "no".
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <returns><see langword="true"/> when the photo is known to be on the network.</returns>
    private bool _IsNetworkPhoto(string path)
    {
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
    /// Writes an edit to the edit file, turning an expected failure into a result.
    /// </summary>
    /// <param name="path">The full path of the photo.</param>
    /// <param name="edit">The edit to write.</param>
    /// <returns><see langword="true"/> when the edit was written.</returns>
    private bool _Write(string path, PhotoEdit edit)
    {
        try
        {
            _editStore.Save(path, edit);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// Asks the render thread for the current edit, starting it when idle. A request still waiting is replaced, so
    /// only the newest edit is rendered next.
    /// </summary>
    private void _RequestRender()
    {
        if (_source is not { } source)
        {
            return;
        }

        // Crop mode shows the whole photo, turned and straightened, so the crop frame can be drawn over it.
        var edit = _cropDraft is { } draft ? _edit with { Geometry = _Uncropped(draft) } : _edit;
        var request = new _RenderRequest(++_renderVersion, _photoVersion, source, edit, _grainSeed, Stopwatch.GetTimestamp());
        lock (_renderGate)
        {
            _pendingRender = request;
            if (_rendering)
            {
                return;
            }

            _rendering = true;
        }

        _ = Task.Run(_RenderLoop);
    }

    /// <summary>
    /// Renders the waiting requests one by one, always the newest, until none is left. Runs off the user interface
    /// thread, one loop at a time.
    /// </summary>
    private void _RenderLoop()
    {
        while (true)
        {
            _RenderRequest request;
            lock (_renderGate)
            {
                if (_pendingRender is null)
                {
                    _rendering = false;
                    return;
                }

                request = _pendingRender;
                _pendingRender = null;
            }

            PixelImage? result;
            try
            {
                result = _Render(request);
            }
            catch (ArgumentException)
            {
                // A malformed image cannot be edited; the original stays on screen.
                result = null;
            }

            _uiDispatcher.Post(() => _ApplyRender(request, result));
        }
    }

    /// <summary>
    /// Shows a rendered image unless it belongs to another photo or a newer result is already shown.
    /// </summary>
    /// <param name="request">The request that was rendered.</param>
    /// <param name="result">The rendered image, or <see langword="null"/> when rendering failed.</param>
    private void _ApplyRender(_RenderRequest request, PixelImage? result)
    {
        if (request.PhotoVersion != _photoVersion || request.Version <= _shownRenderVersion || result is null)
        {
            _Recycle(result);
            return;
        }

        _shownRenderVersion = request.Version;
        var previous = _rendered;
        _rendered = result;
        _UpdateDisplay();
        _Recycle(previous);

        LastUpdateMilliseconds = Stopwatch.GetElapsedTime(request.Timestamp).TotalMilliseconds;
        Trace.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Editing: {result.Width}x{result.Height} updated in {LastUpdateMilliseconds:0.0} ms"));
    }

    /// <summary>
    /// Gives the pixel buffer of an image no longer shown back to the render thread.
    /// </summary>
    /// <param name="image">The image, or <see langword="null"/>.</param>
    private void _Recycle(PixelImage? image)
    {
        if (image is not null && !ReferenceEquals(image, _source) && image.Bgra.Length > 0)
        {
            _freeBuffers.Add(image.Bgra);
        }
    }

    /// <summary>
    /// Renders one request: the geometry of the edit through <see cref="IPhotoRenderer"/>, kept while only colours
    /// change, then the colours through <see cref="ColorPipeline"/>, as <see cref="IPhotoRenderer.Render"/> does.
    /// </summary>
    /// <param name="request">The request to render.</param>
    /// <returns>The edited image.</returns>
    private PixelImage _Render(_RenderRequest request)
    {
        var geometry = request.Edit.Geometry;
        if (_base is null || !ReferenceEquals(_baseSource, request.Source) || _baseGeometry != geometry)
        {
            // Default adjustments leave every byte as it is, so this is the geometry step alone.
            _base = _renderer.Render(request.Source, new PhotoEdit(AdjustmentSettings.Default, geometry), request.Seed);
            _baseSource = request.Source;
            _baseGeometry = geometry;
        }

        var width = _base.Width;
        var height = _base.Height;
        var length = width * height * 4;
        var pixels = _TakeBuffer(length);
        Buffer.BlockCopy(_base.Bgra, 0, pixels, 0, length);
        _ApplyColors(pixels, width, height, request.Edit.Adjustments, request.Seed);
        return new PixelImage(width, height, pixels);
    }

    /// <summary>
    /// Gets a pixel buffer of an exact length, reusing a buffer of a replaced result when one fits.
    /// </summary>
    /// <param name="length">The number of bytes needed.</param>
    /// <returns>A buffer of <paramref name="length"/> bytes; its content is overwritten by the caller.</returns>
    private byte[] _TakeBuffer(int length)
    {
        while (_freeBuffers.TryTake(out var buffer))
        {
            if (buffer.Length == length)
            {
                return buffer;
            }

            // A buffer of another size belongs to a photo no longer edited; let it go.
        }

        return new byte[length];
    }

    /// <summary>
    /// Applies the colour adjustments, split by rows over several threads when no adjustment depends on the position
    /// of a pixel.
    /// </summary>
    /// <param name="pixels">The pixels after the geometry step.</param>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="adjustments">The adjustments to apply.</param>
    /// <param name="seed">The grain seed of the photo.</param>
    /// <remarks>
    /// Vignette and grain depend on where a pixel is in the whole image, which <see cref="ColorPipeline.Apply"/> only
    /// knows when it gets the whole image; with either of them on, the image is done in one piece.
    /// </remarks>
    private static void _ApplyColors(byte[] pixels, int width, int height, AdjustmentSettings adjustments, uint seed)
    {
        var bands = Math.Min(Environment.ProcessorCount, height / _MinRowsPerBand);
        if (adjustments.Vignette != 0 || adjustments.Grain != 0 || bands < 2)
        {
            ColorPipeline.Apply(pixels, width, height, adjustments, seed);
            return;
        }

        Parallel.For(0, bands, band =>
        {
            var top = height * band / bands;
            var bottom = height * (band + 1) / bands;
            var rows = bottom - top;
            ColorPipeline.Apply(pixels.AsSpan(top * width * 4, rows * width * 4), width, rows, adjustments, seed);
        });
    }

    /// <summary>
    /// Gets the long edge the photo is decoded at: the size of the stage, never above 1920 px.
    /// </summary>
    private int _PreviewEdge => Math.Min(_viewportEdge > 0 ? _viewportEdge : _MaxPreviewEdge, _MaxPreviewEdge);

    /// <summary>
    /// Picks the photos ← and → step through: the photos that can be edited, plus the one opened.
    /// </summary>
    /// <param name="photos">The photos of the folder, in order.</param>
    /// <param name="photoPath">The full path of the photo opened.</param>
    /// <returns>The paths of the photos, in order.</returns>
    private static List<string> _EditablePaths(IReadOnlyList<PhotoItem> photos, string photoPath)
    {
        var paths = photos
            .Where(item => EditRules.CanEdit(item.Kind) || item.AllPaths.Any(path => _SamePath(path, photoPath)))
            .Select(item => item.AllPaths.Any(path => _SamePath(path, photoPath)) ? photoPath : item.Primary.Path)
            .ToList();
        if (!paths.Any(path => _SamePath(path, photoPath)))
        {
            paths.Insert(0, photoPath);
        }

        return paths;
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
    /// Compares two file paths, ignoring case and the kind of separator.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path.</param>
    /// <returns><see langword="true"/> when both name the same file.</returns>
    private static bool _SamePath(string first, string second) =>
        string.Equals(first.Replace('\\', '/'), second.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// One edit to render.
    /// </summary>
    /// <param name="Version">The request number; a larger number is a newer edit.</param>
    /// <param name="PhotoVersion">The number of the photo the request belongs to.</param>
    /// <param name="Source">The decoded photo.</param>
    /// <param name="Edit">The edit to apply.</param>
    /// <param name="Seed">The grain seed of the photo.</param>
    /// <param name="Timestamp">When the edit was made, from <see cref="Stopwatch.GetTimestamp"/>.</param>
    private sealed record _RenderRequest(
        int Version, int PhotoVersion, PixelImage Source, PhotoEdit Edit, uint Seed, long Timestamp);

    /// <summary>
    /// What happened when presets were imported from a folder.
    /// </summary>
    private enum _ImportOutcome
    {
        /// <summary>The presets of the file were added.</summary>
        Imported,

        /// <summary>The folder has no preset file.</summary>
        Missing,

        /// <summary>The preset file could not be read.</summary>
        ReadFailed,

        /// <summary>The preset file is not a preset file of this app.</summary>
        Invalid,

        /// <summary>The presets were read but the catalog could not write its file.</summary>
        WriteFailed,
    }
}
