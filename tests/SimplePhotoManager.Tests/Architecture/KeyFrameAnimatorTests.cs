using System.Xml.Linq;
using Xunit;

namespace SimplePhotoManager.Tests.Architecture;

public class KeyFrameAnimatorTests
{
    private const string GroupSelector = "Expander.adjust-group";

    private static readonly HashSet<string> AllowedProperties = new(StringComparer.Ordinal)
    {
        "Opacity", "Width", "Height", "FontSize", "Margin", "Padding", "Background", "Foreground", "BorderBrush",
    };

    [Fact]
    public void test_TC_3_12_01_keyframes_use_animatable_properties()
    {
        var root = _RepositoryRoot();
        var wrong = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.axaml", SearchOption.AllDirectories))
        {
            var document = XDocument.Load(file);
            foreach (var setter in document.Descendants().Where(e => e.Name.LocalName == "Setter"))
            {
                if (setter.Parent?.Name.LocalName != "KeyFrame")
                {
                    continue;
                }

                var property = setter.Attribute("Property")?.Value ?? string.Empty;
                if (!AllowedProperties.Contains(property))
                {
                    wrong.Add($"{Path.GetRelativePath(root, file)}: {property}");
                }
            }
        }

        Assert.True(wrong.Count == 0, "KeyFrame setters on properties without an animator: " + string.Join("; ", wrong));
    }

    [Fact]
    public void test_TC_3_12_02_expanded_group_fades_in()
    {
        var style = _FindStyle(GroupSelector + ":expanded");

        var animations = style.Elements().FirstOrDefault(e => e.Name.LocalName == "Style.Animations");
        Assert.True(animations is not null, "The expanded style has no Style.Animations.");

        var animation = animations!.Elements().FirstOrDefault(
            e => e.Name.LocalName == "Animation" && e.Attribute("Duration")?.Value == "0:0:0.2");
        Assert.True(animation is not null, "No Animation with Duration 0:0:0.2.");

        var from = _OpacityAt(animation!, "0%");
        var to = _OpacityAt(animation!, "100%");
        Assert.Equal("0", from);
        Assert.Equal("1", to);
    }

    [Fact]
    public void test_TC_3_12_03_collapsed_group_hides()
    {
        var style = _FindStyle(GroupSelector + ":not(:expanded)");

        var setter = style.Elements().FirstOrDefault(
            e => e.Name.LocalName == "Setter" && e.Attribute("Property")?.Value == "IsVisible");
        Assert.True(setter is not null, "The collapsed style has no IsVisible setter.");
        Assert.Equal("False", setter!.Attribute("Value")?.Value);
        Assert.DoesNotContain(style.Elements(), e => e.Name.LocalName == "Style.Animations");
    }

    /// <summary>
    /// Reads the Opacity value of the key frame at a cue of an animation.
    /// </summary>
    /// <param name="animation">The <c>Animation</c> element.</param>
    /// <param name="cue">The cue of the key frame, such as <c>0%</c>.</param>
    /// <returns>The Opacity value text, or <see langword="null"/> when there is none.</returns>
    private static string? _OpacityAt(XElement animation, string cue) =>
        animation.Elements()
            .Where(e => e.Name.LocalName == "KeyFrame" && e.Attribute("Cue")?.Value == cue)
            .SelectMany(e => e.Elements())
            .FirstOrDefault(e => e.Name.LocalName == "Setter" && e.Attribute("Property")?.Value == "Opacity")
            ?.Attribute("Value")?.Value;

    /// <summary>
    /// Finds the style of Controls.axaml whose selector contains a text.
    /// </summary>
    /// <param name="selectorPart">The text the selector must contain.</param>
    /// <returns>The <c>Style</c> element.</returns>
    private static XElement _FindStyle(string selectorPart)
    {
        var path = Path.Combine(_RepositoryRoot(), "src", "SimplePhotoManager.App", "Themes", "Controls.axaml");
        var document = XDocument.Load(path);
        var style = document.Descendants().FirstOrDefault(
            e => e.Name.LocalName == "Style"
                 && (e.Attribute("Selector")?.Value.Contains(selectorPart, StringComparison.Ordinal) ?? false));
        Assert.True(style is not null, $"No style with a selector containing {selectorPart}.");
        return style!;
    }

    /// <summary>
    /// Finds the repository root by walking up from the test folder.
    /// </summary>
    /// <returns>The full path of the repository root.</returns>
    /// <exception cref="InvalidOperationException">No parent folder contains the source folder.</exception>
    private static string _RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "SimplePhotoManager.App")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
