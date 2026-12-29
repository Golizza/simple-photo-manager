using System.Reflection;
using Xunit;

namespace SimplePhotoManager.Tests.Architecture;

// Kiểm bảng và luật 1, 3 ở docs/architecture.md §4, bằng cách đọc tham chiếu của assembly đã biên dịch.
public class DependencyRulesTests
{
    private const string Prefix = "SimplePhotoManager";
    private const string Injection = "Microsoft.Extensions.DependencyInjection.Abstractions";

    private static readonly string[] _modules =
        ["Modules.Import", "Modules.Library", "Modules.Editing", "Modules.Presets", "Modules.Export"];

    // Project → project khác và gói ngoài được tham chiếu. App được dùng tất cả nên không có ở đây.
    private static readonly Dictionary<string, string[]> _allowed = new()
    {
        ["SharedKernel"] = [],
        ["Modules.Import"] = ["SharedKernel", Injection],
        ["Modules.Library"] = ["SharedKernel", Injection],
        ["Modules.Editing"] = ["SharedKernel", Injection],
        ["Modules.Presets"] = ["SharedKernel", "Modules.Editing", Injection],
        ["Modules.Export"] = ["SharedKernel", "Modules.Editing", Injection],
        ["Imaging"] =
        [
            "SharedKernel", "Modules.Library", "Modules.Editing", "Modules.Export", Injection,
            "SkiaSharp", "MetadataExtractor", "Magick.NET-Q8-AnyCPU", "Magick.NET.Core",
        ],
        ["Platform.Common"] = ["SharedKernel", Injection],
        ["Platform.Windows"] = ["SharedKernel", Injection],
        ["Presentation"] = ["SharedKernel", .. _modules, Injection, "CommunityToolkit.Mvvm"],
    };

    public static TheoryData<string> Projects => [.. _allowed.Keys];

    [Theory]
    [MemberData(nameof(Projects))]
    public void project_only_references_what_the_table_allows(string project)
    {
        var forbidden = Load(project).GetReferencedAssemblies()
            .Select(reference => ShortName(reference.Name!))
            .Where(name => !IsFramework(name) && !_allowed[project].Contains(name));

        Assert.Empty(forbidden);
    }

    [Fact]
    public void every_project_has_a_rule()
    {
        var built = Directory.GetFiles(AppContext.BaseDirectory, Prefix + ".*.dll")
            .Select(path => ShortName(Path.GetFileNameWithoutExtension(path)))
            .Where(name => name != "Tests");

        Assert.Equal(_allowed.Keys.Order(), built.Order());
    }

    private static Assembly Load(string project) => Assembly.Load($"{Prefix}.{project}");

    private static string ShortName(string assembly) =>
        assembly.StartsWith(Prefix + ".", StringComparison.Ordinal) ? assembly[(Prefix.Length + 1)..] : assembly;

    // Assembly của chính .NET nằm cùng folder với System.Private.CoreLib.
    private static bool IsFramework(string name) =>
        File.Exists(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, name + ".dll"));
}
