using SimplePhotoManager.Modules.Library;
using Xunit;

namespace SimplePhotoManager.Tests.Library;

public class NaturalNameComparerTests
{
    [Fact]
    public void test_TC_2_1_01_img_2_before_img_10()
    {
        var names = new List<string> { "IMG_10.JPG", "IMG_2.JPG", "img_1.jpg" };

        names.Sort(NaturalNameComparer.Instance);

        Assert.Equal(new[] { "img_1.jpg", "IMG_2.JPG", "IMG_10.JPG" }, names);
    }

    [Fact]
    public void test_TC_2_1_02_case_only_difference_falls_back_to_ordinal()
    {
        var result = NaturalNameComparer.Instance.Compare("a.jpg", "A.jpg");

        Assert.True(result > 0, $"Expected a positive result but got {result}.");
    }

    [Fact]
    public void test_TC_2_1_03_leading_zero_number()
    {
        var result = NaturalNameComparer.Instance.Compare("IMG_02.JPG", "IMG_2.JPG");

        Assert.True(result < 0, $"Expected a negative result but got {result}.");
    }
}
