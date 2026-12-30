using System.Text.Json.Nodes;
using Xunit;
using static RutaWave.Presentation.Tests.Localization.LocalizationFiles;

namespace RutaWave.Presentation.Tests.Localization;

// Port of the macOS AppTests/LocalizationCatalogTests.swift over the vendored catalog.
public sealed class LocalizationCatalogTests
{
    [Fact]
    public void CatalogLoads() => Assert.NotEmpty(Catalog());

    [Fact]
    public void EveryTranslatableKeyHasANonEmptyUkrainianValue() =>
        Assert.Empty(Catalog()
            .Where(p => (bool?)p.Value!["shouldTranslate"] != false && !HasTranslation(p.Value))
            .Select(p => p.Key));

    [Fact]
    public void SelectionBarAndRemoveKeysAreTranslated()
    {
        JsonObject catalog = Catalog();
        string[] keys = ["Play next (short)", "Queue", "Remove"];

        Assert.All(keys, key => Assert.True(catalog[key] is { } entry && HasTranslation(entry), $"Missing uk translation: {key}"));
    }

    [Fact]
    public void CountKeysHaveAllUkrainianPluralForms()
    {
        JsonObject catalog = Catalog();
        string[] plural =
        [
            "%lld selected", "Removed %lld songs", "Removed %lld from history", "Liked %lld songs", "Disliked %lld songs",
            "Titles can be up to %lld characters.", "%lld songs",
        ];
        string[] substituted = ["Liked %lld of %lld songs", "Disliked %lld of %lld songs"];

        Assert.All(plural, key => Assert.Equal(Forms.Order(), PluralForms(catalog[key]?["localizations"]?["uk"])));
        Assert.All(substituted, key => Assert.Equal(Forms.Order(), PluralForms(catalog[key]?["localizations"]?["uk"]?["substitutions"]?["total"])));
    }

    [Fact]
    public void TheSongCountHasEnglishSingularAndPlural()
    {
        JsonNode? plural = Catalog()["%lld songs"]?["localizations"]?["en"]?["variations"]?["plural"];

        Assert.Equal("%lld song", (string?)plural?["one"]?["stringUnit"]?["value"]);
        Assert.Equal("%lld songs", (string?)plural?["other"]?["stringUnit"]?["value"]);
    }

    [Fact]
    public void RetiredWordmarkKeysAreGone()
    {
        JsonObject catalog = Catalog();

        Assert.False(catalog.ContainsKey("RutaWave"));
        Assert.False(catalog.ContainsKey("RutaWave, go to Home"));
    }

    private static bool HasTranslation(JsonNode entry)
    {
        JsonNode? uk = entry["localizations"]?["uk"];
        if (HasValue(uk?["stringUnit"]))
        {
            return true;
        }

        return uk?["variations"] is JsonObject variations
            && variations.SelectMany(v => v.Value!.AsObject()).ToList() is { Count: > 0 } units
            && units.All(u => HasValue(u.Value?["stringUnit"]));
    }

    private static bool HasValue(JsonNode? unit) => !string.IsNullOrEmpty((string?)unit?["value"]);

    private static IEnumerable<string> PluralForms(JsonNode? container) =>
        (container?["variations"]?["plural"] as JsonObject)?.Select(p => p.Key).Order() ?? Enumerable.Empty<string>();
}
