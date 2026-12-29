using SimplePhotoManager.Modules.Import;
using Xunit;

namespace SimplePhotoManager.Tests.Import;

public class CameraNamesTests
{
    private static CameraNames WithSonyAlias() =>
        new(new Dictionary<string, string> { ["ILCE-7C"] = "Sony A7C" });

    [Fact]
    public void test_TC_1_3_01_assigned_name_is_used()
    {
        Assert.Equal("Sony A7C", WithSonyAlias().Resolve("ILCE-7C"));
    }

    [Fact]
    public void test_TC_1_3_02_unassigned_camera_keeps_model_code()
    {
        Assert.Equal("X-T1", WithSonyAlias().Resolve("X-T1"));
    }

    [Fact]
    public void test_TC_1_3_03_missing_model_is_unknown()
    {
        var names = new CameraNames(new Dictionary<string, string>());

        Assert.Equal("Unknown camera", names.Resolve(null));
        Assert.Equal("Unknown camera", names.Resolve(""));
    }
}
