using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

/// <summary>
/// Tests of the editing rules.
/// </summary>
public class EditRulesTests
{
    [Fact]
    public void test_TC_3_5_14_only_jpeg()
    {
        var kinds = Enum.GetValues<FileKind>();

        Assert.Equal(6, kinds.Length);
        foreach (var kind in kinds)
        {
            Assert.True(
                EditRules.CanEdit(kind) == (kind == FileKind.Jpeg),
                "Wrong answer for " + kind + ": expected " + (kind == FileKind.Jpeg));
        }
    }
}
