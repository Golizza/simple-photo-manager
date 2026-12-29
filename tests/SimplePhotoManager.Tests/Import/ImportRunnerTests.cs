using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

/// <summary>
/// An <see cref="IImportHistory"/> that remembers every <c>Add</c> and <c>Flush</c> call in order.
/// </summary>
internal sealed class RecordingImportHistory : IImportHistory
{
    /// <summary>
    /// Gets the records passed to <see cref="Add"/>.
    /// </summary>
    public List<ImportRecord> Adds { get; } = new();

    /// <summary>
    /// Gets the order of calls, as <c>"Add"</c> or <c>"Flush"</c>.
    /// </summary>
    public List<string> Events { get; } = new();

    /// <inheritdoc/>
    public ImportRecord? Find(string fileName, long length, DateTime takenAt) => null;

    /// <inheritdoc/>
    public void Add(ImportRecord record)
    {
        Adds.Add(record);
        Events.Add("Add");
    }

    /// <inheritdoc/>
    public void Flush() => Events.Add("Flush");
}

/// <summary>
/// An <see cref="IReadOnlyFiles"/> that flips the first byte of a part file when it is read back.
/// </summary>
internal sealed class FlippingReadOnlyFiles : ReadOnlyFilesFake
{
    private readonly string _partName;
    private int _remaining;

    /// <summary>
    /// Creates a wrapper that corrupts reads of one part file.
    /// </summary>
    /// <param name="inner">The real file access.</param>
    /// <param name="partFileName">The file name of the part file to corrupt.</param>
    /// <param name="times">How many reads to corrupt.</param>
    public FlippingReadOnlyFiles(IReadOnlyFiles inner, string partFileName, int times)
        : base(inner)
    {
        _partName = partFileName;
        _remaining = times;
    }

    /// <inheritdoc/>
    public override Stream OpenRead(string path)
    {
        var stream = Inner.OpenRead(path);
        var normalized = path.Replace('\\', '/');
        if (_remaining <= 0 || !normalized.EndsWith("/" + _partName, StringComparison.Ordinal))
        {
            return stream;
        }

        _remaining--;
        using (stream)
        {
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            var bytes = copy.ToArray();
            bytes[0] ^= 0xFF;
            return new MemoryStream(bytes);
        }
    }
}

/// <summary>
/// An <see cref="IProgress{T}"/> that records reports synchronously.
/// </summary>
internal sealed class SyncProgress : IProgress<ImportProgress>
{
    /// <summary>
    /// Gets the reports received so far.
    /// </summary>
    public List<ImportProgress> Reports { get; } = new();

    /// <inheritdoc/>
    public void Report(ImportProgress value) => Reports.Add(value);
}

/// <summary>
/// A temporary folder tree with a source folder and a target folder, plus helpers to build plans.
/// </summary>
internal sealed class RunnerEnv : IDisposable
{
    private static readonly DateTime Written = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

    private readonly List<ImportItem> _items = new();

    /// <summary>
    /// Creates the temporary folder.
    /// </summary>
    public RunnerEnv()
    {
        Root = Path.Combine(Path.GetTempPath(), "spm-test-" + Guid.NewGuid().ToString("N")).Replace('\\', '/');
        SrcDir = Root + "/src/100_FUJI";
        DstRoot = Root + "/dst";
        DstDir = DstRoot + "/X-T1/2026/2026-12-21";
        Directory.CreateDirectory(SrcDir);
        History = new RecordingImportHistory();
    }

    /// <summary>
    /// Gets the temporary root.
    /// </summary>
    public string Root { get; }

    /// <summary>
    /// Gets the source folder.
    /// </summary>
    public string SrcDir { get; }

    /// <summary>
    /// Gets the target root.
    /// </summary>
    public string DstRoot { get; }

    /// <summary>
    /// Gets the target folder of the default photos.
    /// </summary>
    public string DstDir { get; }

    /// <summary>
    /// Gets the history that the runner writes to.
    /// </summary>
    public RecordingImportHistory History { get; }

    /// <summary>
    /// Gets the paths of the source files of the items that count as selected.
    /// </summary>
    public HashSet<string> Selected { get; } = new();

    /// <summary>
    /// Makes deterministic content.
    /// </summary>
    /// <param name="seed">The random seed.</param>
    /// <param name="length">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Bytes(int seed, int length = 1000)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    /// <summary>
    /// Computes the SHA-256 of a file as hex text.
    /// </summary>
    /// <param name="path">The file to hash.</param>
    /// <returns>The hash.</returns>
    public static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>
    /// Computes the SHA-256 of bytes as hex text.
    /// </summary>
    /// <param name="bytes">The bytes to hash.</param>
    /// <returns>The hash.</returns>
    public static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>
    /// Creates a source file and adds it to the plan as a new, selected item.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <param name="seed">The seed of the content.</param>
    /// <param name="length">The number of bytes.</param>
    /// <param name="selected">Whether the file counts as selected.</param>
    /// <returns>The path of the source file.</returns>
    public string AddSource(string name, int seed, int length = 1000, bool selected = true)
    {
        var path = SrcDir + "/" + name;
        File.WriteAllBytes(path, Bytes(seed, length));
        File.SetLastWriteTimeUtc(path, Written);
        var kind = name.EndsWith(".RAF", StringComparison.OrdinalIgnoreCase) ? FileKind.Raw : FileKind.Jpeg;
        var metadata = new PhotoMetadata { Make = "FUJIFILM", Model = "X-T1", TakenAt = new DateTime(2026, 12, 21, 10, 0, 0) };
        var source = new SourceFile(new FileEntry(path, length, Written), kind, metadata);
        _items.Add(new ImportItem(source, ImportItemStatus.New, DstDir + "/" + name, false, true));
        if (selected)
        {
            Selected.Add(path);
        }

        return path;
    }

    /// <summary>
    /// Adds an unsupported file to the plan.
    /// </summary>
    /// <param name="name">The file name.</param>
    public void AddUnsupported(string name)
    {
        var path = SrcDir + "/" + name;
        File.WriteAllBytes(path, Bytes(99, 10));
        var source = new SourceFile(new FileEntry(path, 10, Written), FileKind.Unsupported, new PhotoMetadata());
        _items.Add(new ImportItem(source, ImportItemStatus.Unsupported, null, false, false));
    }

    /// <summary>
    /// Writes a file into the target folder.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <param name="content">The content.</param>
    /// <returns>The path of the file.</returns>
    public string PutDst(string name, byte[] content)
    {
        Directory.CreateDirectory(DstDir);
        var path = DstDir + "/" + name;
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>
    /// Builds the plan from the added items.
    /// </summary>
    /// <returns>The plan.</returns>
    public ImportPlan Plan() =>
        new(
            new ImportRequest(null, DstRoot, FolderTemplate.Default, "", new CameraNames(new Dictionary<string, string>())),
            _items.ToList(),
            ImportPlanError.None);

    /// <summary>
    /// Runs the plan with the real file services.
    /// </summary>
    /// <param name="progress">Receives progress reports, or <see langword="null"/>.</param>
    /// <param name="corruptPart">The part file name whose reads are corrupted, or <see langword="null"/>.</param>
    /// <param name="corruptTimes">How many reads of that part file are corrupted.</param>
    /// <returns>The result.</returns>
    public Task<ImportResult> RunAsync(
        IProgress<ImportProgress>? progress = null, string? corruptPart = null, int corruptTimes = 0)
    {
        var inner = new ServiceCollection()
            .AddSingleton<ICardGuard>(new FakeCardGuard(_ => false))
            .AddCommonPlatform()
            .BuildServiceProvider()
            .GetRequiredService<IReadOnlyFiles>();

        var services = new ServiceCollection().AddImportModule().AddCommonPlatform();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(_ => false));
        services.AddSingleton<IImportHistory>(History);
        services.AddSingleton<TimeProvider>(new ZoneTimeProvider());
        if (corruptPart is not null)
        {
            services.AddSingleton<IReadOnlyFiles>(new FlippingReadOnlyFiles(inner, corruptPart, corruptTimes));
        }

        var runner = services.BuildServiceProvider().GetRequiredService<IImportRunner>();
        return runner.RunAsync(Plan(), Selected, progress, CancellationToken.None);
    }

    /// <summary>
    /// Lists the part files left under the target root.
    /// </summary>
    /// <returns>The paths of the part files.</returns>
    public string[] PartFiles() =>
        Directory.Exists(DstRoot) ? Directory.GetFiles(DstRoot, "*.spm-part", SearchOption.AllDirectories) : Array.Empty<string>();

    /// <summary>
    /// Lists every file under the target root.
    /// </summary>
    /// <returns>The paths of the files.</returns>
    public string[] AllDstFiles() =>
        Directory.Exists(DstRoot) ? Directory.GetFiles(DstRoot, "*", SearchOption.AllDirectories) : Array.Empty<string>();

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, true);
        }
    }
}

public class ImportRunnerTests
{
    private static readonly DateTime Written = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

    private static string Norm(string? path) => (path ?? "").Replace('\\', '/');

    [Fact]
    public async Task test_TC_1_5_01_new_file_is_copied_and_keeps_write_time()
    {
        using var env = new RunnerEnv();
        var source = env.AddSource("DSCF0001.JPG", 1);

        var result = await env.RunAsync();

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.Imported, item.Outcome);
        Assert.Equal(env.DstDir + "/DSCF0001.JPG", Norm(item.TargetPath));
        Assert.Equal(RunnerEnv.Sha(source), RunnerEnv.Sha(env.DstDir + "/DSCF0001.JPG"));
        Assert.Equal(Written, File.GetLastWriteTimeUtc(env.DstDir + "/DSCF0001.JPG"));
        Assert.Empty(env.PartFiles());
    }

    [Fact]
    public async Task test_TC_1_5_02_source_is_unchanged()
    {
        using var env = new RunnerEnv();
        var source = env.AddSource("DSCF0001.JPG", 1);
        var shaBefore = RunnerEnv.Sha(source);
        var timeBefore = File.GetLastWriteTimeUtc(source);

        await env.RunAsync();

        Assert.Equal(shaBefore, RunnerEnv.Sha(source));
        Assert.Equal(timeBefore, File.GetLastWriteTimeUtc(source));
    }

    [Fact]
    public async Task test_TC_1_5_03_same_name_same_content_is_already_there()
    {
        using var env = new RunnerEnv();
        env.AddSource("DSCF0003.JPG", 3);
        var existing = env.PutDst("DSCF0003.JPG", RunnerEnv.Bytes(3));

        var result = await env.RunAsync();

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.AlreadyThere, item.Outcome);
        Assert.Equal(Norm(existing), Norm(item.TargetPath));
        Assert.Single(Directory.GetFiles(env.DstDir));
        Assert.Empty(env.History.Adds);
    }

    [Fact]
    public async Task test_TC_1_5_04_same_name_other_content_gets_suffix_1()
    {
        using var env = new RunnerEnv();
        var source = env.AddSource("DSCF0004.JPG", 4);
        var existing = env.PutDst("DSCF0004.JPG", RunnerEnv.Bytes(40));

        var result = await env.RunAsync();

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.Imported, item.Outcome);
        Assert.EndsWith("DSCF0004_1.JPG", Norm(item.TargetPath));
        Assert.Equal(RunnerEnv.Sha(source), RunnerEnv.Sha(item.TargetPath!));
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(40)), RunnerEnv.Sha(existing));
    }

    [Fact]
    public async Task test_TC_1_5_05_smallest_free_number_is_used()
    {
        using var env = new RunnerEnv();
        env.AddSource("DSCF0005.JPG", 5);
        var first = env.PutDst("DSCF0005.JPG", RunnerEnv.Bytes(50));
        var second = env.PutDst("DSCF0005_1.JPG", RunnerEnv.Bytes(51));

        var result = await env.RunAsync();

        var item = Assert.Single(result.Items);
        Assert.EndsWith("DSCF0005_2.JPG", Norm(item.TargetPath));
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(50)), RunnerEnv.Sha(first));
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(51)), RunnerEnv.Sha(second));
    }

    [Fact]
    public async Task test_TC_1_5_06_suffix_1_copy_is_recognised_without_history()
    {
        using var env = new RunnerEnv();
        env.AddSource("DSCF0006.JPG", 6);
        env.PutDst("DSCF0006.JPG", RunnerEnv.Bytes(60));
        env.PutDst("DSCF0006_1.JPG", RunnerEnv.Bytes(6));

        var result = await env.RunAsync();

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.AlreadyThere, item.Outcome);
        Assert.EndsWith("DSCF0006_1.JPG", Norm(item.TargetPath));
        Assert.False(File.Exists(env.DstDir + "/DSCF0006_2.JPG"));
    }

    private static RunnerEnv PairEnv()
    {
        var env = new RunnerEnv();
        env.AddSource("A.JPG", 71);
        env.AddSource("A.RAF", 72);
        return env;
    }

    [Fact]
    public async Task test_TC_1_5_07_pair_copies_only_the_missing_file_with_same_number()
    {
        using var env = PairEnv();
        env.PutDst("A.JPG", RunnerEnv.Bytes(71));

        var result = await env.RunAsync();

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(ImportOutcome.AlreadyThere, result.Items[0].Outcome);
        Assert.Equal(env.DstDir + "/A.JPG", Norm(result.Items[0].TargetPath));
        Assert.Equal(ImportOutcome.Imported, result.Items[1].Outcome);
        Assert.Equal(env.DstDir + "/A.RAF", Norm(result.Items[1].TargetPath));
    }

    [Fact]
    public async Task test_TC_1_5_08_pair_with_one_different_file_moves_to_a_new_number()
    {
        using var env = PairEnv();
        var jpg = env.PutDst("A.JPG", RunnerEnv.Bytes(71));
        var raf = env.PutDst("A.RAF", RunnerEnv.Bytes(79));

        var result = await env.RunAsync();

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(ImportOutcome.Imported, result.Items[0].Outcome);
        Assert.Equal(env.DstDir + "/A_1.JPG", Norm(result.Items[0].TargetPath));
        Assert.Equal(ImportOutcome.Imported, result.Items[1].Outcome);
        Assert.Equal(env.DstDir + "/A_1.RAF", Norm(result.Items[1].TargetPath));
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(71)), RunnerEnv.Sha(jpg));
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(79)), RunnerEnv.Sha(raf));
    }

    [Fact]
    public async Task test_TC_1_5_09_existing_suffix_1_pair_is_recognised()
    {
        using var env = PairEnv();
        env.PutDst("A.JPG", RunnerEnv.Bytes(70));
        env.PutDst("A_1.JPG", RunnerEnv.Bytes(71));
        env.PutDst("A_1.RAF", RunnerEnv.Bytes(72));

        var result = await env.RunAsync();

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(ImportOutcome.AlreadyThere, result.Items[0].Outcome);
        Assert.Equal(env.DstDir + "/A_1.JPG", Norm(result.Items[0].TargetPath));
        Assert.Equal(ImportOutcome.AlreadyThere, result.Items[1].Outcome);
        Assert.Equal(env.DstDir + "/A_1.RAF", Norm(result.Items[1].TargetPath));
        Assert.Equal(3, Directory.GetFiles(env.DstDir).Length);
    }

    [Fact]
    public async Task test_TC_1_5_10_one_bad_read_back_is_retried()
    {
        using var env = new RunnerEnv();
        var source = env.AddSource("DSCF0010.JPG", 10);

        var result = await env.RunAsync(corruptPart: "DSCF0010.JPG.spm-part", corruptTimes: 1);

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.Imported, item.Outcome);
        Assert.Equal(RunnerEnv.Sha(source), RunnerEnv.Sha(env.DstDir + "/DSCF0010.JPG"));
        Assert.Empty(env.PartFiles());
    }

    [Fact]
    public async Task test_TC_1_5_11_two_bad_read_backs_fail_and_the_next_file_still_runs()
    {
        using var env = new RunnerEnv();
        env.AddSource("DSCF0011.JPG", 11);
        env.AddSource("DSCF0012.JPG", 12);

        var result = await env.RunAsync(corruptPart: "DSCF0011.JPG.spm-part", corruptTimes: int.MaxValue);

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(ImportOutcome.Failed, result.Items[0].Outcome);
        Assert.NotNull(result.Items[0].Error);
        Assert.False(File.Exists(env.DstDir + "/DSCF0011.JPG"));
        Assert.Empty(env.PartFiles());
        Assert.DoesNotContain(env.History.Adds, r => r.FileName == "DSCF0011.JPG");
        Assert.Equal(ImportOutcome.Imported, result.Items[1].Outcome);
    }

    [Fact]
    public async Task test_TC_1_5_12_unselected_and_unsupported_files_are_left_alone()
    {
        using var env = new RunnerEnv();
        env.AddSource("DSCF0013.JPG", 13, selected: false);
        env.AddUnsupported("doc.pdf");

        var result = await env.RunAsync();

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(ImportOutcome.NotSelected, result.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Unsupported, result.Items[1].Outcome);
        Assert.Empty(env.AllDstFiles());
    }

    [Fact]
    public async Task test_TC_1_5_13_history_record_uses_utc_taken_time()
    {
        using var env = new RunnerEnv();
        env.AddSource("DSCF0001.JPG", 1);

        await env.RunAsync();

        var record = Assert.Single(env.History.Adds);
        Assert.Equal("DSCF0001.JPG", record.FileName);
        Assert.Equal(1000, record.Length);
        Assert.Equal(new DateTime(2026, 12, 21, 3, 0, 0), record.TakenAt);
        Assert.Equal(env.DstDir + "/DSCF0001.JPG", Norm(record.TargetPath));
    }

    [Fact]
    public async Task test_TC_1_5_14_history_is_flushed_every_20_files_and_at_the_end()
    {
        using var env = new RunnerEnv();
        for (var i = 1; i <= 25; i++)
        {
            env.AddSource($"IMG_{i:0000}.JPG", 1000 + i);
        }

        await env.RunAsync();

        var expected = Enumerable.Repeat("Add", 20)
            .Append("Flush")
            .Concat(Enumerable.Repeat("Add", 5))
            .Append("Flush")
            .ToList();
        Assert.Equal(expected, env.History.Events);
    }

    [Fact]
    public async Task test_TC_1_5_15_progress_is_reported()
    {
        using var env = new RunnerEnv();
        env.AddSource("P1.JPG", 151, 1000);
        env.AddSource("P2.JPG", 152, 2000);
        var progress = new SyncProgress();

        await env.RunAsync(progress);

        Assert.NotEmpty(progress.Reports);
        var last = progress.Reports[^1];
        Assert.Equal(2, last.DoneFiles);
        Assert.Equal(2, last.TotalFiles);
        Assert.Equal(3000, last.DoneBytes);
        Assert.Equal(3000, last.TotalBytes);
    }

    [Fact]
    public async Task test_TC_1_5_16_everything_verified_follows_the_outcomes()
    {
        using var pair = PairEnv();
        pair.PutDst("A.JPG", RunnerEnv.Bytes(71));
        var pairResult = await pair.RunAsync();

        using var partial = new RunnerEnv();
        partial.AddSource("DSCF0013.JPG", 13, selected: false);
        partial.AddUnsupported("doc.pdf");
        var partialResult = await partial.RunAsync();

        Assert.True(pairResult.EverythingVerified);
        Assert.False(partialResult.EverythingVerified);
        Assert.False(pairResult.NotEnoughSpace);
        Assert.False(partialResult.NotEnoughSpace);
        Assert.Equal(0, pairResult.MissingBytes);
        Assert.Equal(0, partialResult.MissingBytes);
    }
}
