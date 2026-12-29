using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using SimplePhotoManager.Presentation;
using Xunit;

namespace SimplePhotoManager.Tests.Presentation;

public class StringsTests
{
    private const string ResourceName = "SimplePhotoManager.Presentation.Resources.Strings";

    /// <summary>
    /// Gets every public static <see cref="string"/> property of <see cref="Strings"/>.
    /// </summary>
    /// <returns>The properties found by reflection.</returns>
    private static PropertyInfo[] StringProperties() =>
        typeof(Strings)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(string))
            .ToArray();

    [Fact]
    public void test_TC_1_12_01_every_property_has_a_key_in_resx()
    {
        var manager = new ResourceManager(ResourceName, typeof(Strings).Assembly);
        var vi = CultureInfo.GetCultureInfo("vi");
        var properties = StringProperties();

        foreach (var property in properties)
        {
            var value = manager.GetString(property.Name, vi);
            Assert.False(string.IsNullOrEmpty(value), $"Key '{property.Name}' is missing or empty in Strings.resx.");
        }

        Assert.True(properties.Length >= 100, $"Strings has only {properties.Length} properties.");
    }

    [Fact]
    public void test_TC_5_10_01_every_string_has_an_english_version()
    {
        var manager = new ResourceManager(ResourceName, typeof(Strings).Assembly);
        var en = CultureInfo.GetCultureInfo("en");
        var vi = CultureInfo.GetCultureInfo("vi");

        var missing = new List<string>();
        foreach (var property in StringProperties())
        {
            var english = manager.GetString(property.Name, en);
            _ = manager.GetString(property.Name, vi);
            if (string.IsNullOrEmpty(english))
            {
                missing.Add(property.Name);
            }
        }

        Assert.True(missing.Count == 0, $"Keys missing in the English resources: {string.Join(", ", missing)}.");
    }

    [Fact]
    public void test_TC_5_10_02_placeholders_match_between_languages()
    {
        var manager = new ResourceManager(ResourceName, typeof(Strings).Assembly);
        var en = CultureInfo.GetCultureInfo("en");
        var vi = CultureInfo.GetCultureInfo("vi");

        var wrong = new List<string>();
        foreach (var property in StringProperties())
        {
            var viSet = _Placeholders(manager.GetString(property.Name, vi));
            var enSet = _Placeholders(manager.GetString(property.Name, en));
            if (!viSet.SetEquals(enSet))
            {
                wrong.Add($"{property.Name} (vi: {string.Join(",", viSet)}; en: {string.Join(",", enSet)})");
            }
        }

        Assert.True(wrong.Count == 0, $"Placeholders differ: {string.Join("; ", wrong)}.");
    }

    /// <summary>
    /// Finds the number of every <c>{n}</c> placeholder in a sentence.
    /// </summary>
    /// <param name="text">The sentence, or <see langword="null"/>.</param>
    /// <returns>The set of placeholder numbers.</returns>
    private static HashSet<string> _Placeholders(string? text) =>
        Regex.Matches(text ?? string.Empty, @"\{(\d+)(?:[,:][^}]*)?\}")
            .Select(m => m.Groups[1].Value)
            .ToHashSet();

    /// <summary>
    /// Superseded by TC-5.10-03: a language without a translation (fr-FR) still shows Vietnamese.
    /// </summary>
    [Fact]
    public void test_TC_1_12_02_replaced_by_5_10_03_unknown_language_is_vietnamese()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            var french = Strings.Settings_Title;

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("vi");
            Assert.Equal(Strings.Settings_Title, french);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void test_TC_5_10_03_unknown_language_falls_back_to_vietnamese()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            var properties = StringProperties();

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            var french = properties.ToDictionary(p => p.Name, p => (string?)p.GetValue(null));

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("vi");
            foreach (var property in properties)
            {
                var vietnamese = (string?)property.GetValue(null);
                Assert.True(
                    french[property.Name] == vietnamese,
                    $"Property '{property.Name}' differs: fr-FR '{french[property.Name]}' vs vi '{vietnamese}'.");
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void test_TC_5_10_04_english_windows_shows_english()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Strings.ResolveCulture("auto", CultureInfo.GetCultureInfo("en-US"));

            Assert.Equal("Settings", Strings.Settings_Title);
            Assert.Equal("Every photo on the card has been copied and verified", Strings.Import_Verified);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void test_TC_5_10_05_choosing_english_shows_english()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Strings.ResolveCulture("en", CultureInfo.GetCultureInfo("vi-VN"));

            Assert.Equal("Delete", Strings.Viewing_Delete);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void test_TC_5_10_06_language_names_are_written_in_their_own_language()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var code in new[] { "vi", "en" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);

                Assert.Equal("Tiếng Việt", Strings.Settings_LanguageVi);
                Assert.Equal("English", Strings.Settings_LanguageEn);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void test_TC_1_12_04_auto_follows_windows()
    {
        var installed = CultureInfo.GetCultureInfo("en-US");

        Assert.Equal("en-US", Strings.ResolveCulture("auto", installed).Name);
        Assert.Equal("en-US", Strings.ResolveCulture("", installed).Name);
    }

    [Fact]
    public void test_TC_1_12_05_other_code_is_used()
    {
        var culture = Strings.ResolveCulture("vi", CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("vi", culture.Name);
    }

    [Fact]
    public void test_TC_1_12_06_wrong_code_acts_like_auto()
    {
        var installed = CultureInfo.GetCultureInfo("en-US");

        Assert.Equal("en-US", Strings.ResolveCulture("zz-ZZ", installed).Name);
        Assert.Equal("en-US", Strings.ResolveCulture("không phải mã", installed).Name);
    }
}
