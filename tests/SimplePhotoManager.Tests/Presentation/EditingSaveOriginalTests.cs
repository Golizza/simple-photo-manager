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
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

/// <summary>
/// An <see cref="IDialogs"/> that gives a fixed answer to every question and counts the questions.
/// </summary>
internal sealed class SaveOriginalDialogs : DialogsFake
{
    private readonly bool _answer;
    private int _asked;

    /// <summary>
    /// Initializes the fake.
    /// </summary>
    /// <param name="answer">What every confirmation answers.</param>
    public SaveOriginalDialogs(bool answer) => _answer = answer;

    /// <summary>
    /// Gets the number of confirmations asked.
    /// </summary>
    public int Asked => Volatile.Read(ref _asked);

    /// <inheritdoc/>
    public override Task<bool> ConfirmAsync(string title, string message, string confirmLabel)
    {
        Interlocked.Increment(ref _asked);
        return Task.FromResult(_answer);
    }

}

/// <summary>
/// An <see cref="IOriginalSaver"/> that counts the calls and, like the real one, sets the saved edit to the default.
/// </summary>
internal sealed class SaveOriginalFakeSaver : IOriginalSaver
{
    private readonly IEditStore _store;
    private int _saves;

    /// <summary>
    /// Initializes the fake.
    /// </summary>
    /// <param name="store">The store whose edit is reset by a save.</param>
    public SaveOriginalFakeSaver(IEditStore store) => _store = store;

    /// <summary>
    /// Gets the number of calls to <see cref="Save"/>.
    /// </summary>
    public int Saves => Volatile.Read(ref _saves);

    /// <inheritdoc/>
    public bool CanSave(string photoPath) => true;

    /// <inheritdoc/>
    public bool HasBackup(string photoPath) => Saves > 0;

    /// <inheritdoc/>
    public SaveOriginalOutcome Save(string photoPath)
    {
        Interlocked.Increment(ref _saves);
        _store.Save(photoPath, PhotoEdit.Default);
        return SaveOriginalOutcome.Saved;
    }

    /// <inheritdoc/>
    public SaveOriginalOutcome Restore(string photoPath)
    {
        _store.Save(photoPath, PhotoEdit.Default);
        return SaveOriginalOutcome.Saved;
    }
}

[Collection("AppData")]
public sealed class EditingSaveOriginalTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spm-3-10-vm-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = new();

    /// <summary>
    /// Creates the temporary folder that holds the photos.
    /// </summary>
    public EditingSaveOriginalTests() => Directory.CreateDirectory(Folder);

    private string Folder => Path.Combine(_root, "Photos");

    /// <summary>
    /// Deletes the temporary folder and the services.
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
    /// Everything a test needs: the screen and the fakes behind it.
    /// </summary>
    private sealed class Harness
    {
        public required ShellViewModel Shell { get; init; }

        public required EditedFakeDecoder Decoder { get; init; }

        public required IEditStore Store { get; init; }

        public required SaveOriginalDialogs Dialogs { get; init; }

        public required SaveOriginalFakeSaver Saver { get; init; }

        public EditingViewModel Editing => Shell.Editing;
    }

    /// <summary>
    /// Builds the app services over in-memory fakes, with one photo <c>A.jpg</c> in the folder.
    /// </summary>
    /// <param name="confirm">What the confirmation box answers.</param>
    /// <returns>The harness.</returns>
    private Harness Build(bool confirm)
    {
        File.WriteAllBytes(Path.Combine(Folder, "A.jpg"), Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray());
        var decoder = new EditedFakeDecoder();
        var dialogs = new SaveOriginalDialogs(confirm);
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
        services.AddSingleton<IPhotoFolder>(new EditedFakePhotoFolder(Folder, [("A.jpg", FileKind.Jpeg)]));
        services.AddSingleton<IImageDecoder>(decoder);
        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), 64L * 1024 * 1024));
        services.AddSingleton<IUiDispatcher>(new TreeDispatcher());
        services.AddSingleton<IDialogs>(dialogs);
        services.AddSingleton<IOriginalSaver>(
            provider => new SaveOriginalFakeSaver(provider.GetRequiredService<IEditStore>()));
        services.AddPresentationModule();
        var built = services.BuildServiceProvider();
        _providers.Add(built);
        return new Harness
        {
            Shell = built.GetRequiredService<ShellViewModel>(),
            Decoder = decoder,
            Store = built.GetRequiredService<IEditStore>(),
            Dialogs = dialogs,
            Saver = (SaveOriginalFakeSaver)built.GetRequiredService<IOriginalSaver>(),
        };
    }

    /// <summary>
    /// Opens the editing screen on the photo and sets the exposure to +1, waiting until the edit is on disk.
    /// </summary>
    /// <param name="h">The harness.</param>
    /// <param name="path">The full path of the photo.</param>
    private static async Task OpenAndBrightenAsync(Harness h, string path)
    {
        h.Shell.OpenEditing(path);
        await TestWait.WaitUntilAsync(() => h.Editing.IsEditable && h.Editing.DisplayImage is not null, "the editing screen is ready");
        h.Editing.Sliders[0].Value = 1.0;
        await TestWait.WaitUntilAsync(() => h.Store.Load(path) != PhotoEdit.Default, "the edit is saved");
    }

    [Fact]
    public async Task test_TC_3_10_15_save_reloads_the_photo()
    {
        var h = Build(confirm: true);
        var a = Path.Combine(Folder, "A.jpg");
        await OpenAndBrightenAsync(h, a);
        Assert.True(h.Editing.UndoCommand.CanExecute(null), "Undo is not ready before the save");
        var decodedBefore = h.Decoder.Requests.Count(r => r.Path == a);

        await h.Editing.SaveToOriginalCommand.ExecuteAsync(null);

        await TestWait.WaitUntilAsync(() => h.Editing.StatusMessage == Strings.Editing_SaveOriginalDone, "the done message");
        await TestWait.WaitUntilAsync(
            () => h.Editing.Sliders.All(s => s.Value == 0.0) && h.Editing.DisplayImage is not null,
            "the sliders are back to 0");
        Assert.Equal(1, h.Saver.Saves);
        Assert.False(h.Editing.UndoCommand.CanExecute(null), "Undo can still go back over the save");
        Assert.Equal(Strings.Editing_SaveOriginalDone, h.Editing.StatusMessage);
        await TestWait.WaitUntilAsync(
            () => h.Decoder.Requests.Count(r => r.Path == a) > decodedBefore,
            "the photo is decoded again, which needs ImageCache.Invalidate");
    }

    [Fact]
    public async Task test_TC_3_10_16_declined_confirmation()
    {
        var h = Build(confirm: false);
        var a = Path.Combine(Folder, "A.jpg");
        await OpenAndBrightenAsync(h, a);

        await h.Editing.SaveToOriginalCommand.ExecuteAsync(null);

        Assert.Equal(1, h.Dialogs.Asked);
        Assert.Equal(0, h.Saver.Saves);
    }
}
