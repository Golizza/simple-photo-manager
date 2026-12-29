using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

public class ImportHistoryTests
{
    private const string HistoryPath = "/data/import-history.json";

    private static readonly DateTime Taken = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

    private static IImportHistory Create(MemoryAppDataFiles files)
    {
        var services = new ServiceCollection().AddImportModule();
        services.AddSingleton<IAppDataFiles>(files);
        services.AddSingleton<IAppPaths>(new FixedAppPaths());
        return services.BuildServiceProvider().GetRequiredService<IImportHistory>();
    }

    [Fact]
    public void test_TC_1_5_22_history_is_saved_and_read_back()
    {
        var files = new MemoryAppDataFiles();
        var history = Create(files);

        history.Add(new ImportRecord("A.JPG", 1000, Taken, "/dst/A.JPG"));
        history.Flush();
        var reloaded = Create(files);

        var json = files.Files[HistoryPath];
        Assert.Contains("\"version\": 1", json);
        Assert.Contains("2026-12-21T03:00:00Z", json);
        var found = reloaded.Find("a.jpg", 1000, new DateTime(2026, 12, 21, 3, 0, 0));
        Assert.NotNull(found);
        Assert.Equal("/dst/A.JPG", found.TargetPath);
        Assert.Null(reloaded.Find("A.JPG", 999, new DateTime(2026, 12, 21, 3, 0, 0)));
    }

    [Fact]
    public void test_TC_1_5_23_broken_file_is_treated_as_empty_and_kept_aside()
    {
        var files = new MemoryAppDataFiles();
        files.Files[HistoryPath] = "{ hỏng";

        var history = Create(files);
        var found = history.Find("A.JPG", 1000, new DateTime(2026, 12, 21, 3, 0, 0));
        history.Add(new ImportRecord("A.JPG", 1000, Taken, "/dst/A.JPG"));
        history.Flush();

        Assert.Null(found);
        var backup = files.Writes.FindIndex(w =>
            w.Path.StartsWith(HistoryPath + ".hong-", StringComparison.Ordinal) && w.Content == "{ hỏng");
        var fresh = files.Writes.FindIndex(w => w.Path == HistoryPath);
        Assert.True(backup >= 0, "The broken content was not copied to import-history.json.hong-<time>.");
        Assert.True(fresh > backup, "The new file must be written after the backup.");
    }
}
