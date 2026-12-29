using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

/// <summary>
/// A stream wrapper that can cut reads short, fail writes, or run an action on the first read.
/// </summary>
internal sealed class HookStream : Stream
{
    private readonly Stream _inner;
    private readonly long? _readLimit;
    private readonly Action? _onFirstRead;
    private readonly Action? _onReadFail;
    private readonly bool _failWrites;
    private long _position;
    private bool _firstReadDone;

    /// <summary>
    /// Wraps a stream.
    /// </summary>
    /// <param name="inner">The stream to wrap.</param>
    /// <param name="readLimit">The number of bytes that can be read before reads throw, or <see langword="null"/> for no limit.</param>
    /// <param name="onFirstRead">An action to run before the first read, or <see langword="null"/>.</param>
    /// <param name="onReadFail">An action to run just before a read throws, or <see langword="null"/>.</param>
    /// <param name="failWrites">Whether every write throws <see cref="IOException"/>.</param>
    public HookStream(
        Stream inner, long? readLimit = null, Action? onFirstRead = null, Action? onReadFail = null, bool failWrites = false)
    {
        _inner = inner;
        _readLimit = readLimit;
        _onFirstRead = onFirstRead;
        _onReadFail = onReadFail;
        _failWrites = failWrites;
    }

    /// <inheritdoc/>
    public override bool CanRead => _inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => _inner.CanSeek;

    /// <inheritdoc/>
    public override bool CanWrite => _inner.CanWrite;

    /// <inheritdoc/>
    public override long Length => _inner.Length;

    /// <inheritdoc/>
    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    /// <inheritdoc/>
    public override void Flush() => _inner.Flush();

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        if (!_firstReadDone)
        {
            _firstReadDone = true;
            _onFirstRead?.Invoke();
        }

        if (_readLimit is { } limit)
        {
            if (_position >= limit)
            {
                _onReadFail?.Invoke();
                throw new IOException("The device is gone.");
            }

            buffer = buffer[..(int)Math.Min(buffer.Length, limit - _position)];
        }

        var read = _inner.Read(buffer);
        _position += read;
        return read;
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        new(Read(buffer.Span));

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

    /// <inheritdoc/>
    public override void SetLength(long value) => _inner.SetLength(value);

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_failWrites)
        {
            throw new IOException("The disk is full.");
        }

        _inner.Write(buffer);
    }

    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// An <see cref="IReadOnlyFiles"/> whose <c>OpenRead</c> is decided by a function.
/// </summary>
internal sealed class HookReadOnlyFiles : ReadOnlyFilesFake
{
    private readonly Func<string, Func<Stream>, Stream> _open;

    /// <summary>
    /// Creates the wrapper.
    /// </summary>
    /// <param name="inner">The real file access.</param>
    /// <param name="open">Receives the path and a function that opens the real stream, and returns the stream to use.</param>
    public HookReadOnlyFiles(IReadOnlyFiles inner, Func<string, Func<Stream>, Stream> open)
        : base(inner)
    {
        _open = open;
    }

    /// <inheritdoc/>
    public override Stream OpenRead(string path) => _open(path, () => Inner.OpenRead(path));
}

/// <summary>
/// An <see cref="IProgress{T}"/> that cancels a token when a number of files are done.
/// </summary>
internal sealed class CancelAtProgress : IProgress<ImportProgress>
{
    private readonly CancellationTokenSource _cts;
    private readonly int _doneFiles;

    /// <summary>
    /// Creates the progress sink.
    /// </summary>
    /// <param name="cts">The source to cancel.</param>
    /// <param name="doneFiles">The <see cref="ImportProgress.DoneFiles"/> value that triggers the cancel.</param>
    public CancelAtProgress(CancellationTokenSource cts, int doneFiles)
    {
        _cts = cts;
        _doneFiles = doneFiles;
    }

    /// <inheritdoc/>
    public void Report(ImportProgress value)
    {
        if (value.DoneFiles == _doneFiles)
        {
            _cts.Cancel();
        }
    }
}

public class ImportRunnerInterruptTests
{
    private static readonly DateTime Written = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

    private static string Norm(string? path) => (path ?? "").Replace('\\', '/');

    private static T Real<T>() where T : notnull =>
        new ServiceCollection()
            .AddSingleton<ICardGuard>(new FakeCardGuard(_ => false))
            .AddCommonPlatform()
            .BuildServiceProvider()
            .GetRequiredService<T>();

    private static Task<ImportResult> Run(
        RunnerEnv env,
        ImportPlan? plan = null,
        IReadOnlySet<string>? selected = null,
        IReadOnlyFiles? files = null,
        INewFiles? newFiles = null,
        IProgress<ImportProgress>? progress = null,
        CancellationToken? ct = null)
    {
        var services = new ServiceCollection().AddImportModule().AddCommonPlatform();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(_ => false));
        services.AddSingleton<IImportHistory>(env.History);
        services.AddSingleton<TimeProvider>(new ZoneTimeProvider());
        if (files is not null)
        {
            services.AddSingleton(files);
        }

        if (newFiles is not null)
        {
            services.AddSingleton(newFiles);
        }

        var runner = services.BuildServiceProvider().GetRequiredService<IImportRunner>();
        return runner.RunAsync(plan ?? env.Plan(), selected ?? env.Selected, progress, ct ?? TestContext.Current.CancellationToken);
    }

    private static RunnerEnv ThreeFiles()
    {
        var env = new RunnerEnv();
        env.AddSource("A.JPG", 1);
        env.AddSource("B.JPG", 2);
        env.AddSource("C.JPG", 3);
        return env;
    }

    private static string[] DstNames(RunnerEnv env) =>
        Directory.Exists(env.DstDir)
            ? Directory.GetFiles(env.DstDir).Select(Path.GetFileName).Select(n => n!).Order().ToArray()
            : Array.Empty<string>();

    /// <summary>
    /// Builds a files wrapper that simulates pulling the card out while <c>B.JPG</c> is being read.
    /// </summary>
    private static HookReadOnlyFiles CardPulledAtB(RunnerEnv env)
    {
        var dead = false;
        return new HookReadOnlyFiles(Real<IReadOnlyFiles>(), (path, open) =>
        {
            var p = Norm(path);
            if (!p.StartsWith(env.SrcDir + "/", StringComparison.Ordinal))
            {
                return open();
            }

            if (dead)
            {
                throw new IOException("The card was removed.");
            }

            return p.EndsWith("/B.JPG", StringComparison.Ordinal)
                ? new HookStream(open(), readLimit: 400, onReadFail: () => dead = true)
                : open();
        });
    }

    [Fact]
    public async Task test_TC_1_6_01_pulled_card_leaves_no_part_file()
    {
        using var env = ThreeFiles();

        var result = await Run(env, files: CardPulledAtB(env));

        Assert.Equal(3, result.Items.Count);
        Assert.Equal(ImportOutcome.Imported, result.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Failed, result.Items[1].Outcome);
        Assert.NotNull(result.Items[1].Error);
        Assert.Equal(ImportOutcome.Failed, result.Items[2].Outcome);
        Assert.NotNull(result.Items[2].Error);
        Assert.Equal(new[] { "A.JPG" }, DstNames(env));
        Assert.Empty(env.PartFiles());
    }

    [Fact]
    public async Task test_TC_1_6_02_second_run_copies_only_the_missing_files()
    {
        using var env = ThreeFiles();
        await Run(env, files: CardPulledAtB(env));

        var result = await Run(env);

        Assert.Equal(3, result.Items.Count);
        Assert.Equal(ImportOutcome.AlreadyThere, result.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Imported, result.Items[1].Outcome);
        Assert.Equal(ImportOutcome.Imported, result.Items[2].Outcome);
        Assert.Equal(new[] { "A.JPG", "B.JPG", "C.JPG" }, DstNames(env));
    }

    [Fact]
    public async Task test_TC_1_6_03_source_is_unchanged_after_an_interrupted_run()
    {
        using var env = ThreeFiles();
        var sources = new[] { "A.JPG", "B.JPG", "C.JPG" }.Select(n => env.SrcDir + "/" + n).ToArray();
        var shaBefore = sources.Select(RunnerEnv.Sha).ToArray();
        var timeBefore = sources.Select(File.GetLastWriteTimeUtc).ToArray();

        await Run(env, files: CardPulledAtB(env));

        Assert.Equal(shaBefore, sources.Select(RunnerEnv.Sha).ToArray());
        Assert.Equal(timeBefore, sources.Select(File.GetLastWriteTimeUtc).ToArray());
    }

    [Fact]
    public async Task test_TC_1_6_04_write_error_fails_only_that_file()
    {
        using var env = ThreeFiles();
        var newFiles = new HookNewFiles(Real<INewFiles>())
        {
            WrapPart = (path, stream) =>
                Norm(path).EndsWith("/B.JPG", StringComparison.Ordinal) ? new HookStream(stream, failWrites: true) : stream,
        };

        var result = await Run(env, newFiles: newFiles);

        Assert.Equal(ImportOutcome.Imported, result.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Failed, result.Items[1].Outcome);
        Assert.NotNull(result.Items[1].Error);
        Assert.Equal(ImportOutcome.Imported, result.Items[2].Outcome);
        Assert.False(File.Exists(env.DstDir + "/B.JPG"));
        Assert.Empty(env.PartFiles());
    }

    [Fact]
    public async Task test_TC_1_6_05_broken_pair_resumes_with_the_same_number()
    {
        using var env = new RunnerEnv();
        env.AddSource("A.JPG", 71);
        env.AddSource("A.RAF", 72);
        var files = new HookReadOnlyFiles(Real<IReadOnlyFiles>(), (path, open) =>
            Norm(path).EndsWith("/100_FUJI/A.RAF", StringComparison.Ordinal) ? throw new IOException("Read error.") : open());

        var first = await Run(env, files: files);
        var second = await Run(env);

        Assert.Equal(ImportOutcome.Imported, first.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Failed, first.Items[1].Outcome);
        Assert.Equal(ImportOutcome.AlreadyThere, second.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Imported, second.Items[1].Outcome);
        Assert.Equal(env.DstDir + "/A.RAF", Norm(second.Items[1].TargetPath));
        Assert.DoesNotContain(env.AllDstFiles(), f => Path.GetFileName(f).StartsWith("A_1.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task test_TC_1_6_06_cancel_inside_a_file_discards_it()
    {
        using var env = ThreeFiles();
        using var cts = new CancellationTokenSource();
        var files = new HookReadOnlyFiles(Real<IReadOnlyFiles>(), (path, open) =>
            Norm(path).EndsWith("/100_FUJI/B.JPG", StringComparison.Ordinal)
                ? new HookStream(open(), onFirstRead: cts.Cancel)
                : open());

        var result = await Run(env, files: files, ct: cts.Token);

        Assert.Equal(ImportOutcome.Imported, result.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Cancelled, result.Items[1].Outcome);
        Assert.Equal(ImportOutcome.Cancelled, result.Items[2].Outcome);
        Assert.Equal(new[] { "A.JPG" }, DstNames(env));
        Assert.Empty(env.PartFiles());
        Assert.Single(env.History.Adds);
        Assert.Single(env.History.Events, e => e == "Flush");
    }

    [Fact]
    public async Task test_TC_1_6_07_cancel_between_files_keeps_the_finished_file()
    {
        using var env = ThreeFiles();
        using var cts = new CancellationTokenSource();

        var result = await Run(env, progress: new CancelAtProgress(cts, 1), ct: cts.Token);

        Assert.Equal(ImportOutcome.Imported, result.Items[0].Outcome);
        Assert.Equal(ImportOutcome.Cancelled, result.Items[1].Outcome);
        Assert.Equal(ImportOutcome.Cancelled, result.Items[2].Outcome);
        Assert.True(File.Exists(env.DstDir + "/A.JPG"));
        Assert.False(File.Exists(env.DstDir + "/B.JPG"));
        Assert.False(File.Exists(env.DstDir + "/C.JPG"));
    }

    [Fact]
    public async Task test_TC_1_6_08_cancel_before_start_does_nothing()
    {
        using var env = ThreeFiles();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var newFiles = new HookNewFiles(Real<INewFiles>());

        var result = await Run(env, newFiles: newFiles, ct: cts.Token);

        Assert.Equal(3, result.Items.Count);
        Assert.All(result.Items, item => Assert.Equal(ImportOutcome.Cancelled, item.Outcome));
        Assert.Equal(0, newFiles.CreatePartCalls);
        Assert.Empty(env.AllDstFiles());
    }

    [Fact]
    public async Task test_TC_1_6_09_leftover_part_file_does_not_block_the_import()
    {
        using var env = new RunnerEnv();
        var source = env.AddSource("A.JPG", 1);
        env.PutDst("A.JPG.spm-part", RunnerEnv.Bytes(90, 100));

        var result = await Run(env);

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.Imported, item.Outcome);
        Assert.Equal(env.DstDir + "/A.JPG", Norm(item.TargetPath));
        Assert.Equal(RunnerEnv.Sha(source), RunnerEnv.Sha(env.DstDir + "/A.JPG"));
        Assert.Empty(env.PartFiles());
    }

    [Fact]
    public async Task test_TC_1_6_10_leftover_part_file_at_a_numbered_name()
    {
        using var env = new RunnerEnv();
        var source = env.AddSource("A.JPG", 1);
        var existing = env.PutDst("A.JPG", RunnerEnv.Bytes(50));
        env.PutDst("A_1.JPG.spm-part", RunnerEnv.Bytes(90, 100));

        var result = await Run(env);

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.Imported, item.Outcome);
        Assert.Equal(env.DstDir + "/A_1.JPG", Norm(item.TargetPath));
        Assert.Equal(RunnerEnv.Sha(source), RunnerEnv.Sha(env.DstDir + "/A_1.JPG"));
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(50)), RunnerEnv.Sha(existing));
        Assert.Empty(env.PartFiles());
    }

    private static RunnerEnv TwoFiles()
    {
        var env = new RunnerEnv();
        env.AddSource("A.JPG", 1);
        env.AddSource("B.JPG", 2);
        return env;
    }

    [Fact]
    public async Task test_TC_1_6_11_one_byte_short_copies_nothing()
    {
        using var env = TwoFiles();
        var newFiles = new HookNewFiles(Real<INewFiles>()) { FreeBytes = 1073743823 };

        var result = await Run(env, newFiles: newFiles);

        Assert.Equal(1, result.MissingBytes);
        Assert.True(result.NotEnoughSpace);
        Assert.False(result.EverythingVerified);
        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, item => Assert.Equal(ImportOutcome.Cancelled, item.Outcome));
        Assert.Equal(0, newFiles.CreatePartCalls);
        Assert.Empty(env.AllDstFiles());
    }

    [Fact]
    public async Task test_TC_1_6_12_exact_fit_runs()
    {
        using var env = TwoFiles();
        var newFiles = new HookNewFiles(Real<INewFiles>()) { FreeBytes = 1073743824 };

        var result = await Run(env, newFiles: newFiles);

        Assert.Equal(0, result.MissingBytes);
        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, item => Assert.Equal(ImportOutcome.Imported, item.Outcome));
    }

    [Fact]
    public async Task test_TC_1_6_13_missing_bytes_are_counted()
    {
        using var env = TwoFiles();
        var newFiles = new HookNewFiles(Real<INewFiles>()) { FreeBytes = 0 };

        var result = await Run(env, newFiles: newFiles);

        Assert.Equal(1073743824, result.MissingBytes);
    }

    [Fact]
    public async Task test_TC_1_6_14_only_selected_files_count()
    {
        using var env = new RunnerEnv();
        env.AddSource("A.JPG", 1);
        env.AddSource("B.JPG", 2, 5000, selected: false);
        var pdf = env.SrcDir + "/doc.pdf";
        File.WriteAllBytes(pdf, RunnerEnv.Bytes(99, 5000));
        var pdfItem = new ImportItem(
            new SourceFile(new FileEntry(pdf, 5000, Written), FileKind.Unsupported, new PhotoMetadata()),
            ImportItemStatus.Unsupported,
            null,
            false,
            false);
        var basePlan = env.Plan();
        var plan = basePlan with { Items = basePlan.Items.Append(pdfItem).ToList() };
        var newFiles = new HookNewFiles(Real<INewFiles>()) { FreeBytes = 1073742824 };

        var result = await Run(env, plan, newFiles: newFiles);

        Assert.Equal(0, result.MissingBytes);
        Assert.Equal(3, result.Items.Count);
        Assert.Equal(ImportOutcome.Imported, result.Items[0].Outcome);
        Assert.Equal(ImportOutcome.NotSelected, result.Items[1].Outcome);
        Assert.Equal(ImportOutcome.Unsupported, result.Items[2].Outcome);
    }

    /// <summary>
    /// Builds a plan with one <c>AlreadyImported</c> item whose target is <c>&lt;dst&gt;/cu/A.JPG</c>.
    /// </summary>
    private static (ImportPlan Plan, string Source, string Target) AlreadyImportedPlan(RunnerEnv env, byte[] targetContent)
    {
        var source = env.SrcDir + "/A.JPG";
        File.WriteAllBytes(source, RunnerEnv.Bytes(1));
        File.SetLastWriteTimeUtc(source, Written);
        var target = env.DstRoot + "/cu/A.JPG";
        Directory.CreateDirectory(env.DstRoot + "/cu");
        File.WriteAllBytes(target, targetContent);
        var metadata = new PhotoMetadata { Make = "FUJIFILM", Model = "X-T1", TakenAt = new DateTime(2026, 12, 21, 10, 0, 0) };
        var item = new ImportItem(
            new SourceFile(new FileEntry(source, 1000, Written), FileKind.Jpeg, metadata),
            ImportItemStatus.AlreadyImported,
            target,
            false,
            false);
        return (new ImportPlan(env.Plan().Request, new[] { item }, ImportPlanError.None), source, target);
    }

    [Fact]
    public async Task test_TC_1_6_15_no_file_to_copy_means_no_space_check()
    {
        using var env = new RunnerEnv();
        var (plan, _, _) = AlreadyImportedPlan(env, RunnerEnv.Bytes(1));
        var newFiles = new HookNewFiles(Real<INewFiles>()) { FreeBytes = 0 };

        var result = await Run(env, plan, new HashSet<string>(), newFiles: newFiles);

        Assert.Equal(0, result.MissingBytes);
        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.AlreadyThere, item.Outcome);
    }

    [Fact]
    public async Task test_TC_1_6_16_matching_already_imported_file_is_already_there()
    {
        using var env = new RunnerEnv();
        var (plan, _, target) = AlreadyImportedPlan(env, RunnerEnv.Bytes(1));
        var newFiles = new HookNewFiles(Real<INewFiles>());

        var result = await Run(env, plan, new HashSet<string>(), newFiles: newFiles);

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.AlreadyThere, item.Outcome);
        Assert.Equal(target, Norm(item.TargetPath));
        Assert.True(result.EverythingVerified);
        Assert.Equal(0, newFiles.CreatePartCalls);
        Assert.Empty(env.History.Adds);
    }

    [Fact]
    public async Task test_TC_1_6_17_same_length_other_content_is_not_there()
    {
        using var env = new RunnerEnv();
        var (plan, _, target) = AlreadyImportedPlan(env, RunnerEnv.Bytes(99));

        var result = await Run(env, plan, new HashSet<string>());

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.NotSelected, item.Outcome);
        Assert.False(result.EverythingVerified);
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(99)), RunnerEnv.Sha(target));
        Assert.Equal(new[] { target }, env.AllDstFiles().Select(Norm).ToArray());
    }

    [Fact]
    public async Task test_TC_1_6_18_other_length_is_not_there()
    {
        using var env = new RunnerEnv();
        var (plan, _, _) = AlreadyImportedPlan(env, RunnerEnv.Bytes(1, 999));

        var result = await Run(env, plan, new HashSet<string>());

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.NotSelected, item.Outcome);
        Assert.False(result.EverythingVerified);
    }

    [Fact]
    public async Task test_TC_1_6_19_unreadable_target_is_not_there()
    {
        using var env = new RunnerEnv();
        var (plan, _, target) = AlreadyImportedPlan(env, RunnerEnv.Bytes(1));
        var files = new HookReadOnlyFiles(Real<IReadOnlyFiles>(), (path, open) =>
            Norm(path) == target ? throw new IOException("Read error.") : open());

        var result = await Run(env, plan, new HashSet<string>(), files: files);

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.NotSelected, item.Outcome);
        Assert.False(result.EverythingVerified);
    }

    [Fact]
    public async Task test_TC_1_6_20_selecting_an_already_imported_file_copies_it_again()
    {
        using var env = new RunnerEnv();
        var (plan, source, target) = AlreadyImportedPlan(env, RunnerEnv.Bytes(99));

        var result = await Run(env, plan, new HashSet<string> { source });

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportOutcome.Imported, item.Outcome);
        Assert.Equal(env.DstRoot + "/cu/A_1.JPG", Norm(item.TargetPath));
        Assert.Equal(RunnerEnv.Sha(source), RunnerEnv.Sha(item.TargetPath!));
        Assert.Equal(RunnerEnv.Sha(RunnerEnv.Bytes(99)), RunnerEnv.Sha(target));
    }

    [Fact]
    public async Task test_TC_1_6_21_plan_with_an_error_is_not_run()
    {
        using var env = new RunnerEnv();
        env.AddSource("A.JPG", 1);
        var plan = env.Plan() with { Error = ImportPlanError.TargetOnCard };
        var newFiles = new HookNewFiles(Real<INewFiles>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => Run(env, plan, newFiles: newFiles));

        Assert.Equal(0, newFiles.CreatePartCalls);
        Assert.Empty(env.AllDstFiles());
    }
}
