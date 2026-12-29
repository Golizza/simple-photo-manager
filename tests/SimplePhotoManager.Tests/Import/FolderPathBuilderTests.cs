using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

public class FolderPathBuilderTests
{
    [Fact]
    public void test_TC_1_2_01_default_template_gives_requirement_example()
    {
        var path = FolderPathBuilder.Build(FolderTemplate.Default,
            new TemplateValues("Sony A7C", "Sony", new DateTime(2026, 12, 21), FileKind.Jpeg, ""));
        Assert.Equal("Sony A7C/2026/2026-12-21", path);
    }

    [Fact]
    public void test_TC_1_2_02_month_and_day_have_two_digits()
    {
        var path = FolderPathBuilder.Build(FolderTemplate.Default,
            new TemplateValues("Sony A7C", "Sony", new DateTime(2026, 5, 4), FileKind.Jpeg, ""));
        Assert.Equal("Sony A7C/2026/2026-05-04", path);
    }

    [Fact]
    public void test_TC_1_2_03_empty_event_makes_no_empty_folder()
    {
        Assert.True(FolderTemplate.TryParse("{máy}/{sự kiện}/{năm}", out var t));
        var path = FolderPathBuilder.Build(t!,
            new TemplateValues("Sony A7C", "Sony", new DateTime(2026, 12, 21), FileKind.Jpeg, ""));
        Assert.Equal("Sony A7C/2026", path);
    }

    [Fact]
    public void test_TC_1_2_04_level_with_only_space_left_is_trimmed()
    {
        Assert.True(FolderTemplate.TryParse("{năm} {sự kiện}", out var t));
        var path = FolderPathBuilder.Build(t!,
            new TemplateValues("Sony A7C", "Sony", new DateTime(2026, 12, 21), FileKind.Jpeg, ""));
        Assert.Equal("2026", path);
    }

    [Fact]
    public void test_TC_1_2_05_forbidden_chars_in_values_are_cleaned()
    {
        var path = FolderPathBuilder.Build(FolderTemplate.Default,
            new TemplateValues("A/B:C", "X", new DateTime(2026, 12, 21), FileKind.Jpeg, ""));
        Assert.Equal("A-B-C/2026/2026-12-21", path);
    }

    [Fact]
    public void test_TC_1_2_06_kind_and_make_tokens()
    {
        Assert.True(FolderTemplate.TryParse("{hãng}/{loại}", out var t));
        var path = FolderPathBuilder.Build(t!,
            new TemplateValues("Sony A7C", "Fujifilm", new DateTime(2026, 12, 21), FileKind.Raw, ""));
        Assert.Equal("Fujifilm/RAW", path);
    }
}
