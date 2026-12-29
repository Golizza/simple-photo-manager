using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace SimplePhotoManager.Tests.Architecture;

public class HardcodedTextTests
{
    private const string VietnameseLetters =
        "àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ";

    private static readonly HashSet<char> VietnameseSet = [.. VietnameseLetters];

    /// <summary>
    /// Finds the repository root by walking up from the test output folder.
    /// </summary>
    /// <returns>The folder that contains <c>src/SimplePhotoManager.Presentation</c>.</returns>
    /// <exception cref="InvalidOperationException">No parent folder contains the source folder.</exception>
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "SimplePhotoManager.Presentation")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    /// <summary>
    /// Tells whether the text has a letter that only Vietnamese uses.
    /// </summary>
    /// <param name="text">The text to check.</param>
    /// <returns><see langword="true"/> when a Vietnamese letter is found.</returns>
    private static bool HasVietnamese(string text) =>
        text.Any(c => VietnameseSet.Contains(char.ToLowerInvariant(c)));

    /// <summary>
    /// Lists the source files of a project, skipping build output and <c>Resources/Strings.cs</c>.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="project">The project folder name under <c>src</c>.</param>
    /// <param name="pattern">The file name pattern.</param>
    /// <returns>The matching file paths.</returns>
    private static IEnumerable<string> SourceFiles(string root, string project, string pattern)
    {
        var projectDir = Path.Combine(root, "src", project);
        return Directory.EnumerateFiles(projectDir, pattern, SearchOption.AllDirectories)
            .Where(f =>
            {
                var relative = Path.GetRelativePath(projectDir, f).Replace('\\', '/');
                return !relative.StartsWith("obj/") && !relative.StartsWith("bin/")
                    && relative != "Resources/Strings.cs";
            });
    }

    /// <summary>
    /// Returns every string literal of C# source with the line it starts on; comments are skipped.
    /// </summary>
    /// <param name="source">The C# source text.</param>
    /// <returns>The line and content of each literal.</returns>
    private static List<(int Line, string Text)> CsLiterals(string source)
    {
        var result = new List<(int, string)>();
        var line = 1;
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                while (i < source.Length && source[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/'))
                {
                    if (source[i] == '\n')
                    {
                        line++;
                    }

                    i++;
                }

                i += 2;
            }
            else if (c == '\'')
            {
                i++;
                while (i < source.Length && source[i] != '\'' && source[i] != '\n')
                {
                    i += source[i] == '\\' ? 2 : 1;
                }

                i++;
            }
            else if (c == '"')
            {
                var verbatim = false;
                for (var k = i - 1; k >= 0 && (source[k] == '$' || source[k] == '@'); k--)
                {
                    verbatim |= source[k] == '@';
                }

                var startLine = line;
                var text = new StringBuilder();
                if (i + 2 < source.Length && source[i + 1] == '"' && source[i + 2] == '"')
                {
                    var end = source.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
                    end = end < 0 ? source.Length : end;
                    text.Append(source, i + 3, end - i - 3);
                    line += source.Skip(i).Take(end - i).Count(ch => ch == '\n');
                    i = end + 3;
                }
                else
                {
                    i++;
                    while (i < source.Length)
                    {
                        var ch = source[i];
                        if (verbatim && ch == '"' && i + 1 < source.Length && source[i + 1] == '"')
                        {
                            text.Append('"');
                            i += 2;
                            continue;
                        }

                        if (ch == '"')
                        {
                            break;
                        }

                        if (!verbatim && ch == '\\' && i + 1 < source.Length)
                        {
                            text.Append(ch).Append(source[i + 1]);
                            i += 2;
                            continue;
                        }

                        if (ch == '\n')
                        {
                            line++;
                        }

                        text.Append(ch);
                        i++;
                    }

                    i++;
                }

                result.Add((startLine, text.ToString()));
            }
            else
            {
                i++;
            }
        }

        return result;
    }

    /// <summary>
    /// Returns every attribute value of XAML with the line it is on; comments are skipped.
    /// </summary>
    /// <param name="xaml">The XAML text.</param>
    /// <returns>The line and content of each attribute value.</returns>
    private static List<(int Line, string Text)> XamlValues(string xaml)
    {
        var withoutComments = Regex.Replace(
            xaml,
            "<!--.*?-->",
            m => new string(m.Value.Select(ch => ch == '\n' ? '\n' : ' ').ToArray()),
            RegexOptions.Singleline);
        var result = new List<(int, string)>();
        foreach (Match match in Regex.Matches(withoutComments, "=\\s*(?:\"([^\"]*)\"|'([^']*)')"))
        {
            var value = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            var line = 1 + withoutComments.Take(match.Index).Count(ch => ch == '\n');
            result.Add((line, value));
        }

        return result;
    }

    [Fact]
    public void test_TC_1_12_03_no_hardcoded_vietnamese_text()
    {
        var root = FindRepoRoot();
        var problems = new List<string>();

        foreach (var project in new[] { "SimplePhotoManager.Presentation", "SimplePhotoManager.App" })
        {
            foreach (var file in SourceFiles(root, project, "*.cs"))
            {
                foreach (var (line, text) in CsLiterals(File.ReadAllText(file)))
                {
                    if (HasVietnamese(text))
                    {
                        problems.Add($"{Path.GetRelativePath(root, file)}:{line}: \"{text}\"");
                    }
                }
            }
        }

        foreach (var file in SourceFiles(root, "SimplePhotoManager.App", "*.axaml"))
        {
            foreach (var (line, text) in XamlValues(File.ReadAllText(file)))
            {
                if (HasVietnamese(text))
                {
                    problems.Add($"{Path.GetRelativePath(root, file)}:{line}: \"{text}\"");
                }
            }
        }

        Assert.True(problems.Count == 0, "Hardcoded Vietnamese text:\n" + string.Join("\n", problems));
    }
}
