using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Platform;

/// <summary>
/// Tests of the list of photo folders and of counting and deleting the hidden data next to photos. The class shares a
/// collection with <see cref="AppDataFilesTests"/> because all of them change an environment variable.
/// </summary>
[Collection("AppData")]
public class HiddenDataTests
{
    /// <summary>
    /// Builds the services over the temporary data folder with a card guard that never sees a card.
    /// </summary>
    /// <returns>The provider; disposing it writes the list of folders.</returns>
    private static ServiceProvider Build() => AppDataEnv.Build(_ => false);

    /// <summary>
    /// Writes a file with the given text, making its folders first.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="text">The content.</param>
    private static void Put(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>
    /// Compares two paths the way the list of folders does, ignoring case and a trailing separator.
    /// </summary>
    /// <param name="a">The first path.</param>
    /// <param name="b">The second path.</param>
    /// <returns><see langword="true"/> when both name the same folder.</returns>
    private static bool SamePath(string a, string b) =>
        string.Equals(a.TrimEnd('/', '\\'), b.TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Counts how many times a folder is in a list, ignoring case.
    /// </summary>
    /// <param name="folders">The list.</param>
    /// <param name="folder">The folder to look for.</param>
    /// <returns>The number of entries naming the folder.</returns>
    private static int CountOf(IEnumerable<string> folders, string folder) => folders.Count(f => SamePath(f, folder));

    /// <summary>
    /// Makes the hidden data of the first folder of TC-5.14-04: two edits, the Pick list and one saved original, next to a photo.
    /// </summary>
    /// <param name="folder">The photo folder.</param>
    /// <returns>The files that the hidden data is made of.</returns>
    private static string[] MakeFirstFolder(string folder)
    {
        var photo = Path.Combine(folder, "A.jpg");
        Put(photo, "photo-A");
        var files = new[]
        {
            Path.Combine(folder, ".photo", "edits", "A.jpg.json"),
            Path.Combine(folder, ".photo", "edits", "B.jpg.json"),
            Path.Combine(folder, ".photo", "picks.json"),
            Path.Combine(folder, ".photo", "originals", "A.jpg"),
        };
        for (var i = 0; i < files.Length; i++)
        {
            Put(files[i], new string('x', 10 + i));
        }

        return files;
    }

    /// <summary>
    /// Makes the hidden data of the second folder of TC-5.14-04: one edit.
    /// </summary>
    /// <param name="folder">The photo folder.</param>
    /// <returns>The files that the hidden data is made of.</returns>
    private static string[] MakeSecondFolder(string folder)
    {
        var edit = Path.Combine(folder, ".photo", "edits", "C.jpg.json");
        Put(edit, "{ \"c\": 1 }");
        return [edit];
    }

    /// <summary>
    /// Adds up the sizes of files.
    /// </summary>
    /// <param name="files">The full paths.</param>
    /// <returns>The total size in bytes.</returns>
    private static long TotalBytes(IEnumerable<string> files) => files.Sum(f => new FileInfo(f).Length);

    /// <summary>
    /// A progress that runs its action at once on the calling thread, unlike <see cref="Progress{T}"/>.
    /// </summary>
    private sealed class _InlineProgress : IProgress<int>
    {
        private readonly Action<int> _action;

        /// <summary>
        /// Creates the progress.
        /// </summary>
        /// <param name="action">Runs for each report.</param>
        public _InlineProgress(Action<int> action) => _action = action;

        /// <inheritdoc/>
        public void Report(int value) => _action(value);
    }

    [Fact]
    public void test_TC_5_14_01_writing_photo_folder_is_remembered()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "F");
        string[]? saved;
        using (var provider = Build())
        {
            provider.GetRequiredService<IAppDataFiles>().WriteText(Path.Combine(folder, ".photo", "picks.json"), "{}");

            Assert.Equal(1, CountOf(provider.GetRequiredService<IPhotoDataIndex>().Folders(), folder));
        }

        var json = File.ReadAllText(Path.Combine(env.Temp, "data", "photo-folders.json"));
        using var document = JsonDocument.Parse(json);
        saved = document.RootElement.GetProperty("folders").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(1, CountOf(saved, folder));
    }

    [Fact]
    public void test_TC_5_14_02_reading_photo_folder_is_remembered()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "G");
        var edit = Path.Combine(folder, ".photo", "edits", "a.jpg.json");
        Put(edit, "{}");
        using var provider = Build();

        var text = provider.GetRequiredService<IAppDataFiles>().ReadText(edit);

        Assert.Equal("{}", text);
        Assert.Equal(1, CountOf(provider.GetRequiredService<IPhotoDataIndex>().Folders(), folder));
    }

    [Fact]
    public void test_TC_5_14_03_same_folder_is_listed_once()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "F");
        using var provider = Build();
        var index = provider.GetRequiredService<IPhotoDataIndex>();

        index.Remember(folder);
        index.Remember(folder.ToUpperInvariant());

        Assert.Equal(1, CountOf(index.Folders(), folder));
        Assert.Single(index.Folders());
    }

    [Fact]
    public void test_TC_5_14_04_measure_counts_hidden_data()
    {
        using var env = new AppDataEnv();
        var first = Path.Combine(env.Temp, "Anh", "F");
        var second = Path.Combine(env.Temp, "Anh", "G");
        var files = MakeFirstFolder(first).Concat(MakeSecondFolder(second)).ToArray();
        using var provider = Build();
        var index = provider.GetRequiredService<IPhotoDataIndex>();
        index.Remember(first);
        index.Remember(second);

        var summary = provider.GetRequiredService<IHiddenDataCleaner>().Measure(CancellationToken.None);

        Assert.Equal(new HiddenDataSummary(2, 3, 1, 1, TotalBytes(files), 0), summary);
    }

    [Fact]
    public void test_TC_5_14_05_clean_removes_hidden_data_and_keeps_photos()
    {
        using var env = new AppDataEnv();
        var first = Path.Combine(env.Temp, "Anh", "F");
        var second = Path.Combine(env.Temp, "Anh", "G");
        MakeFirstFolder(first);
        MakeSecondFolder(second);
        var photo = Path.Combine(first, "A.jpg");
        var before = SHA256.HashData(File.ReadAllBytes(photo));
        using var provider = Build();
        var index = provider.GetRequiredService<IPhotoDataIndex>();
        index.Remember(first);
        index.Remember(second);

        provider.GetRequiredService<IHiddenDataCleaner>().Clean(null, CancellationToken.None);

        Assert.False(Directory.Exists(Path.Combine(first, ".photo")), "F/.photo is still there");
        Assert.False(Directory.Exists(Path.Combine(second, ".photo")), "G/.photo is still there");
        Assert.True(File.Exists(photo), "F/A.jpg is gone");
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(photo)));
        Assert.Empty(index.Folders());
    }

    [Fact]
    public void test_TC_5_14_06_unknown_file_stays_with_its_folder()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "F");
        MakeFirstFolder(folder);
        var note = Path.Combine(folder, ".photo", "ghichu.txt");
        Put(note, "giữ lại");
        using var provider = Build();
        provider.GetRequiredService<IPhotoDataIndex>().Remember(folder);

        provider.GetRequiredService<IHiddenDataCleaner>().Clean(null, CancellationToken.None);

        Assert.True(File.Exists(note), "ghichu.txt is gone");
        Assert.True(Directory.Exists(Path.Combine(folder, ".photo")), ".photo is gone");
        Assert.False(Directory.Exists(Path.Combine(folder, ".photo", "edits")), "edits/ is still there");
        Assert.False(File.Exists(Path.Combine(folder, ".photo", "picks.json")), "picks.json is still there");
    }

    [Fact]
    public void test_TC_5_14_07_nothing_outside_photo_folder_is_touched()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "F");
        var photo = Path.Combine(folder, "A.jpg");
        var exported = Path.Combine(folder, "Xuat", "A.jpg");
        var saved = Path.Combine(folder, ".photo", "originals", "A.jpg");
        Put(photo, "photo");
        Put(exported, "exported");
        Put(saved, "original");
        using var provider = Build();
        provider.GetRequiredService<IPhotoDataIndex>().Remember(folder);

        provider.GetRequiredService<IHiddenDataCleaner>().Clean(null, CancellationToken.None);

        Assert.Equal("photo", File.ReadAllText(photo));
        Assert.Equal("exported", File.ReadAllText(exported));
        Assert.False(File.Exists(saved), ".photo/originals/A.jpg is still there");
    }

    [Fact]
    public void test_TC_5_14_08_folder_on_card_is_left_alone()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Card", "F");
        var files = MakeFirstFolder(folder);
        using var provider = AppDataEnv.Build(path => path.StartsWith(Path.Combine(env.Temp, "Card"), StringComparison.OrdinalIgnoreCase));
        var index = provider.GetRequiredService<IPhotoDataIndex>();
        index.Remember(folder);

        var summary = provider.GetRequiredService<IHiddenDataCleaner>().Clean(null, CancellationToken.None);

        foreach (var file in files)
        {
            Assert.True(File.Exists(file), "Deleted on the card: " + file);
        }

        Assert.True(summary.Skipped >= 1, "Skipped is " + summary.Skipped);
        Assert.Equal(1, CountOf(index.Folders(), folder));
    }

    [Fact]
    public void test_TC_5_14_09_link_is_not_followed()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "F");
        var target = Path.Combine(env.Temp, "Dich");
        var inside = new[]
        {
            Path.Combine(target, "edits", "A.jpg.json"),
            Path.Combine(target, "picks.json"),
            Path.Combine(target, "originals", "A.jpg"),
        };
        foreach (var file in inside)
        {
            Put(file, "giữ");
        }

        Directory.CreateDirectory(folder);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(folder, ".photo"), target);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // This system does not let the test make a link; the case does not apply.
            return;
        }

        using var provider = Build();
        provider.GetRequiredService<IPhotoDataIndex>().Remember(folder);

        var summary = provider.GetRequiredService<IHiddenDataCleaner>().Clean(null, CancellationToken.None);

        foreach (var file in inside)
        {
            Assert.True(File.Exists(file), "Deleted through the link: " + file);
        }

        Assert.True(summary.Skipped >= 1, "Skipped is " + summary.Skipped);
    }

    [Fact]
    public void test_TC_5_14_10_missing_folder_is_forgotten()
    {
        using var env = new AppDataEnv();
        var missing = Path.Combine(env.Temp, "Anh", "H");
        using var provider = Build();
        var index = provider.GetRequiredService<IPhotoDataIndex>();
        index.Remember(missing);

        var error = Record.Exception(() => provider.GetRequiredService<IHiddenDataCleaner>().Clean(null, CancellationToken.None));

        Assert.Null(error);
        Assert.Equal(0, CountOf(index.Folders(), missing));
    }

    [Fact]
    public void test_TC_5_14_11_cancel_stops_after_the_file_being_deleted()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "F");
        var edits = new[]
        {
            Path.Combine(folder, ".photo", "edits", "A.jpg.json"),
            Path.Combine(folder, ".photo", "edits", "B.jpg.json"),
            Path.Combine(folder, ".photo", "edits", "C.jpg.json"),
        };
        foreach (var edit in edits)
        {
            Put(edit, "{}");
        }

        using var provider = Build();
        provider.GetRequiredService<IPhotoDataIndex>().Remember(folder);
        using var source = new CancellationTokenSource();
        var progress = new _InlineProgress(_ => source.Cancel());

        var error = Record.Exception(
            () => provider.GetRequiredService<IHiddenDataCleaner>().Clean(progress, source.Token));

        Assert.IsAssignableFrom<OperationCanceledException>(error);
        Assert.Equal(2, edits.Count(File.Exists));
    }

    [Fact]
    public void test_TC_5_14_12_damaged_copy_is_deleted_too()
    {
        using var env = new AppDataEnv();
        var folder = Path.Combine(env.Temp, "Anh", "F");
        var damaged = Path.Combine(folder, ".photo", "picks.json.hong-20261223T100000Z");
        Put(damaged, "{");
        using var provider = Build();
        provider.GetRequiredService<IPhotoDataIndex>().Remember(folder);

        provider.GetRequiredService<IHiddenDataCleaner>().Clean(null, CancellationToken.None);

        Assert.False(File.Exists(damaged), "picks.json.hong-… is still there");
    }
}
