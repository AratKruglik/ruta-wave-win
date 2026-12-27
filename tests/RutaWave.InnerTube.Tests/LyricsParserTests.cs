using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.Lyrics;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class LyricsParserTests
{
    [Fact]
    public void TextKeepsBlankLinesAndUsesNewlinesOnly()
    {
        Lyrics? lyrics = LyricsParser.Parse(Fixture.Json("lyrics"));
        Assert.NotNull(lyrics);
        Assert.Equal("Placeholder line 1\nPlaceholder line 2\n\nPlaceholder line 3", lyrics.Text);
        Assert.DoesNotContain("\r", lyrics.Text, StringComparison.Ordinal);
        Assert.Equal("Source: LyricFind", lyrics.Source);
    }

    [Fact]
    public void NoLyricsIsNil()
    {
        Assert.Null(LyricsParser.Parse(Fixture.Json("lyrics-none")));
    }

    [Fact]
    public void UnknownRootIsUnexpected()
    {
        JsonNode root = new JsonObject { ["contents"] = new JsonObject() };
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => LyricsParser.Parse(root));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void RelatedParsesThroughBrowsePage()
    {
        BrowsePage page = BrowseParser.Parse(Fixture.Json("related"));
        Assert.Equal(3, page.Shelves.Items.Count);
        Assert.Equal("You might also like", page.Shelves.Items[0].Title);
        Assert.Equal(ShelfLayout.Rows, page.Shelves.Items[0].Layout);
        Assert.Equal("About the artist", page.About?.Title);
        Assert.Contains("Radiohead are an English rock band", page.About?.Text ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("CC-BY-SA", page.About?.Text ?? string.Empty, StringComparison.Ordinal);
    }
}
