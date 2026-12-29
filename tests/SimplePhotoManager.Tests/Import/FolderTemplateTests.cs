using SimplePhotoManager.Modules.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

public class FolderTemplateTests
{
    [Fact]
    public void test_TC_1_2_07_parse_then_format_round_trips()
    {
        const string text = "{camera}/{year}/{year}-{month}-{day}";
        Assert.True(FolderTemplate.TryParse(text, out var t));
        Assert.Equal(text, t!.Format());
        Assert.Equal(text, FolderTemplate.Default.Format());
    }

    [Fact]
    public void test_TC_1_2_08_max_five_levels()
    {
        Assert.True(FolderTemplate.TryParse("a/b/c/d/e", out var t5));
        Assert.Equal(5, t5!.Levels.Count);
        Assert.False(FolderTemplate.TryParse("a/b/c/d/e/f", out var t6));
        Assert.Null(t6);
    }

    [Fact]
    public void test_TC_1_2_09_unclosed_brace_is_rejected()
    {
        Assert.False(FolderTemplate.TryParse("{máy}/{năm", out var t));
        Assert.Null(t);
    }
}
