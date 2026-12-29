using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// Saves the edit of a photo into the photo file, keeping the first original in <c>.photo/originals/</c>.
/// </summary>
internal sealed class OriginalSaver : IOriginalSaver
{
    private const int _Quality = 95;

    private readonly IExportEncoder _encoder;
    private readonly IEditStore _editStore;
    private readonly IOriginalFiles _originals;
    private readonly IReadOnlyFiles _files;

    /// <summary>
    /// Creates the saver; it replaces photos only through <see cref="IOriginalFiles"/>.
    /// </summary>
    /// <param name="encoder">Turns the photo and its edit into a JPEG stream.</param>
    /// <param name="editStore">Loads the saved edit and sets it back to the default.</param>
    /// <param name="originals">Keeps the first original and replaces the photo.</param>
    /// <param name="files">The read-only access used to read the current photo.</param>
    public OriginalSaver(IExportEncoder encoder, IEditStore editStore, IOriginalFiles originals, IReadOnlyFiles files)
    {
        _encoder = encoder;
        _editStore = editStore;
        _originals = originals;
        _files = files;
    }

    /// <inheritdoc/>
    /// <remarks>A folder on a memory card is never writable for <see cref="IEditStore"/>, so it is refused too.</remarks>
    public bool CanSave(string photoPath)
    {
        if (string.IsNullOrEmpty(photoPath) || FileKinds.FromPath(photoPath) != FileKind.Jpeg)
        {
            return false;
        }

        var directory = Path.GetDirectoryName(photoPath);
        return !string.IsNullOrEmpty(directory) && _editStore.CanWrite(directory) && _files.FileExists(photoPath);
    }

    /// <inheritdoc/>
    /// <remarks>A photo on a memory card has no backup.</remarks>
    public bool HasBackup(string photoPath)
    {
        try
        {
            return !string.IsNullOrEmpty(photoPath) && _originals.HasBackup(photoPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Returns <see cref="SaveOriginalOutcome.NotAllowed"/> when <see cref="CanSave"/> is <see langword="false"/>,
    /// <see cref="SaveOriginalOutcome.NothingToSave"/> when the saved edit is the default, and
    /// <see cref="SaveOriginalOutcome.Failed"/> when any step fails; a failure before the replacement leaves the photo
    /// unchanged. The photo is encoded from its current content, at quality 95, full size, keeping the GPS position.
    /// </remarks>
    public SaveOriginalOutcome Save(string photoPath)
    {
        if (!CanSave(photoPath))
        {
            return SaveOriginalOutcome.NotAllowed;
        }

        try
        {
            var edit = _editStore.Load(photoPath);
            if (edit == PhotoEdit.Default)
            {
                return SaveOriginalOutcome.NothingToSave;
            }

            _originals.EnsureBackup(photoPath);

            using var encoded = new MemoryStream();
            using (var source = _files.OpenRead(photoPath))
            {
                _encoder.Encode(
                    source, Path.GetFileName(photoPath), encoded, edit, _Quality, maxLongEdge: null, keepGps: true);
            }

            encoded.Position = 0;
            _originals.Replace(photoPath, encoded);

            // The pixels now carry the edit; keeping it would apply it a second time.
            _editStore.Save(photoPath, PhotoEdit.Default);
            return SaveOriginalOutcome.Saved;
        }
        catch (Exception)
        {
            // Any failure (damaged photo, disk error, wrong backup copy) is reported, never thrown to the screen.
            return SaveOriginalOutcome.Failed;
        }
    }

    /// <inheritdoc/>
    /// <remarks>Returns <see cref="SaveOriginalOutcome.Failed"/> when the backup cannot be copied back.</remarks>
    public SaveOriginalOutcome Restore(string photoPath)
    {
        if (!HasBackup(photoPath))
        {
            return SaveOriginalOutcome.NotAllowed;
        }

        try
        {
            _originals.Restore(photoPath);
            _editStore.Save(photoPath, PhotoEdit.Default);
            return SaveOriginalOutcome.Saved;
        }
        catch (Exception)
        {
            // Reported to the screen as a failure, like Save.
            return SaveOriginalOutcome.Failed;
        }
    }
}
