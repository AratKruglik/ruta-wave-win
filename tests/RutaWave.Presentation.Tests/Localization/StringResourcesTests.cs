using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;
using static RutaWave.Presentation.Tests.Localization.LocalizationFiles;

namespace RutaWave.Presentation.Tests.Localization;

public sealed partial class StringResourcesTests
{
    // AC1.5 on the generated files.
    [Fact]
    public void NamesAreUniqueIgnoringCaseAndNeverAlsoAPluralPrefix()
    {
        foreach (string language in Languages)
        {
            List<string> names = Resw(language).Select(e => e.Name).ToList();

            Assert.Empty(names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key));
            Assert.Empty(names.Where(n => n.Contains('.')).Select(BaseName).Intersect(names, StringComparer.OrdinalIgnoreCase));
        }
    }

    // AC2.1
    [Fact]
    public void BothLanguagesHaveTheSameNamesAndNoEmptyValue()
    {
        List<ReswEntry> english = Resw("en-US");
        List<ReswEntry> ukrainian = Resw("uk-UA");

        Assert.Equal(english.Select(e => e.Name).Order(), ukrainian.Select(e => e.Name).Order());
        Assert.DoesNotContain(english.Concat(ukrainian), e => string.IsNullOrWhiteSpace(e.Value));
    }

    // AC2.2
    [Fact]
    public void EveryCatalogKeyIsShippedOrListedAsUnused()
    {
        List<string> unused = Overrides()["unused"]!.AsArray().Select(n => (string)n!).ToList();
        Assert.Equal(16, unused.Count);

        foreach (string language in Languages)
        {
            List<ReswEntry> entries = Resw(language);
            HashSet<string> shipped = entries.Select(e => e.Comment).ToHashSet(StringComparer.Ordinal);

            Assert.DoesNotContain(Catalog().Select(p => p.Key), k => !shipped.Contains(k) && !unused.Contains(k));
            Assert.DoesNotContain(unused, shipped.Contains);
            Assert.Equal(446, entries.Count);
        }
    }

    // AC2.3
    [Fact]
    public void PlaceholdersMatchAcrossLanguagesAndForms()
    {
        List<ReswEntry> all = Languages.SelectMany(Resw).ToList();

        Assert.DoesNotContain(all, e => AppleSpecifier().IsMatch(e.Value));

        IEnumerable<string> mismatched = all
            .GroupBy(e => BaseName(e.Name))
            .Where(g => g.Select(e => string.Join(",", Placeholder().Matches(e.Value).Select(m => m.Groups[1].Value).Distinct().Order())).Distinct().Count() > 1)
            .Select(g => g.Key);
        Assert.Empty(mismatched);

        Assert.Contains(all, e => e.Comment == "%@ of %@" && e.Value == "{0} of {1}");
    }

    // AC3.4
    [Fact]
    public void EveryPluralKeyHasFourFormsAndNoBaseResource()
    {
        List<string> plural = Catalog().Where(p => IsPlural(p.Value!)).Select(p => p.Key).ToList();
        Assert.Equal(18, plural.Count);

        foreach (string language in Languages)
        {
            ILookup<string, string> byKey = Resw(language).ToLookup(e => e.Comment, e => e.Name);
            Assert.All(plural, key =>
            {
                List<string> names = byKey[key].ToList();
                Assert.NotEmpty(names);
                string baseName = BaseName(names[0]);
                Assert.Equal(Forms.Select(f => $"{baseName}.{f}").Order(), names.Order());
            });
        }
    }

    // AC4.1: only values are checked, because comments carry the macOS catalog keys.
    [Theory]
    [InlineData("menu[ -]bar")]
    [InlineData(@"\bDock\b")]
    [InlineData("login items?")]
    [InlineData("System Settings")]
    [InlineData("[⌘⌥⌃⇧]")]
    [InlineData(@"\bряд(ок|к\w+|ці) меню")]
    [InlineData(@"об['’ʼ]єкт\w* входу")]
    [InlineData(@"Системн\w+ параметр")]
    public void NoValueUsesAMacOnlyWord(string pattern)
    {
        List<ReswEntry> all = Languages.SelectMany(Resw).ToList();
        Assert.NotEmpty(all);

        Assert.DoesNotContain(all, e => Regex.IsMatch(e.Value, pattern, RegexOptions.IgnoreCase));
    }

    // AC4.2
    [Theory]
    [InlineData("en-US", "Exit RutaWave")]
    [InlineData("uk-UA", "Вийти з RutaWave")]
    public void TheQuitItemSaysExit(string language, string expected) =>
        Assert.Equal(expected, Assert.Single(Resw(language), e => e.Comment == "Quit RutaWave").Value);

    // AC4.3
    [Theory]
    [InlineData("en-US", "Keep running in the notification area when the window is closed")]
    [InlineData("uk-UA", "Працювати в області сповіщень, коли вікно закрито")]
    public void TheNotificationAreaAdditionIsShipped(string language, string expected)
    {
        Assert.Contains("Keep running in the notification area when the window is closed", Strings(Overrides()["additions"]));

        Assert.Single(Resw(language), e => e.Value == expected);
    }

    private static string BaseName(string name)
    {
        int dot = name.LastIndexOf('.');
        return dot < 0 ? name : name[..dot];
    }

    private static bool IsPlural(JsonNode entry) =>
        entry["localizations"]?["uk"] is { } uk && (uk["variations"] is not null || uk["substitutions"] is not null);

    private static IEnumerable<string> Strings(JsonNode? node) => node switch
    {
        JsonObject obj => obj.SelectMany(p => Strings(p.Value)),
        JsonArray array => array.SelectMany(Strings),
        null => [],
        _ => [node.ToString()],
    };

    [GeneratedRegex(@"%@|%lld|%\d+\$|%%|%arg|%#@")]
    private static partial Regex AppleSpecifier();

    [GeneratedRegex(@"\{(\d+)(?::[^}]*)?\}")]
    private static partial Regex Placeholder();
}
