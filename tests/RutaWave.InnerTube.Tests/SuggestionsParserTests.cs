using System.Text;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class SuggestionsParserTests
{
    [Fact]
    public void GuestSuggestionsHaveTextsThenEntities()
    {
        SearchSuggestions suggestions = SuggestionsParser.Parse(Fixture.Json("suggestions"));
        Assert.Equal(new RutaWave.Music.SharedKernel.EquatableList<string>(["radiohead", "radioactive", "radio"]), suggestions.Queries);
        Assert.Empty(suggestions.History);
        Assert.Equal(3, suggestions.Items.Count);
        Artist artist = Assert.IsType<MusicItem.ArtistItem>(suggestions.Items[0]).Value;
        Track song = Assert.IsType<MusicItem.TrackItem>(suggestions.Items[1]).Value;
        Assert.Equal("Radiohead", artist.Name);
        Assert.Equal("Radioactive", song.Title);
        Assert.Equal(["Imagine Dragons"], song.Artists.Select(a => a.Name));
    }

    [Fact]
    public void HistoryEntriesCarryTheirFeedbackToken()
    {
        SearchSuggestions suggestions = SuggestionsParser.Parse(Fixture.Json("suggestions-history"));
        Assert.Equal(
            new RutaWave.Music.SharedKernel.EquatableList<SearchHistoryEntry>(
            [
                new SearchHistoryEntry("placeholder query 1", "PLACEHOLDER_FEEDBACK_1"),
                new SearchHistoryEntry("placeholder query 2", "PLACEHOLDER_FEEDBACK_2"),
            ]),
            suggestions.History);
        Assert.Empty(suggestions.Queries);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"contents":[]}""")]
    [InlineData("""{"contents":[{"unknownRenderer":{}}]}""")]
    public void EmptyOrUnknownResponseGivesEmptySuggestions(string raw)
    {
        var json = InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(raw));
        Assert.Equal(new SearchSuggestions(), SuggestionsParser.Parse(json));
    }

    [Fact]
    public void HistoryWithoutTokenIsDropped()
    {
        const string raw = """{"contents":[{"searchSuggestionsSectionRenderer":{"contents":[{"historySuggestionRenderer":{"navigationEndpoint":{"searchEndpoint":{"query":"q"}}}}]}}]}""";
        var json = InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(raw));
        Assert.Empty(SuggestionsParser.Parse(json).History);
    }
}
