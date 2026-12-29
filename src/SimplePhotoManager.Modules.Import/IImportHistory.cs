namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// The list of files imported before.
/// </summary>
public interface IImportHistory
{
    /// <summary>
    /// Looks for a file that was imported before.
    /// </summary>
    /// <param name="fileName">The original file name.</param>
    /// <param name="length">The size of the file in bytes.</param>
    /// <param name="takenAt">The time the photo was taken, in UTC.</param>
    /// <returns>The matching record, or <see langword="null"/> when there is none.</returns>
    ImportRecord? Find(string fileName, long length, DateTime takenAt);

    /// <summary>
    /// Adds a record of an imported file.
    /// </summary>
    /// <param name="record">The record to add.</param>
    void Add(ImportRecord record);

    /// <summary>
    /// Writes the records that are not saved yet to import-history.json.
    /// </summary>
    void Flush();
}
