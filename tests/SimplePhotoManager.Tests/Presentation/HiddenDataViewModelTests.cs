using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using SimplePhotoManager.Tests.Platform;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

/// <summary>
/// An <see cref="IHiddenDataCleaner"/> that answers with prepared counts and records the calls.
/// </summary>
internal sealed class HiddenDataFakeCleaner : IHiddenDataCleaner
{
    private readonly HiddenDataSummary[] _measures;
    private readonly HiddenDataSummary _cleaned;
    private int _measureCalls;
    private int _cleanCalls;

    /// <summary>
    /// Creates the fake.
    /// </summary>
    /// <param name="cleaned">What <see cref="Clean"/> answers.</param>
    /// <param name="measures">What <see cref="Measure"/> answers, one for each call; the last one is repeated.</param>
    public HiddenDataFakeCleaner(HiddenDataSummary cleaned, params HiddenDataSummary[] measures)
    {
        _cleaned = cleaned;
        _measures = measures;
    }

    /// <summary>
    /// Gets how many times <see cref="Measure"/> was called.
    /// </summary>
    public int MeasureCalls => Volatile.Read(ref _measureCalls);

    /// <summary>
    /// Gets how many times <see cref="Clean"/> was called.
    /// </summary>
    public int CleanCalls => Volatile.Read(ref _cleanCalls);

    /// <inheritdoc/>
    public HiddenDataSummary Measure(CancellationToken ct)
    {
        var call = Interlocked.Increment(ref _measureCalls) - 1;
        return _measures[Math.Min(call, _measures.Length - 1)];
    }

    /// <inheritdoc/>
    public HiddenDataSummary Clean(IProgress<int>? progress, CancellationToken ct)
    {
        Interlocked.Increment(ref _cleanCalls);
        return _cleaned;
    }
}

/// <summary>
/// An <see cref="IDialogs"/> that records the confirmation questions and gives a prepared answer.
/// </summary>
internal sealed class HiddenDataFakeDialogs : DialogsFake
{
    private readonly bool _answer;

    /// <summary>
    /// Creates the fake.
    /// </summary>
    /// <param name="answer">What every confirmation box answers.</param>
    public HiddenDataFakeDialogs(bool answer) => _answer = answer;

    /// <summary>
    /// Gets the questions asked so far.
    /// </summary>
    public List<(string Title, string Message, string ConfirmLabel)> Questions { get; } = new();

    /// <inheritdoc/>
    public override Task<bool> ConfirmAsync(string title, string message, string confirmLabel)
    {
        Questions.Add((title, message, confirmLabel));
        return Task.FromResult(_answer);
    }

}

/// <summary>
/// An <see cref="IPhotoFolder"/> over one in-memory folder that counts how many times the folder was listed.
/// </summary>
internal sealed class HiddenDataFakePhotoFolder : PhotoFolderFake
{
    private readonly string _directory;
    private readonly string[] _names;
    private int _listings;

    /// <summary>
    /// Creates the fake.
    /// </summary>
    /// <param name="directory">The full path of the only folder.</param>
    /// <param name="names">The file names of its photos.</param>
    public HiddenDataFakePhotoFolder(string directory, params string[] names)
    {
        _directory = directory;
        _names = names;
    }

    /// <summary>
    /// Gets how many times the folder was listed.
    /// </summary>
    public int Listings => Volatile.Read(ref _listings);

    /// <inheritdoc/>
    public override Task<IReadOnlyList<PhotoItem>> ListAsync(string directory, PhotoSort sort, CancellationToken ct)
    {
        Interlocked.Increment(ref _listings);
        var items = _names
            .Select((name, i) => new PhotoItem(
                new FileEntry(Path.Combine(_directory, name), 100, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc)),
                FileKind.Jpeg,
                null,
                new DateTime(2026, 12, 21, 9, i, 0)))
            .ToList();
        return Task.FromResult<IReadOnlyList<PhotoItem>>(items);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListRoots() => [_directory];

    /// <inheritdoc/>
    public override IReadOnlyList<string> ListSubfolders(string directory) => [];
}

/// <summary>
/// Tests of the hidden data block of the settings screen.
/// </summary>
[Collection("AppData")]
public sealed class HiddenDataViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-5-14-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photo.
    /// </summary>
    public HiddenDataViewModelTests() => Directory.CreateDirectory(Folder);

    private string Folder => Path.Combine(_root, "Photos");

    /// <summary>
    /// Deletes the temporary folders and the services.
    /// </summary>
    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>
    /// Everything a test needs: the block and the fakes behind it.
    /// </summary>
    private sealed class Harness
    {
        public required ShellViewModel Shell { get; init; }

        public required HiddenDataViewModel HiddenData { get; init; }

        public required HiddenDataFakeCleaner Cleaner { get; init; }

        public required HiddenDataFakeDialogs Dialogs { get; init; }

        public required HiddenDataFakePhotoFolder PhotoFolder { get; init; }
    }

    /// <summary>
    /// Builds the screens over in-memory fakes, and the block over a fake cleaner and a fake confirmation box.
    /// </summary>
    /// <param name="cleaner">The fake cleaner.</param>
    /// <param name="confirm">What the confirmation box answers.</param>
    /// <returns>The harness.</returns>
    private Harness Build(HiddenDataFakeCleaner cleaner, bool confirm)
    {
        File.WriteAllBytes(Path.Combine(Folder, "A.JPG"), Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray());
        var photoFolder = new HiddenDataFakePhotoFolder(Folder, "A.JPG");
        var dialogs = new HiddenDataFakeDialogs(confirm);
        var dispatcher = new TreeDispatcher();
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();
        services.AddSingleton<IAppDataFiles>(new MemoryAppDataFiles());
        services.AddSingleton<IAppPaths>(new FixedAppPaths { PicturesDirectory = Folder });
        services.AddSingleton<IFileExplorer>(new RecordingFileExplorer());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhotoFolder>(photoFolder);
        services.AddSingleton<IImageDecoder>(new EditedFakeDecoder());
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(dispatcher);
        services.AddSingleton<IDialogs>(dialogs);
        services.AddPresentationModule();
        var built = services.BuildServiceProvider();
        _providers.Add(built);
        var shell = built.GetRequiredService<ShellViewModel>();
        return new Harness
        {
            Shell = shell,
            HiddenData = new HiddenDataViewModel(cleaner, dialogs, dispatcher, shell.Viewing, shell.Editing),
            Cleaner = cleaner,
            Dialogs = dialogs,
            PhotoFolder = photoFolder,
        };
    }

    [Fact]
    public async Task test_TC_5_14_13_confirm_warns_about_originals_and_no_means_no()
    {
        var found = new HiddenDataSummary(2, 3, 1, 1, 4096, 0);
        var h = Build(new HiddenDataFakeCleaner(found, found), confirm: false);
        await h.HiddenData.MeasureCommand.ExecuteAsync(null);

        await h.HiddenData.ClearCommand.ExecuteAsync(null);

        var question = Assert.Single(h.Dialogs.Questions);
        var warning = string.Format(CultureInfo.CurrentCulture, Strings.Settings_HiddenDataConfirmOriginals, 1);
        Assert.Contains(warning, question.Message);
        Assert.Equal(0, h.Cleaner.CleanCalls);
    }

    [Fact]
    public async Task test_TC_5_14_14_yes_cleans_measures_again_and_viewing_reads_folder_again()
    {
        var found = new HiddenDataSummary(2, 3, 1, 1, 4096, 0);
        var nothing = new HiddenDataSummary(0, 0, 0, 0, 0, 0);
        var h = Build(new HiddenDataFakeCleaner(found, found, nothing), confirm: true);
        h.Shell.OpenViewing(Folder);
        await TestWait.WaitUntilAsync(() => h.PhotoFolder.Listings >= 1, "the folder is listed once");
        var before = h.PhotoFolder.Listings;
        await h.HiddenData.MeasureCommand.ExecuteAsync(null);
        var measuresBefore = h.Cleaner.MeasureCalls;

        await h.HiddenData.ClearCommand.ExecuteAsync(null);

        Assert.Equal(1, h.Cleaner.CleanCalls);
        Assert.Equal(measuresBefore + 1, h.Cleaner.MeasureCalls);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, Strings.Settings_HiddenDataDone, 2), h.HiddenData.StatusMessage);
        await TestWait.WaitUntilAsync(() => h.PhotoFolder.Listings > before, "the viewing screen lists the open folder again");
    }

    [Fact]
    public async Task test_TC_5_14_15_nothing_to_delete_disables_button()
    {
        var nothing = new HiddenDataSummary(0, 0, 0, 0, 0, 0);
        var h = Build(new HiddenDataFakeCleaner(nothing, nothing), confirm: true);

        await h.HiddenData.MeasureCommand.ExecuteAsync(null);

        Assert.False(h.HiddenData.ClearCommand.CanExecute(null));
        Assert.Equal(Strings.Settings_HiddenDataEmpty, h.HiddenData.SummaryText);
    }
}
