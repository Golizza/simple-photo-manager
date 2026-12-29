using SimplePhotoManager.Modules.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

public class NameSanitizerTests
{
    [Fact]
    public void test_TC_1_3_04_all_nine_forbidden_chars_become_dash()
    {
        Assert.Equal("a-b-c-d-e-f-g-h-i-j", NameSanitizer.Clean("a\\b/c:d*e?f\"g<h>i|j"));
    }

    [Fact]
    public void test_TC_1_3_05_trailing_spaces_and_dots_are_trimmed()
    {
        Assert.Equal("Da Lat", NameSanitizer.Clean("Da Lat . "));
        Assert.Equal("Hue", NameSanitizer.Clean("Hue..."));
    }

    [Fact]
    public void test_TC_1_3_06_windows_reserved_names_get_underscore()
    {
        Assert.Equal("CON_", NameSanitizer.Clean("CON"));
        Assert.Equal("aux_", NameSanitizer.Clean("aux"));
        Assert.Equal("COM1_", NameSanitizer.Clean("COM1"));
        Assert.Equal("LPT9_", NameSanitizer.Clean("LPT9"));
        Assert.Equal("CON_", NameSanitizer.Clean("CON. "));
    }

    [Fact]
    public void test_TC_1_3_07_near_reserved_and_normal_names_unchanged()
    {
        Assert.Equal("COM10", NameSanitizer.Clean("COM10"));
        Assert.Equal("CONSOLE", NameSanitizer.Clean("CONSOLE"));
        Assert.Equal("Sony A7C", NameSanitizer.Clean("Sony A7C"));
    }
}
