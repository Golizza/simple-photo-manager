using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.SharedKernel;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

public class FontScaleTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void test_TC_5_13_01_font_tokens()
    {
        var document = XDocument.Load(_AppFile("Themes", "Tokens.axaml"));
        var expected = new Dictionary<string, double>
        {
            ["Spm.FontSize.Caption"] = 12,
            ["Spm.FontSize.Body"] = 14,
            ["Spm.FontSize.Subtitle"] = 20,
            ["Spm.LineHeight.Caption"] = 16,
            ["Spm.LineHeight.Body"] = 20,
            ["Spm.LineHeight.Subtitle"] = 28,
        };

        foreach (var (key, value) in expected)
        {
            var element = document.Descendants().FirstOrDefault(e => e.Attribute(Xaml + "Key")?.Value == key);
            Assert.True(element is not null, $"Token {key} is missing.");
            Assert.Equal("Double", element!.Name.LocalName);
            Assert.Equal(value, double.Parse(element.Value.Trim(), CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void test_TC_5_13_02_no_literal_font_sizes()
    {
        var document = XDocument.Load(_AppFile("Themes", "Controls.axaml"));
        var wrong = new List<string>();

        foreach (var setter in document.Descendants().Where(e => e.Name.LocalName == "Setter"))
        {
            var property = setter.Attribute("Property")?.Value;
            if (property is not ("FontSize" or "LineHeight"))
            {
                continue;
            }

            var selector = setter.Parent?.Attribute("Selector")?.Value ?? string.Empty;
            if (selector.Contains("SymbolIcon.size-", StringComparison.Ordinal))
            {
                continue;
            }

            var value = setter.Attribute("Value")?.Value ?? string.Empty;
            var prefix = "{DynamicResource Spm." + property + ".";
            if (!value.StartsWith(prefix, StringComparison.Ordinal))
            {
                wrong.Add($"{selector} / {property} = {value}");
            }
        }

        Assert.True(wrong.Count == 0, "Setters with a literal size: " + string.Join("; ", wrong));
    }

    [Fact]
    public void test_TC_5_13_03_text_classes_use_right_step()
    {
        var document = XDocument.Load(_AppFile("Themes", "Controls.axaml"));
        var expected = new Dictionary<string, string>
        {
            ["body-md"] = "Body",
            ["title-sm"] = "Body",
            ["label-md"] = "Body",
            ["mono-sm"] = "Body",
            ["body-sm"] = "Caption",
            ["label-sm"] = "Caption",
            ["headline-md"] = "Subtitle",
        };

        foreach (var (name, step) in expected)
        {
            var style = document.Descendants().FirstOrDefault(
                e => e.Name.LocalName == "Style" && e.Attribute("Selector")?.Value == "TextBlock." + name);
            Assert.True(style is not null, $"Style TextBlock.{name} is missing.");

            var setter = style!.Elements().FirstOrDefault(e => e.Attribute("Property")?.Value == "FontSize");
            Assert.True(setter is not null, $"TextBlock.{name} has no FontSize setter.");
            Assert.Equal("{DynamicResource Spm.FontSize." + step + "}", setter!.Attribute("Value")?.Value);
        }
    }

    [Fact]
    public void test_TC_5_13_04_no_text_size_means_factor_one()
    {
        var provider = new ServiceCollection().AddCommonPlatform().BuildServiceProvider();

        var scale = provider.GetRequiredService<ISystemTextScale>();

        Assert.Equal(1.0, scale.Factor);
    }

    [Fact]
    public void test_TC_5_13_05_no_fixed_bar_height()
    {
        var documents = new[]
        {
            XDocument.Load(_AppFile("MainWindow.axaml")),
            XDocument.Load(_AppFile("Themes", "Controls.axaml")),
        };
        var fixedHeights = new List<string>();
        var hasMinHeight = false;

        foreach (var document in documents)
        {
            foreach (var element in document.Descendants())
            {
                if (_IsNumber(element.Attribute("Height")?.Value, 48))
                {
                    fixedHeights.Add(element.Name.LocalName + " Height=\"48\"");
                }

                if (_IsNumber(element.Attribute("MinHeight")?.Value, 48))
                {
                    hasMinHeight = true;
                }

                if (element.Name.LocalName == "Setter" && _IsNumber(element.Attribute("Value")?.Value, 48))
                {
                    var property = element.Attribute("Property")?.Value;
                    if (property == "Height")
                    {
                        fixedHeights.Add("Setter Height 48");
                    }
                    else if (property == "MinHeight")
                    {
                        hasMinHeight = true;
                    }
                }
            }
        }

        Assert.True(fixedHeights.Count == 0, "Fixed 48 px heights: " + string.Join("; ", fixedHeights));
        Assert.True(hasMinHeight, "No MinHeight of 48 found for the top bar.");
    }

    /// <summary>
    /// Tells whether an attribute text is the number <paramref name="number"/>.
    /// </summary>
    /// <param name="text">The attribute text, or <see langword="null"/> when the attribute is absent.</param>
    /// <param name="number">The number to compare with.</param>
    /// <returns><see langword="true"/> when the text parses to <paramref name="number"/>.</returns>
    private static bool _IsNumber(string? text, double number) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value == number;

    /// <summary>
    /// Builds the path of a file of the App project, found from the repository root.
    /// </summary>
    /// <param name="parts">The folders and file name below <c>src/SimplePhotoManager.App</c>.</param>
    /// <returns>The full path of the file.</returns>
    /// <exception cref="InvalidOperationException">No parent folder contains the source folder.</exception>
    private static string _AppFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var app = Path.Combine(dir.FullName, "src", "SimplePhotoManager.App");
            if (Directory.Exists(app))
            {
                return Path.Combine(new[] { app }.Concat(parts).ToArray());
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
