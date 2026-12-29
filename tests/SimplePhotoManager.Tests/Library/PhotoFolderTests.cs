using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Library;

/// <summary>
/// A fake <see cref="IReadOnlyFiles"/> holding a flat list of files for one folder.
/// </summary>
internal sealed class FolderFakeFiles : ReadOnlyFilesFake
{
    /// <summary>
    /// Gets the files returned for the folder.
    /// </summary>
    public List<FileEntry> Files { get; } = new();

    /// <summary>
    /// Gets or sets the sub-folders returned by <see cref="EnumerateDirectories"/>.
    /// </summary>
    public string[] Directories { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the roots returned by <see cref="GetRoots"/>.
    /// </summary>
    public string[] Roots { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="EnumerateDirectories"/> throws.
    /// </summary>
    public bool DenyDirectories { get; set; }

    /// <summary>
    /// Gets the paths for which <see cref="OpenRead"/> throws an <see cref="IOException"/>.
    /// </summary>
    public HashSet<string> Broken { get; } = new();

    /// <summary>
    /// Adds a file written at a fixed time.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    public void Add(string path) =>
        Files.Add(new FileEntry(path, 10, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc)));

    /// <inheritdoc/>
    public override bool FileExists(string path) => Files.Any(f => f.Path == path);

    /// <inheritdoc/>
    public override bool DirectoryExists(string path) => true;

    /// <inheritdoc/>
    public override bool IsNetworkPath(string path) => false;

    /// <inheritdoc/>
    public override bool CanReach(string path, TimeSpan timeout) => true;

    /// <inheritdoc/>
    public override IEnumerable<FileEntry> Enumerate(string directory, bool recursive) => Files.ToList();

    /// <inheritdoc/>
    public override IEnumerable<string> EnumerateDirectories(string directory)
    {
        if (DenyDirectories)
        {
            throw new UnauthorizedAccessException();
        }

        return Directories;
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> GetRoots() => Roots;

    /// <inheritdoc/>
    public override string GetVolumeLabel(string root) => "";

    /// <inheritdoc/>
    public override Stream OpenRead(string path)
    {
        if (Broken.Contains(path))
        {
            throw new IOException("Cannot open " + path);
        }

        return new MemoryStream(new byte[10]);
    }
}

/// <summary>
/// A fake <see cref="IMetadataReader"/> that counts how many reads run at the same time.
/// </summary>
internal sealed class CountingMetadataReader : IMetadataReader
{
    private int _current;
    private int _max;

    /// <summary>
    /// Gets the largest number of reads that ran at the same time.
    /// </summary>
    public int Max => Volatile.Read(ref _max);

    /// <inheritdoc/>
    public PhotoMetadata Read(Stream stream, string fileName)
    {
        var now = Interlocked.Increment(ref _current);
        int seen;
        do
        {
            seen = Volatile.Read(ref _max);
        }
        while (now > seen && Interlocked.CompareExchange(ref _max, now, seen) != seen);

        Thread.Sleep(20);
        Interlocked.Decrement(ref _current);
        return new PhotoMetadata();
    }
}

public class PhotoFolderTests
{
    private static DateTime At(int hour) => new(2026, 12, 21, hour, 0, 0);

    private static IPhotoFolder Create(IReadOnlyFiles files, IMetadataReader reader)
    {
        var services = new ServiceCollection().AddLibraryModule();
        services.AddSingleton(files);
        services.AddSingleton(reader);
        services.AddSingleton<TimeProvider>(new ZoneTimeProvider());
        return services.BuildServiceProvider().GetRequiredService<IPhotoFolder>();
    }

    private static FakeMetadataReader ReaderWith(Dictionary<string, DateTime> times) =>
        new(name => times.TryGetValue(Path.GetFileName(name), out var t)
            ? new PhotoMetadata { TakenAt = t }
            : new PhotoMetadata());

    private static FolderFakeFiles FilesOf(params string[] names)
    {
        var files = new FolderFakeFiles();
        foreach (var name in names)
        {
            files.Add("/p/" + name);
        }

        return files;
    }

    private static string[] PathsOf(IReadOnlyList<PhotoItem> items) =>
        items.Select(i => i.Primary.Path).ToArray();

    [Fact]
    public async Task test_TC_2_1_04_filters_by_viewable_kind()
    {
        var files = FilesOf("a.jpg", "b.heic", "c.raf", "d.png", "e.mp4", "f.pdf");
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var items = await folder.ListAsync("/p", PhotoSort.Name, CancellationToken.None);

        Assert.Equal(new[] { "/p/a.jpg", "/p/b.heic", "/p/c.raf", "/p/d.png" }, PathsOf(items));
    }

    [Fact]
    public async Task test_TC_2_1_05_pair_becomes_one_item()
    {
        var files = FilesOf("A.JPG", "a.raf");
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var items = await folder.ListAsync("/p", PhotoSort.Name, CancellationToken.None);

        var item = Assert.Single(items);
        Assert.Equal("/p/A.JPG", item.Primary.Path);
        Assert.NotNull(item.PairedRaw);
        Assert.Equal("/p/a.raf", item.PairedRaw!.Path);
        Assert.True(item.IsPair);
        Assert.Equal(FileKind.Jpeg, item.Kind);
        Assert.Equal(new[] { "/p/A.JPG", "/p/a.raf" }, item.AllPaths.ToArray());
    }

    [Fact]
    public async Task test_TC_2_1_06_lone_raw_is_its_own_item()
    {
        var files = FilesOf("B.RAF");
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var items = await folder.ListAsync("/p", PhotoSort.Name, CancellationToken.None);

        var item = Assert.Single(items);
        Assert.False(item.IsPair);
        Assert.Equal(FileKind.Raw, item.Kind);
    }

    [Fact]
    public async Task test_TC_2_1_07_sorts_by_taken_time()
    {
        var files = FilesOf("z.jpg", "a.jpg");
        var folder = Create(files, ReaderWith(new() { ["z.jpg"] = At(9), ["a.jpg"] = At(10) }));

        var items = await folder.ListAsync("/p", PhotoSort.TakenAt, CancellationToken.None);

        Assert.Equal(new[] { "/p/z.jpg", "/p/a.jpg" }, PathsOf(items));
    }

    [Fact]
    public async Task test_TC_2_1_08_same_taken_time_sorts_by_name()
    {
        var files = FilesOf("IMG_10.JPG", "IMG_2.JPG");
        var folder = Create(files, ReaderWith(new() { ["IMG_10.JPG"] = At(9), ["IMG_2.JPG"] = At(9) }));

        var items = await folder.ListAsync("/p", PhotoSort.TakenAt, CancellationToken.None);

        Assert.Equal(new[] { "/p/IMG_2.JPG", "/p/IMG_10.JPG" }, PathsOf(items));
    }

    [Fact]
    public async Task test_TC_2_1_09_sorts_by_name()
    {
        var files = FilesOf("z.jpg", "a.jpg");
        var folder = Create(files, ReaderWith(new() { ["z.jpg"] = At(9), ["a.jpg"] = At(10) }));

        var items = await folder.ListAsync("/p", PhotoSort.Name, CancellationToken.None);

        Assert.Equal(new[] { "/p/a.jpg", "/p/z.jpg" }, PathsOf(items));
    }

    [Fact]
    public async Task test_TC_2_1_10_missing_taken_time_uses_local_write_time()
    {
        var files = new FolderFakeFiles();
        files.Files.Add(new FileEntry("/p/x.jpg", 10, new DateTime(2026, 12, 20, 20, 30, 0, DateTimeKind.Utc)));
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var items = await folder.ListAsync("/p", PhotoSort.Name, CancellationToken.None);

        var item = Assert.Single(items);
        Assert.Equal(new DateTime(2026, 12, 21, 3, 30, 0), item.TakenAt);
    }

    [Fact]
    public async Task test_TC_2_1_11_one_broken_file_does_not_break_the_folder()
    {
        var files = FilesOf("x.jpg", "y.jpg");
        files.Broken.Add("/p/x.jpg");
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var items = await folder.ListAsync("/p", PhotoSort.Name, CancellationToken.None);

        Assert.Equal(2, items.Count);
    }

    [Fact]
    public async Task test_TC_2_1_12_reads_with_at_most_six_threads()
    {
        var files = FilesOf(Enumerable.Range(1, 20).Select(i => $"img_{i}.jpg").ToArray());
        var reader = new CountingMetadataReader();
        var folder = Create(files, reader);

        var items = await folder.ListAsync("/p", PhotoSort.Name, CancellationToken.None);

        Assert.Equal(20, items.Count);
        Assert.True(reader.Max <= 6, $"Up to {reader.Max} reads ran at the same time.");
    }

    [Fact]
    public void test_TC_2_1_13_subfolders_in_natural_order()
    {
        var files = new FolderFakeFiles { Directories = new[] { "/p/10", "/p/2" } };
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var result = folder.ListSubfolders("/p");

        Assert.Equal(new[] { "/p/2", "/p/10" }, result.ToArray());
    }

    [Fact]
    public void test_TC_2_1_14_unreadable_folder_gives_empty_list()
    {
        var files = new FolderFakeFiles { DenyDirectories = true };
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var result = folder.ListSubfolders("/p");

        Assert.Empty(result);
    }

    [Fact]
    public void test_TC_2_1_15_roots_are_the_drives()
    {
        var files = new FolderFakeFiles { Roots = new[] { "C:/", "D:/" } };
        var folder = Create(files, new FakeMetadataReader(_ => new PhotoMetadata()));

        var result = folder.ListRoots();

        Assert.Equal(new[] { "C:/", "D:/" }, result.ToArray());
    }

    [Fact]
    public async Task test_TC_2_1_16_listing_does_not_change_the_source()
    {
        var temp = Path.Combine(Path.GetTempPath(), "spm-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            var written = new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);
            var paths = new List<string>();
            for (var i = 1; i <= 2; i++)
            {
                var bytes = new byte[1024];
                new Random(i).NextBytes(bytes);
                var path = Path.Combine(temp, $"img_{i}.jpg");
                File.WriteAllBytes(path, bytes);
                File.SetLastWriteTimeUtc(path, written);
                paths.Add(path);
            }

            var hashesBefore = paths.Select(p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))).ToArray();
            var namesBefore = Directory.GetFileSystemEntries(temp).OrderBy(p => p, StringComparer.Ordinal).ToArray();

            var services = new ServiceCollection()
                .AddSingleton<ICardGuard>(new FakeCardGuard(_ => false))
                .AddCommonPlatform()
                .AddLibraryModule();
            services.AddSingleton<IMetadataReader>(new FakeMetadataReader(_ => new PhotoMetadata()));
            services.AddSingleton<TimeProvider>(new ZoneTimeProvider());
            var folder = services.BuildServiceProvider().GetRequiredService<IPhotoFolder>();

            await folder.ListAsync(temp, PhotoSort.TakenAt, CancellationToken.None);

            var hashesAfter = paths.Select(p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))).ToArray();
            Assert.Equal(hashesBefore, hashesAfter);
            Assert.All(paths, p => Assert.Equal(written, File.GetLastWriteTimeUtc(p)));
            Assert.Equal(
                namesBefore,
                Directory.GetFileSystemEntries(temp).OrderBy(p => p, StringComparer.Ordinal).ToArray());
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }
}
