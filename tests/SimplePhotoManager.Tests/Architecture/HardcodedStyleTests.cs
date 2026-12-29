using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace SimplePhotoManager.Tests.Architecture;

public class HardcodedStyleTests
{
    private const string DialogSelector = "Border.dialog";

    private static readonly string[] ColorTokens =
    {
        "Brushes.", "new SolidColorBrush", "Color.Parse", "Color.FromRgb", "Color.FromArgb",
    };

    private static readonly Regex FontSizeNumber = new(@"FontSize\s*=\s*[0-9]", RegexOptions.Compiled);

    [Fact]
    public void test_TC_5_21_01_no_color_code_in_ui_sources()
    {
        var root = _RepositoryRoot();
        var found = _FindLines(root, line => ColorTokens.Any(t => line.Contains(t, StringComparison.Ordinal)));

        Assert.True(found.Count == 0, "Hard-coded colors in UI code: " + string.Join("; ", found));
    }

    [Fact]
    public void test_TC_5_21_02_no_numeric_font_size_in_ui_sources()
    {
        var root = _RepositoryRoot();
        var found = _FindLines(root, line => FontSizeNumber.IsMatch(line));

        Assert.True(found.Count == 0, "Numeric FontSize in UI code: " + string.Join("; ", found));
    }

    [Fact]
    public void test_TC_5_21_03_dialog_style_uses_theme_brushes()
    {
        var styles = _DialogStyles();
        Assert.True(styles.Count == 1, $"Expected exactly 1 style with selector {DialogSelector}, found {styles.Count}.");

        foreach (var property in new[] { "Background", "BorderBrush" })
        {
            var value = _SetterValue(styles[0], property);
            Assert.True(value is not null, $"The dialog style has no {property} setter.");
            Assert.True(
                value!.StartsWith("{DynamicResource Spm.", StringComparison.Ordinal)
                && value.EndsWith(".Brush}", StringComparison.Ordinal),
                $"{property} is '{value}', not a theme brush.");
        }
    }

    [Fact]
    public void test_TC_5_21_04_dialogs_use_dialog_class()
    {
        var path = Path.Combine(
            _RepositoryRoot(), "src", "SimplePhotoManager.App", "Composition", "AvaloniaDialogs.cs");
        var text = File.ReadAllText(path);
        var count = Regex.Matches(text, Regex.Escape("\"dialog\"")).Count;

        Assert.True(count >= 2, $"Expected \"dialog\" at least 2 times in AvaloniaDialogs.cs, found {count}.");
    }

    [Fact]
    public void test_TC_5_21_05_dialog_colors_exist_in_every_theme()
    {
        var styles = _DialogStyles();
        Assert.True(styles.Count == 1, $"Expected exactly 1 style with selector {DialogSelector}, found {styles.Count}.");

        var keys = new List<string>();
        foreach (var property in new[] { "Background", "BorderBrush" })
        {
            var value = _SetterValue(styles[0], property);
            Assert.True(value is not null, $"The dialog style has no {property} setter.");
            var match = Regex.Match(value!, @"^\{DynamicResource\s+(Spm\.[^\s}]+)\}$");
            Assert.True(match.Success, $"{property} is '{value}', not a DynamicResource key.");
            keys.Add(match.Groups[1].Value);
        }

        var themes = Path.Combine(_RepositoryRoot(), "src", "SimplePhotoManager.App", "Themes");
        var missing = new List<string>();
        foreach (var file in new[] { "StitchColors.axaml", "Windows11Colors.axaml" })
        {
            var document = XDocument.Load(Path.Combine(themes, file));
            foreach (var variant in new[] { "Light", "Dark" })
            {
                var dictionary = document.Descendants().FirstOrDefault(
                    e => e.Name.LocalName == "ResourceDictionary" && _KeyOf(e) == variant);
                foreach (var key in keys)
                {
                    var has = dictionary is not null
                              && dictionary.Elements().Any(e => _KeyOf(e) == key);
                    if (!has)
                    {
                        missing.Add($"{file}/{variant}: {key}");
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "Missing keys: " + string.Join("; ", missing));
    }

    /// <summary>
    /// Reads the <c>x:Key</c> attribute of an element.
    /// </summary>
    /// <param name="element">The element to read.</param>
    /// <returns>The key, or <see langword="null"/> when there is none.</returns>
    private static string? _KeyOf(XElement element) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value;

    /// <summary>
    /// Finds the styles of Controls.axaml whose selector is the dialog selector.
    /// </summary>
    /// <returns>The matching <c>Style</c> elements.</returns>
    private static List<XElement> _DialogStyles()
    {
        var path = Path.Combine(_RepositoryRoot(), "src", "SimplePhotoManager.App", "Themes", "Controls.axaml");
        return XDocument.Load(path).Descendants()
            .Where(e => e.Name.LocalName == "Style" && e.Attribute("Selector")?.Value == DialogSelector)
            .ToList();
    }

    /// <summary>
    /// Reads the value of a setter of a style.
    /// </summary>
    /// <param name="style">The <c>Style</c> element.</param>
    /// <param name="property">The property name of the setter.</param>
    /// <returns>The setter value, or <see langword="null"/> when there is no such setter.</returns>
    private static string? _SetterValue(XElement style, string property) =>
        style.Elements()
            .FirstOrDefault(e => e.Name.LocalName == "Setter" && e.Attribute("Property")?.Value == property)
            ?.Attribute("Value")?.Value;

    /// <summary>
    /// Scans the C# sources of the App and Presentation projects for lines that match a predicate.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="isBad">Tells whether a line is a violation.</param>
    /// <returns>The violations as <c>file:line</c> texts.</returns>
    private static List<string> _FindLines(string root, Func<string, bool> isBad)
    {
        var found = new List<string>();
        foreach (var project in new[] { "SimplePhotoManager.App", "SimplePhotoManager.Presentation" })
        {
            var dir = Path.Combine(root, "src", project);
            foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(dir, file);
                var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (parts.Any(p => p is "obj" or "bin"))
                {
                    continue;
                }

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (isBad(lines[i]))
                    {
                        found.Add($"{Path.GetRelativePath(root, file)}:{i + 1}");
                    }
                }
            }
        }

        return found;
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
