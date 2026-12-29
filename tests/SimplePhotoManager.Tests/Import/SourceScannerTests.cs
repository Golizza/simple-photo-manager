using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

/// <summary>
/// A memory stream that remembers whether it was disposed.
/// </summary>
internal sealed class TrackedStream : MemoryStream
{
    /// <summary>
    /// Creates a stream over the given bytes.
    /// </summary>
    /// <param name="bytes">The content of the stream.</param>
    public TrackedStream(byte[] bytes) : base(bytes)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the stream was closed.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}

/// <summary>
/// A fake <see cref="IReadOnlyFiles"/> that lists a fixed set of files without touching the disk.
/// </summary>
internal sealed class FakeReadOnlyFiles : ReadOnlyFilesFake
{
    /// <summary>
    /// Gets the files returned by <see cref="Enumerate"/> for a recursive call.
    /// </summary>
    public List<FileEntry> Files { get; } = new();

    /// <summary>
    /// Gets the paths for which <see cref="FileExists"/> returns <see langword="true"/>.
    /// </summary>
    public HashSet<string> Existing { get; } = new();

    /// <summary>
    /// Gets every stream handed out by <see cref="OpenRead"/>.
    /// </summary>
    public List<TrackedStream> Opened { get; } = new();

    /// <inheritdoc/>
    public override bool FileExists(string path) => Existing.Contains(path);

    /// <inheritdoc/>
    public override bool DirectoryExists(string path) => false;

    /// <inheritdoc/>
    public override bool IsNetworkPath(string path) => false;

    /// <inheritdoc/>
    public override bool CanReach(string path, TimeSpan timeout) => false;

    /// <inheritdoc/>
    public override IEnumerable<FileEntry> Enumerate(string directory, bool recursive)
    {
        if (!recursive)
        {
            return Array.Empty<FileEntry>();
        }

        return Files.Where(f => f.Path.StartsWith(directory + "/", StringComparison.Ordinal)).ToList();
    }

    /// <inheritdoc/>
    public override IEnumerable<string> EnumerateDirectories(string directory) => Array.Empty<string>();

    /// <inheritdoc/>
    public override IReadOnlyList<string> GetRoots() => Array.Empty<string>();

    /// <inheritdoc/>
    public override string GetVolumeLabel(string root) => "";

    /// <inheritdoc/>
    public override Stream OpenRead(string path)
    {
        var stream = new TrackedStream(new byte[10]);
        Opened.Add(stream);
        return stream;
    }
}

/// <summary>
/// A fake <see cref="IMetadataReader"/> whose answer depends on the file name.
/// </summary>
internal sealed class FakeMetadataReader : IMetadataReader
{
    private readonly Func<string, PhotoMetadata> _answer;

    /// <summary>
    /// Creates a reader that answers with the given function.
    /// </summary>
    /// <param name="answer">Maps a file name to its metadata.</param>
    public FakeMetadataReader(Func<string, PhotoMetadata> answer) => _answer = answer;

    /// <inheritdoc/>
    public PhotoMetadata Read(Stream stream, string fileName) => _answer(fileName);
}

/// <summary>
/// A fake <see cref="IImportHistory"/> that records every <see cref="Find"/> call.
/// </summary>
internal sealed class FakeImportHistory : IImportHistory
{
    private readonly Func<string, long, DateTime, ImportRecord?> _answer;

    /// <summary>
    /// Creates a history that answers with the given function.
    /// </summary>
    /// <param name="answer">Maps the arguments of <see cref="Find"/> to a record.</param>
    public FakeImportHistory(Func<string, long, DateTime, ImportRecord?> answer) => _answer = answer;

    /// <summary>
    /// Gets the arguments of every <see cref="Find"/> call.
    /// </summary>
    public List<(string FileName, long Length, DateTime TakenAt)> Calls { get; } = new();

    /// <inheritdoc/>
    public ImportRecord? Find(string fileName, long length, DateTime takenAt)
    {
        Calls.Add((fileName, length, takenAt));
        return _answer(fileName, length, takenAt);
    }

    /// <inheritdoc/>
    public void Add(ImportRecord record)
    {
    }

    /// <inheritdoc/>
    public void Flush()
    {
    }
}

/// <summary>
/// A fake <see cref="ICardGuard"/> whose answer depends on the path.
/// </summary>
internal sealed class FakeCardGuard : ICardGuard
{
    private readonly Func<string, bool> _answer;

    /// <summary>
    /// Creates a guard that answers with the given function.
    /// </summary>
    /// <param name="answer">Maps a path to whether it is on a card.</param>
    public FakeCardGuard(Func<string, bool> answer) => _answer = answer;

    /// <inheritdoc/>
    public bool IsOnCard(string path) => _answer(path);
}

/// <summary>
/// A <see cref="TimeProvider"/> whose local time zone is fixed at UTC+7.
/// </summary>
internal sealed class ZoneTimeProvider : TimeProvider
{
    private static readonly TimeZoneInfo Zone =
        TimeZoneInfo.CreateCustomTimeZone("UTC+7", TimeSpan.FromHours(7), "UTC+7", "UTC+7");

    /// <inheritdoc/>
    public override TimeZoneInfo LocalTimeZone => Zone;
}

/// <summary>
/// Builds the import module on top of fake dependencies.
/// </summary>
internal static class ImportTestServices
{
    /// <summary>
    /// Registers the import module and the given fakes, then builds the provider.
    /// </summary>
    /// <param name="files">The fake file access.</param>
    /// <param name="reader">The fake metadata reader.</param>
    /// <param name="history">The fake import history.</param>
    /// <param name="guard">The fake card guard.</param>
    /// <returns>The service provider.</returns>
    public static IServiceProvider Build(
        IReadOnlyFiles files, IMetadataReader reader, IImportHistory history, ICardGuard guard)
    {
        var services = new ServiceCollection().AddImportModule();
        services.AddSingleton(files);
        services.AddSingleton(reader);
        services.AddSingleton(history);
        services.AddSingleton(guard);
        services.AddSingleton<TimeProvider>(new ZoneTimeProvider());
        return services.BuildServiceProvider();
    }
}

public class SourceScannerTests
{
    private static readonly DateTime Written = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

    private static FakeReadOnlyFiles CardFiles()
    {
        var files = new FakeReadOnlyFiles();
        foreach (var path in new[]
        {
            "E:/DCIM/100_FUJI/DSCF0001.JPG",
            "E:/DCIM/100_FUJI/DSCF0001.RAF",
            "E:/DCIM/101_FUJI/IMG_0002.HEIC",
            "E:/DCIM/101_FUJI/MOV_0003.MP4",
        })
        {
            files.Files.Add(new FileEntry(path, 10, Written));
        }

        return files;
    }

    private static ISourceScanner CreateScanner(FakeReadOnlyFiles files, FakeMetadataReader reader)
    {
        var provider = ImportTestServices.Build(
            files, reader, new FakeImportHistory((_, _, _) => null), new FakeCardGuard(_ => false));
        return provider.GetRequiredService<ISourceScanner>();
    }

    [Fact]
    public async Task test_TC_1_4_01_scans_subfolders_and_all_four_kinds()
    {
        var files = CardFiles();
        var scanner = CreateScanner(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var result = await scanner.ScanAsync("E:/DCIM", CancellationToken.None);

        Assert.Equal(4, result.Count);
        Assert.Equal(
            new[] { FileKind.Jpeg, FileKind.Heic, FileKind.Raw, FileKind.Video },
            result.Select(f => f.Kind).OrderBy(k => k).ToArray());
        Assert.Equal(
            files.Files.OrderBy(e => e.Path, StringComparer.Ordinal).ToArray(),
            result.Select(f => f.Entry).OrderBy(e => e.Path, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task test_TC_1_4_02_metadata_comes_from_reader_and_streams_are_closed()
    {
        var files = CardFiles();
        var taken = new DateTime(2026, 12, 21, 10, 0, 0);
        var reader = new FakeMetadataReader(name =>
            name == "DSCF0001.RAF" ? new PhotoMetadata { Model = "X-T1", TakenAt = taken } : new PhotoMetadata());
        var scanner = CreateScanner(files, reader);

        var result = await scanner.ScanAsync("E:/DCIM", CancellationToken.None);

        var raf = Assert.Single(result, f => f.Entry.Path.EndsWith("DSCF0001.RAF", StringComparison.Ordinal));
        Assert.Equal("X-T1", raf.Metadata.Model);
        Assert.Equal(taken, raf.Metadata.TakenAt);
        Assert.NotEmpty(files.Opened);
        Assert.All(files.Opened, s => Assert.True(s.IsDisposed, "A stream opened by the scanner was not closed."));
    }
}
