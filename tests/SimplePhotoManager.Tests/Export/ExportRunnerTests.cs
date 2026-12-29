using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Export;

/// <summary>
/// An <see cref="IExportEncoder"/> that writes 10 bytes and can fail, cancel or count calls running at once.
/// </summary>
internal sealed class FakeExportEncoder : IExportEncoder
{
    private int _running;
    private int _maxRunning;

    /// <summary>
    /// Gets or sets the file name whose encoding throws an <see cref="IOException"/>, or <see langword="null"/>.
    /// </summary>
    public string? FailOn { get; set; }

    /// <summary>
    /// Gets or sets the source that every encoding cancels before it throws <see cref="OperationCanceledException"/>.
    /// </summary>
    public CancellationTokenSource? CancelOnEncode { get; set; }

    /// <summary>
    /// Gets or sets how long each encoding waits, in milliseconds.
    /// </summary>
    public int DelayMilliseconds { get; set; }

    /// <summary>
    /// Gets the largest number of encodings that ran at the same time.
    /// </summary>
    public int MaxRunning => Volatile.Read(ref _maxRunning);

    /// <inheritdoc/>
    public void Encode(Stream source, string fileName, Stream target, PhotoEdit edit, int quality, int? maxLongEdge, bool keepGps)
    {
        var now = Interlocked.Increment(ref _running);
        try
        {
            int seen;
            while (now > (seen = Volatile.Read(ref _maxRunning)))
            {
                Interlocked.CompareExchange(ref _maxRunning, now, seen);
            }

            target.Write(new byte[10]);
            if (DelayMilliseconds > 0)
            {
                Thread.Sleep(DelayMilliseconds);
            }

            if (CancelOnEncode is not null)
            {
                CancelOnEncode.Cancel();
                throw new OperationCanceledException(CancelOnEncode.Token);
            }

            if (FailOn is not null && string.Equals(fileName, FailOn, StringComparison.Ordinal))
            {
                throw new IOException("disk error");
            }
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }
}

/// <summary>
/// An <see cref="IProgress{T}"/> that records export reports synchronously and safely across threads.
/// </summary>
internal sealed class ExportProgressLog : IProgress<ExportProgress>
{
    private readonly object _gate = new();
    private readonly List<ExportProgress> _reports = new();

    /// <summary>
    /// Gets a copy of the reports received so far.
    /// </summary>
    public IReadOnlyList<ExportProgress> Reports
    {
        get
        {
            lock (_gate)
            {
                return _reports.ToList();
            }
        }
    }

    /// <inheritdoc/>
    public void Report(ExportProgress value)
    {
        lock (_gate)
        {
            _reports.Add(value);
        }
    }
}

public sealed class ExportRunnerTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "spm-export-" + Guid.NewGuid().ToString("N")).Replace('\\', '/');

    private readonly FakeExportEncoder _encoder = new();

    public ExportRunnerTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void test_TC_4_4_01_default_options()
    {
        var options = new ExportOptions();

        Assert.Equal(90, options.Quality);
        Assert.Equal(ExportSize.Original, options.Size);
        Assert.Null(options.TargetDirectory);
        Assert.True(options.KeepGps);
    }

    [Fact]
    public async Task test_TC_4_4_02_xuat_folder_next_to_photo()
    {
        var photo = Photo("p/a.jpg");

        var results = await RunAsync([photo], new ExportOptions());

        var result = Assert.Single(results);
        Assert.Equal(ExportOutcome.Exported, result.Outcome);
        Assert.Equal(_root + "/p/Xuat/a.jpg", Normalize(result.TargetPath));
        Assert.True(File.Exists(_root + "/p/Xuat/a.jpg"));
    }

    [Fact]
    public async Task test_TC_4_4_03_never_overwrites()
    {
        var photo = Photo("p/a.jpg");
        var old = new byte[500];
        new Random(44).NextBytes(old);
        Directory.CreateDirectory(_root + "/p/Xuat");
        File.WriteAllBytes(_root + "/p/Xuat/a.jpg", old);
        var before = Convert.ToHexString(SHA256.HashData(old));

        var results = await RunAsync([photo], new ExportOptions());

        var result = Assert.Single(results);
        Assert.Equal(ExportOutcome.Exported, result.Outcome);
        Assert.Equal(_root + "/p/Xuat/a_1.jpg", Normalize(result.TargetPath));
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_root + "/p/Xuat/a.jpg"))));
    }

    [Fact]
    public async Task test_TC_4_4_04_two_sources_with_same_name()
    {
        var first = Photo("p/a.jpg");
        var second = Photo("q/a.jpg");
        var options = new ExportOptions { TargetDirectory = _root + "/out" };

        var results = await RunAsync([first, second], options);

        Assert.Equal(2, results.Count);
        Assert.Equal(first, results[0].SourcePath);
        Assert.Equal(second, results[1].SourcePath);
        Assert.Equal(_root + "/out/a.jpg", Normalize(results[0].TargetPath));
        Assert.Equal(_root + "/out/a_1.jpg", Normalize(results[1].TargetPath));
    }

    [Fact]
    public async Task test_TC_4_4_05_one_failure_does_not_stop_the_batch()
    {
        var photos = new[] { Photo("p/a.jpg"), Photo("p/b.jpg"), Photo("p/c.jpg") };
        _encoder.FailOn = "b.jpg";

        var results = await RunAsync(photos, new ExportOptions());

        Assert.Equal(
            [ExportOutcome.Exported, ExportOutcome.Failed, ExportOutcome.Exported],
            results.Select(r => r.Outcome).ToArray());
        Assert.NotNull(results[1].Error);
        Assert.False(File.Exists(_root + "/p/Xuat/b.jpg"));
        Assert.Empty(Directory.GetFiles(_root, "*.spm-part", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task test_TC_4_4_06_cancel_leaves_no_partial_file()
    {
        var photos = new[] { Photo("p/a.jpg"), Photo("p/b.jpg"), Photo("p/c.jpg") };
        using var cts = new CancellationTokenSource();
        _encoder.CancelOnEncode = cts;

        var results = await RunAsync(photos, new ExportOptions(), ct: cts.Token);

        Assert.Equal(3, results.Count);
        Assert.All(results, r => Assert.Equal(ExportOutcome.Cancelled, r.Outcome));
        var written = Directory.Exists(_root + "/p/Xuat")
            ? Directory.GetFiles(_root + "/p/Xuat")
            : [];
        Assert.True(written.Length == 0, "Đích còn file: " + string.Join(", ", written));
    }

    [Fact]
    public async Task test_TC_4_4_07_target_on_card_fails()
    {
        var photo = Photo("p/a.jpg");
        var options = new ExportOptions { TargetDirectory = _root + "/card/x" };

        var results = await RunAsync(
            [photo], options, onCard: path => path.Replace('\\', '/').StartsWith(_root + "/card", StringComparison.Ordinal));

        var result = Assert.Single(results);
        Assert.Equal(ExportOutcome.Failed, result.Outcome);
        Assert.False(Directory.Exists(_root + "/card"));
    }

    [Fact]
    public async Task test_TC_4_4_08_parallel_at_most_four()
    {
        var photos = Enumerable.Range(0, 20).Select(i => Photo($"p/img{i:00}.jpg")).ToArray();
        _encoder.DelayMilliseconds = 20;

        var results = await RunAsync(photos, new ExportOptions());

        Assert.All(results, r => Assert.Equal(ExportOutcome.Exported, r.Outcome));
        Assert.True(_encoder.MaxRunning <= 4, $"Có {_encoder.MaxRunning} lời gọi chạy cùng lúc.");
    }

    [Fact]
    public async Task test_TC_4_4_09_progress_ends_at_total()
    {
        var photos = new[] { Photo("p/a.jpg"), Photo("p/b.jpg"), Photo("p/c.jpg") };
        var progress = new ExportProgressLog();

        await RunAsync(photos, new ExportOptions(), progress);

        var reports = progress.Reports;
        Assert.NotEmpty(reports);
        Assert.Equal(new ExportProgress(3, 3), reports[^1]);
    }

    [Fact]
    public async Task test_TC_4_4_10_source_is_unchanged()
    {
        var photo = Photo("p/a.jpg");
        var written = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(photo, written);
        var before = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo)));

        var edit = PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Exposure = 1.0 } };
        using var provider = BuildProvider(_ => false);
        provider.GetRequiredService<IEditStore>().Save(photo, edit);
        var results = await provider.GetRequiredService<IExportRunner>()
            .RunAsync([photo], new ExportOptions(), null, TestContext.Current.CancellationToken);

        Assert.Equal(ExportOutcome.Exported, Assert.Single(results).Outcome);
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(photo))));
        Assert.Equal(written, File.GetLastWriteTimeUtc(photo));
    }

    /// <summary>
    /// Creates a source photo with deterministic bytes.
    /// </summary>
    /// <param name="relative">The path below the temporary root.</param>
    /// <returns>The path of the file.</returns>
    private string Photo(string relative)
    {
        var path = _root + "/" + relative;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new byte[300];
        new Random(12345).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>
    /// Builds the services with the real files and the fake encoder.
    /// </summary>
    /// <param name="onCard">Tells which paths are on a card.</param>
    /// <returns>The service provider.</returns>
    private ServiceProvider BuildProvider(Func<string, bool> onCard)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICardGuard>(new FakeCardGuard(onCard));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IExportEncoder>(_encoder);
        services.AddCommonPlatform().AddEditingModule().AddExportModule();
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Runs the export with the fake encoder.
    /// </summary>
    /// <param name="photos">The photos to export.</param>
    /// <param name="options">The export options.</param>
    /// <param name="progress">Receives progress reports, or <see langword="null"/>.</param>
    /// <param name="onCard">Tells which paths are on a card; <see langword="null"/> means none.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The results.</returns>
    private async Task<IReadOnlyList<ExportItemResult>> RunAsync(
        IReadOnlyList<string> photos,
        ExportOptions options,
        IProgress<ExportProgress>? progress = null,
        Func<string, bool>? onCard = null,
        CancellationToken? ct = null)
    {
        using var provider = BuildProvider(onCard ?? (_ => false));
        return await provider.GetRequiredService<IExportRunner>()
            .RunAsync(photos, options, progress, ct ?? TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Turns a path into forward slashes for comparison.
    /// </summary>
    /// <param name="path">The path, or <see langword="null"/>.</param>
    /// <returns>The path with forward slashes, or an empty text when there is none.</returns>
    private static string Normalize(string? path) => (path ?? string.Empty).Replace('\\', '/');
}
