using System.Text;
using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class PlaylistParserTests
{
    [Fact]
    public void TwoColumnPlaylistHasHeaderOwnerTracksAndBothTokens()
    {
        PlaylistPage page = PlaylistParser.Parse(Fixture.Json("playlist"));
        Assert.Equal("Classic Rock's Greatest Hits", page.Header.Title);
        Assert.Equal("Playlist • 2026", page.Header.Subtitle);
        Assert.Equal("117 songs • 7+ hours", page.Header.SecondSubtitle);
        Assert.Equal(new EquatableList<ItemRef>([new ItemRef("YouTube Music", null)]), page.Header.Artists);
        Assert.Equal(["Every Breath You Take Video", "Dream On", "Thunderstruck"], page.Tracks.Items.Select(t => t.Title));
        Assert.Equal([true, false, true], page.Tracks.Items.Select(t => t.IsVideo));
        Assert.Equal(TimeSpan.FromSeconds(268), page.Tracks.Items[1].Duration);
        Assert.Equal(["Aerosmith"], page.Tracks.Items[1].Artists.Select(a => a.Name));
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", page.Tracks.Continuation);
        Assert.Equal("PLACEHOLDER_CONTINUATION_2", page.SectionsContinuation);
    }

    [Fact]
    public void PlaylistRowsCarryTheirSetVideoId()
    {
        PlaylistPage own = PlaylistParser.Parse(Fixture.Json("playlist-own"));
        Assert.Equal(["289F4A46DF0A30D2", "56B44F6D10557CC6"], own.Tracks.Items.Select(t => t.PlaylistSetVideoId));
        Page<Track> next = PlaylistParser.ParsePlaylistContinuation(Fixture.Json("playlist-continuation"));
        Assert.Equal(["780605BC69C6C250", "4949B9D0837AA5B0", "BC50DB7391B7A3A4"], next.Items.Select(t => t.PlaylistSetVideoId));
    }

    [Fact]
    public void OwnershipComesFromTheEditableHeader()
    {
        Assert.False(PlaylistParser.Parse(Fixture.Json("playlist")).IsOwned);
        Assert.True(PlaylistParser.Parse(Fixture.Json("playlist-own")).IsOwned);
    }

    [Fact]
    public void PrivacyComesFromTheEditHeaderAndIsNullWhenAbsent()
    {
        Assert.Null(PlaylistParser.Parse(Fixture.Json("playlist-own")).Privacy);
        string raw = Encoding.UTF8.GetString(Fixture.Data("playlist-own"));
        const string marker = "\"musicEditablePlaylistDetailHeaderRenderer\": {";
        Assert.Contains(marker, raw, StringComparison.Ordinal);
        string patched = raw.Replace(
            marker,
            marker + "\"editHeader\": {\"musicPlaylistEditHeaderRenderer\": {\"privacy\": \"UNLISTED\"}},",
            StringComparison.Ordinal);
        PlaylistPage page = PlaylistParser.Parse(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(patched)));
        Assert.Equal(PlaylistPrivacy.Unlisted, page.Privacy);
    }

    [Fact]
    public void SavedStateIsTheBookmarkToggle()
    {
        Assert.False(PlaylistParser.Parse(Fixture.Json("playlist")).Header.IsSaved);
        string text = Encoding.UTF8.GetString(Fixture.Data("playlist"));
        int bookmark = text.IndexOf("BOOKMARK_BORDER", StringComparison.Ordinal);
        Assert.True(bookmark >= 0);
        int toggle = text.IndexOf("\"isToggled\": false", bookmark, StringComparison.Ordinal);
        Assert.True(toggle >= 0);
        string saved = string.Concat(
            text.AsSpan(0, toggle),
            "\"isToggled\": true",
            text.AsSpan(toggle + "\"isToggled\": false".Length));
        Assert.True(PlaylistParser.Parse(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(saved))).Header.IsSaved);
    }

    [Fact]
    public void GreyedOutRowsAreMarkedUnavailable()
    {
        Assert.All(PlaylistParser.Parse(Fixture.Json("playlist")).Tracks.Items, t => Assert.True(t.IsAvailable));
        string text = Encoding.UTF8.GetString(Fixture.Data("playlist"));
        const string row = "\"musicResponsiveListItemRenderer\": {";
        int idx = text.IndexOf(row, StringComparison.Ordinal);
        Assert.True(idx >= 0);
        string patched = string.Concat(
            text.AsSpan(0, idx),
            "\"musicResponsiveListItemRenderer\": {\"musicItemRendererDisplayPolicy\":\"MUSIC_ITEM_RENDERER_DISPLAY_POLICY_GREY_OUT\",",
            text.AsSpan(idx + row.Length));
        var items = PlaylistParser.Parse(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(patched))).Tracks.Items;
        Assert.False(items[0].IsAvailable);
        Assert.All(items.Skip(1), t => Assert.True(t.IsAvailable));
    }

    [Fact]
    public void RowsCarryTheCollectionPlaylistId()
    {
        PlaylistPage page = PlaylistParser.Parse(Fixture.Json("playlist"));
        PlaylistId expected = PlaylistId.Create("RDCLAK5uy_nZiG9ehz_MQoWQxY5yElsLHCcG0tv9PRg");
        Assert.All(page.Tracks.Items, t => Assert.Equal(expected, t.PlaylistId));
    }

    [Fact]
    public void SingleColumnTopSongsIsAPlaylist()
    {
        PlaylistPage page = PlaylistParser.Parse(Fixture.Json("playlist-top-songs"));
        Assert.Equal("Top songs", page.Header.Title);
        Assert.Equal(3, page.Tracks.Items.Count);
        Assert.NotNull(page.Tracks.Continuation);
        Assert.Null(page.SectionsContinuation);
    }

    [Fact]
    public void LastPageHasNoContinuation()
    {
        Page<Track> page = PlaylistParser.ParsePlaylistContinuation(Fixture.Json("playlist-continuation"));
        Assert.Equal(3, page.Items.Count);
        Assert.Null(page.Continuation);
    }

    [Fact]
    public void OwnPlaylistHeaderIsUnwrappedAndOwnerHasNoLink()
    {
        PlaylistPage page = PlaylistParser.Parse(Fixture.Json("playlist-own"));
        Assert.Equal("Placeholder own playlist", page.Header.Title);
        Assert.Equal(new EquatableList<ItemRef>([new ItemRef("Placeholder Owner", null)]), page.Header.Artists);
        Assert.Equal(2, page.Tracks.Items.Count);
        Assert.Null(page.Tracks.Continuation);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", page.SectionsContinuation);
    }

    [Fact]
    public void SuggestionsParseThroughBrowsePage()
    {
        BrowsePage page = BrowseParser.Parse(Fixture.Json("playlist-suggestions"));
        Assert.Equal(["Suggestions"], page.Shelves.Items.Select(s => s.Title));
        Assert.Equal(ShelfLayout.List, page.Shelves.Items[0].Layout);
        Assert.Equal(2, page.Shelves.Items[0].Items.Count);
    }

    [Fact]
    public void LikedMusicIsATwoColumnPlaylist()
    {
        PlaylistPage page = PlaylistParser.Parse(Fixture.Json("liked-music"));
        Assert.Equal("Liked music", page.Header.Title);
        Assert.Equal(2, page.Tracks.Items.Count);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", page.Tracks.Continuation);
        Assert.Equal([Rating.Like, Rating.Like], page.Tracks.Items.Select(t => t.Rating));
    }

    [Fact]
    public void OwnPlaylistRowsCarryTheirLikeStatus()
    {
        PlaylistPage page = PlaylistParser.Parse(Fixture.Json("playlist-own"));
        Assert.Equal([Rating.Dislike, null], page.Tracks.Items.Select(t => t.Rating));
    }

    [Fact]
    public void MissingPlaylistIsNotAvailable()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => PlaylistParser.Parse(Fixture.Json("playlist-missing")));
        Assert.Equal(InnerTubeErrorKind.NotAvailable, ex.Kind);
    }

    [Fact]
    public void ContentsWithoutAKnownRootIsUnexpected()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => PlaylistParser.Parse(JsonNode.Parse("""{"contents":{}}""")!));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void ContinuationWithoutTheAppendActionIsNotNotAvailable()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => PlaylistParser.ParsePlaylistContinuation(JsonNode.Parse("{}")!));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void GuestLikedMusicIsUnexpected()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => PlaylistParser.Parse(Fixture.Json("liked-music-guest")));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void PlaylistWithoutAShelfIsAnEmptyPage()
    {
        string own = Encoding.UTF8.GetString(Fixture.Data("playlist-own"))
            .Replace("musicPlaylistShelfRenderer", "someFutureRenderer", StringComparison.Ordinal);
        PlaylistPage page = PlaylistParser.Parse(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(own)));
        Assert.Empty(page.Tracks.Items);
    }
}
