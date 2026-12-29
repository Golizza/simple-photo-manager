using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Platform;

/// <summary>
/// Tests of the data directory choice. The class shares a collection with <see cref="AppDataFilesTests"/> because
/// both change an environment variable.
/// </summary>
[Collection("AppData")]
public class AppPathsTests
{
    [Fact]
    public void test_TC_1_11_11_env_variable_changes_directory()
    {
        using var env = new AppDataEnv();
        var expected = Path.Combine(env.Temp, "khac");
        Environment.SetEnvironmentVariable(AppDataEnv.VariableName, expected);

        var paths = AppDataEnv.Build(_ => false).GetRequiredService<IAppPaths>();

        Assert.Equal(expected, paths.DataDirectory);
    }

    [Fact]
    public void test_TC_1_11_12_dev_directory_by_default()
    {
        using var env = new AppDataEnv(null, useDefault: false);
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SimplePhotoManager-Dev");
        var existedBefore = Directory.Exists(expected);

        var paths = AppDataEnv.Build(_ => false).GetRequiredService<IAppPaths>();

        Assert.Equal(expected, paths.DataDirectory);
        Assert.Equal(existedBefore, Directory.Exists(expected));
    }
}
