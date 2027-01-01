using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using RutaWave.Presentation.Localization;
using Xunit;
using static RutaWave.Presentation.Tests.Localization.LocalizationFiles;

namespace RutaWave.Presentation.Tests.Localization;

public sealed partial class GeneratedContentTests
{
    // Checks the text itself, without reusing generate.py: only placeholders and overrides may differ from the catalog.
    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("uk-UA", "uk")]
    public void EveryValueIsTheCatalogOrOverrideTextWithConvertedPlaceholders(string folder, string language)
    {
        JsonNode windows = Overrides();
        JsonObject overrides = windows["overrides"]!.AsObject();
        HashSet<string> unused = windows["unused"]!.AsArray().Select(n => (string)n!).ToHashSet(StringComparer.Ordinal);
        List<(string Key, string Form, string Value)> expected = [];

        foreach ((string key, JsonNode? entry) in Catalog().Where(p => !unused.Contains(p.Key)))
        {
            JsonNode? uk = entry!["localizations"]?["uk"];
            JsonNode? localization = entry["localizations"]?[language];
            if (uk?["variations"] is not null || uk?["substitutions"] is not null)
            {
                expected.AddRange(Forms.Select(form => (key, form, Convert(PluralText(key, localization, form)))));
            }
            else
            {
                string text = (string?)overrides[key]?[language] ?? (string?)localization?["stringUnit"]?["value"] ?? key;
                expected.Add((key, "", Convert(text)));
            }
        }

        expected.AddRange(windows["additions"]!.AsObject().Select(p => (p.Key, "", Convert((string)p.Value![language]!))));

        IEnumerable<(string, string, string)> actual = Resw(folder)
            .Select(e => (e.Comment, e.Name.Contains('.') ? e.Name[(e.Name.LastIndexOf('.') + 1)..] : "", e.Value));

        Assert.Equal(expected.Order(), actual.Order());
    }

    [Fact]
    public void StringKeysConstantsAreExactlyTheResourceNames()
    {
        FieldInfo[] fields = typeof(StringKeys).GetFields(BindingFlags.Public | BindingFlags.Static);

        Assert.All(fields, field => Assert.Equal(field.Name, field.GetRawConstantValue()));
        foreach (string language in Languages)
        {
            Assert.Equal(
                Resw(language).Select(e => e.Name.Split('.')[0]).Distinct().Order(StringComparer.Ordinal),
                fields.Select(f => f.Name).Order(StringComparer.Ordinal));
        }
    }

    private static string PluralText(string key, JsonNode? localization, string form)
    {
        JsonNode? total = localization?["substitutions"]?["total"];
        JsonNode? plural = total is null ? localization?["variations"]?["plural"] : total["variations"]!["plural"];
        if (plural is null)
        {
            return (string?)localization?["stringUnit"]?["value"] ?? key;
        }

        string text = (string)(plural[form] ?? plural["other"]!)["stringUnit"]!["value"]!;
        return total is null
            ? text
            : ((string)localization!["stringUnit"]!["value"]!)
                .Replace("%#@total@", text.Replace("%arg", $"%{(int)total["argNum"]!}$lld"));
    }

    private static string Convert(string apple)
    {
        int next = 0;
        return Specifier().Replace(apple, match =>
        {
            if (match.Value == "%%")
            {
                return "%";
            }

            int index = match.Groups[1].Success ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) - 1 : next++;
            return match.Groups[2].Value == "lld" ? $"{{{index}:N0}}" : $"{{{index}}}";
        });
    }

    [GeneratedRegex(@"%(?:(\d+)\$)?(lld|@)|%%")]
    private static partial Regex Specifier();
}
