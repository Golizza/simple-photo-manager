using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

public class ImportPlannerTests
{
    private static readonly DateTime Written = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

    private static PhotoMetadata DefaultMetadata() =>
        new() { Make = "FUJIFILM", Model = "X-T1", TakenAt = new DateTime(2026, 12, 21, 10, 0, 0) };

    private static SourceFile Source(string path, FileKind kind, PhotoMetadata? metadata = null, DateTime? lastWriteUtc = null) =>
        new(new FileEntry(path, 10, lastWriteUtc ?? Written), kind, metadata ?? DefaultMetadata());

    private static ImportRequest Request(
        string? cardRoot = "E:/", string targetRoot = "D:/Anh", CameraNames? names = null) =>
        new(cardRoot, targetRoot, FolderTemplate.Default, "", names ?? new CameraNames(new Dictionary<string, string>()));

    private static ImportPlan Plan(
        IReadOnlyList<SourceFile> files,
        ImportRequest request,
        FakeImportHistory? history = null,
        FakeReadOnlyFiles? readOnlyFiles = null,
        FakeCardGuard? guard = null)
    {
        var provider = ImportTestServices.Build(
            readOnlyFiles ?? new FakeReadOnlyFiles(),
            new FakeMetadataReader(_ => new PhotoMetadata()),
            history ?? new FakeImportHistory((_, _, _) => null),
            guard ?? new FakeCardGuard(_ => false));
        return provider.GetRequiredService<IImportPlanner>().Plan(files, request);
    }

    [Fact]
    public void test_TC_1_4_03_all_four_kinds_are_planned_as_new()
    {
        var files = new[]
        {
            Source("E:/DCIM/100_FUJI/DSCF0001.JPG", FileKind.Jpeg),
            Source("E:/DCIM/100_FUJI/DSCF0001.RAF", FileKind.Raw),
            Source("E:/DCIM/101_FUJI/IMG_0002.HEIC", FileKind.Heic),
            Source("E:/DCIM/101_FUJI/MOV_0003.MP4", FileKind.Video),
        };

        var plan = Plan(files, Request());

        Assert.Equal(4, plan.Items.Count);
        Assert.All(plan.Items, item =>
        {
            Assert.Equal(ImportItemStatus.New, item.Status);
            Assert.True(item.SelectedByDefault);
            Assert.False(item.UsedFileDate);
        });
        Assert.Equal(
            new[]
            {
                "D:/Anh/X-T1/2026/2026-12-21/DSCF0001.JPG",
                "D:/Anh/X-T1/2026/2026-12-21/DSCF0001.RAF",
                "D:/Anh/X-T1/2026/2026-12-21/IMG_0002.HEIC",
                "D:/Anh/X-T1/2026/2026-12-21/MOV_0003.MP4",
            },
            plan.Items.Select(i => i.TargetPath).ToArray());
    }

    [Fact]
    public void test_TC_1_4_04_unknown_files_are_listed_as_unsupported()
    {
        var files = new[]
        {
            Source("E:/DCIM/doc.pdf", FileKind.Unsupported),
            Source("E:/DCIM/logo.png", FileKind.OtherImage),
        };

        var plan = Plan(files, Request());

        Assert.Equal(2, plan.Items.Count);
        Assert.All(plan.Items, item =>
        {
            Assert.Equal(ImportItemStatus.Unsupported, item.Status);
            Assert.Null(item.TargetPath);
            Assert.False(item.SelectedByDefault);
        });
    }

    private static FakeImportHistory HistoryWithOldJpeg() =>
        new((name, length, takenAt) =>
            name == "DSCF0001.JPG" && length == 10 && takenAt == new DateTime(2026, 12, 21, 3, 0, 0)
                ? new ImportRecord("DSCF0001.JPG", 10, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc), "D:/Cu/DSCF0001.JPG")
                : null);

    [Fact]
    public void test_TC_1_4_05_already_imported_when_target_still_exists()
    {
        var history = HistoryWithOldJpeg();
        var readOnlyFiles = new FakeReadOnlyFiles();
        readOnlyFiles.Existing.Add("D:/Cu/DSCF0001.JPG");

        var plan = Plan(
            new[] { Source("E:/DCIM/100_FUJI/DSCF0001.JPG", FileKind.Jpeg) },
            Request(),
            history,
            readOnlyFiles);

        var item = Assert.Single(plan.Items);
        Assert.Equal(ImportItemStatus.AlreadyImported, item.Status);
        Assert.False(item.SelectedByDefault);
        Assert.Equal("D:/Cu/DSCF0001.JPG", item.TargetPath);
        Assert.Contains(history.Calls, c => c.TakenAt == new DateTime(2026, 12, 21, 3, 0, 0));
    }

    [Fact]
    public void test_TC_1_4_06_imported_before_but_target_gone_is_new()
    {
        var plan = Plan(
            new[] { Source("E:/DCIM/100_FUJI/DSCF0001.JPG", FileKind.Jpeg) },
            Request(),
            HistoryWithOldJpeg(),
            new FakeReadOnlyFiles());

        var item = Assert.Single(plan.Items);
        Assert.Equal(ImportItemStatus.New, item.Status);
        Assert.True(item.SelectedByDefault);
        Assert.Equal("D:/Anh/X-T1/2026/2026-12-21/DSCF0001.JPG", item.TargetPath);
    }

    [Fact]
    public void test_TC_1_4_07_renamed_camera_is_used_in_target()
    {
        var names = new CameraNames(new Dictionary<string, string> { ["ILCE-7C"] = "Sony A7C" });
        var metadata = new PhotoMetadata
        {
            Make = "SONY",
            Model = "ILCE-7C",
            TakenAt = new DateTime(2026, 12, 21, 9, 30, 0),
        };

        var plan = Plan(
            new[] { Source("E:/DCIM/100MSDCF/DSC01234.JPG", FileKind.Jpeg, metadata) },
            Request(names: names));

        var item = Assert.Single(plan.Items);
        Assert.Equal("D:/Anh/Sony A7C/2026/2026-12-21/DSC01234.JPG", item.TargetPath);
    }

    [Fact]
    public void test_TC_1_4_08_missing_camera_model_is_unknown()
    {
        var metadata = new PhotoMetadata { Model = null, TakenAt = new DateTime(2026, 12, 21, 10, 0, 0) };

        var plan = Plan(new[] { Source("E:/DCIM/X.JPG", FileKind.Jpeg, metadata) }, Request());

        var item = Assert.Single(plan.Items);
        Assert.Equal("D:/Anh/Unknown camera/2026/2026-12-21/X.JPG", item.TargetPath);
    }

    [Fact]
    public void test_TC_1_4_09_missing_taken_time_uses_file_date_in_local_time()
    {
        var metadata = new PhotoMetadata { Make = "FUJIFILM", Model = "X-T1", TakenAt = null };
        var lastWrite = new DateTime(2026, 12, 20, 20, 30, 0, DateTimeKind.Utc);
        var history = new FakeImportHistory((_, _, _) => null);

        var plan = Plan(
            new[] { Source("E:/DCIM/DSCF0009.JPG", FileKind.Jpeg, metadata, lastWrite) },
            Request(),
            history);

        var item = Assert.Single(plan.Items);
        Assert.True(item.UsedFileDate);
        Assert.Equal("D:/Anh/X-T1/2026/2026-12-21/DSCF0009.JPG", item.TargetPath);
        Assert.Contains(history.Calls, c => c.TakenAt == new DateTime(2026, 12, 20, 20, 30, 0));
    }

    [Fact]
    public void test_TC_1_4_10_target_inside_card_is_rejected()
    {
        var plan = Plan(Array.Empty<SourceFile>(), Request(cardRoot: "E:/", targetRoot: "E:/Anh"));

        Assert.Equal(ImportPlanError.TargetOnCard, plan.Error);
    }

    [Fact]
    public void test_TC_1_4_11_card_path_compare_ignores_case_and_slash_style()
    {
        var plan = Plan(Array.Empty<SourceFile>(), Request(cardRoot: "E:\\", targetRoot: "e:/anh"));

        Assert.Equal(ImportPlanError.TargetOnCard, plan.Error);
    }

    [Fact]
    public void test_TC_1_4_12_target_on_another_card_is_rejected()
    {
        var guard = new FakeCardGuard(path => path == "F:/Anh");

        var plan = Plan(
            Array.Empty<SourceFile>(), Request(cardRoot: null, targetRoot: "F:/Anh"), guard: guard);

        Assert.Equal(ImportPlanError.TargetOnCard, plan.Error);
    }

    [Fact]
    public void test_TC_1_4_13_valid_target_has_no_error()
    {
        var plan = Plan(Array.Empty<SourceFile>(), Request());

        Assert.Equal(ImportPlanError.None, plan.Error);
    }
}
