using System.Text;
using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class EntityClientTests
{
    private static readonly Credentials TestCredentials = new(
        new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test-sapisid", ".youtube.com", "/", null)]));

    private static JsonNode Body(CapturedRequest request)
    {
        Assert.NotNull(request.Body);
        return JsonNode.Parse(request.Body)!;
    }

    [Fact]
    public async Task AlbumSendsBrowseIdAndParams()
    {
        Script script = new([Step.Fixture("album")]);
        AlbumPage album = await script.CreateClient().AlbumAsync(new BrowseTarget("MPREb_x", "p"), TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("/youtubei/v1/browse", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("MPREb_x", sent.Get("browseId").AsString());
        Assert.Equal("p", sent.Get("params").AsString());
        Assert.Equal("OK Computer", album.Header.Title);
    }

    [Fact]
    public async Task ArtistParsesTheFixture()
    {
        Script script = new([Step.Fixture("artist")]);
        ArtistPage artist = await script.CreateClient().ArtistAsync(new BrowseTarget("UCr_iyUANcn9OX_yy9piYoLw"), TestContext.Current.CancellationToken);
        Assert.Equal("Radiohead", artist.Name);
        Assert.Null(Body(script.Requests[0]).Get("params"));
    }

    [Fact]
    public async Task PlaylistAndItsContinuationShareTheBrowseEndpoint()
    {
        Script script = new([Step.Fixture("playlist"), Step.Fixture("playlist-continuation")]);
        InnerTubeClient client = script.CreateClient();
        PlaylistPage page = await client.PlaylistAsync(new BrowseTarget("VLRDCLAK"), TestContext.Current.CancellationToken);
        Assert.NotNull(page.Tracks.Continuation);
        Page<Track> next = await client.PlaylistContinuationAsync(page.Tracks.Continuation, TestContext.Current.CancellationToken);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", Body(script.Requests[1]).Get("continuation").AsString());
        Assert.Null(Body(script.Requests[1]).Get("browseId"));
        Assert.Null(next.Continuation);
    }

    [Fact]
    public async Task PlaylistSectionsTokenGoesThroughBrowseContinuation()
    {
        Script script = new([Step.Fixture("playlist-own"), Step.Fixture("playlist-suggestions")]);
        InnerTubeClient client = script.CreateClient(TestCredentials);
        PlaylistPage page = await client.PlaylistAsync(new BrowseTarget("VLPLx"), TestContext.Current.CancellationToken);
        Assert.NotNull(page.SectionsContinuation);
        Page<Shelf> shelves = await client.BrowseContinuationAsync(page.SectionsContinuation, TestContext.Current.CancellationToken);
        Assert.Equal(["Suggestions"], shelves.Items.Select(s => s.Title));
    }

    [Fact]
    public async Task MissingPlaylistIsNotAvailable()
    {
        Script script = new([Step.Fixture("playlist-missing")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient().PlaylistAsync(new BrowseTarget("VLPLx"), TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.NotAvailable, ex.Kind);
    }

    [Fact]
    public async Task PodcastAndItsContinuationUseBrowse()
    {
        Script script = new([Step.Fixture("podcast"), Step.Fixture("podcast-continuation"), Step.Fixture("podcast-missing")]);
        InnerTubeClient client = script.CreateClient();
        PodcastPage show = await client.PodcastAsync(new BrowseTarget("MPSPPLx"), TestContext.Current.CancellationToken);
        Assert.NotNull(show.Episodes.Continuation);
        Page<Episode> next = await client.PodcastContinuationAsync(show.Episodes.Continuation, TestContext.Current.CancellationToken);
        Assert.Equal(3, next.Items.Count);
        Assert.Equal("MPSPPLx", Body(script.Requests[0]).Get("browseId").AsString());
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", Body(script.Requests[1]).Get("continuation").AsString());
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.PodcastAsync(new BrowseTarget("MPSPPLy"), TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.NotAvailable, ex.Kind);
    }

    [Fact]
    public async Task NotFoundStatusStaysAnHTTPError()
    {
        Script script = new([Step.Status(404, "{}")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient().PlaylistAsync(new BrowseTarget("VLPLx"), TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.HttpStatus, ex.Kind);
        Assert.Equal(404, ex.StatusCode);
    }

    [Fact]
    public async Task SignedInLibraryIsSignedForTheChosenAccount()
    {
        Script script = new([Step.Fixture("library-playlists")]);
        LibraryPage page = await script.CreateClient(TestCredentials).LibraryAsync(BrowseTarget.LikedPlaylists, TestContext.Current.CancellationToken);
        CapturedRequest request = script.Requests[0];
        Assert.StartsWith("SAPISIDHASH ", request.GetHeader("Authorization"), StringComparison.Ordinal);
        Assert.Equal("0", request.GetHeader("X-Goog-AuthUser"));
        Assert.Equal("FEmusic_liked_playlists", Body(request).Get("browseId").AsString());
        Assert.NotEmpty(page.Items.Items);
    }

    [Fact]
    public async Task LibraryContinuationSendsOnlyTheToken()
    {
        Script script = new([Step.Fixture("library-continuation")]);
        Page<MusicItem> page = await script.CreateClient(TestCredentials).LibraryContinuationAsync("PLACEHOLDER_CONTINUATION_1", TestContext.Current.CancellationToken);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", Body(script.Requests[0]).Get("continuation").AsString());
        Assert.Single(page.Items);
    }

    [Fact]
    public async Task SidebarUsesTheGuideWhenItHasPlaylists()
    {
        Script script = new([Step.Fixture("guide")]);
        var playlists = await script.CreateClient(TestCredentials).SidebarPlaylistsAsync(TestContext.Current.CancellationToken);
        Assert.Single(script.Requests);
        Assert.Equal("/youtubei/v1/guide", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal(3, playlists.Count);
        Assert.DoesNotContain(playlists, p => p.BrowseId == BrowseTarget.EpisodesForLater.BrowseId);
    }

    [Fact]
    public async Task SidebarFallbackDropsEpisodesForLater()
    {
        string library = Encoding.UTF8.GetString(Fixture.Data("library-playlists"))
            .Replace("VLRDCLAK5uy_kdll4VQA1E4TR6VBzFaosv7YC4bKjuqSk", "VLSE", StringComparison.Ordinal);
        Script script = new([Step.Fixture("guide-guest"), Step.Status(200, library)]);
        var playlists = await script.CreateClient(TestCredentials).SidebarPlaylistsAsync(TestContext.Current.CancellationToken);
        Assert.Equal([BrowseTarget.LikedMusic.BrowseId], playlists.Select(p => p.BrowseId));
    }

    [Fact]
    public async Task EpisodesForLaterBrowsesVLSE()
    {
        Script script = new([Step.Fixture("episodes-for-later-mixed"), Step.Fixture("episodes-for-later-continuation")]);
        InnerTubeClient client = script.CreateClient(TestCredentials);
        Page<Episode> page = await client.EpisodesForLaterAsync(TestContext.Current.CancellationToken);
        Page<Episode> next = await client.EpisodesForLaterContinuationAsync("PLACEHOLDER_CONTINUATION_1", TestContext.Current.CancellationToken);
        Assert.Equal(2, page.Items.Count);
        Assert.Single(next.Items);
        Assert.Equal("/youtubei/v1/browse", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("VLSE", Body(script.Requests[0]).Get("browseId").AsString());
        Assert.StartsWith("SAPISIDHASH ", script.Requests[0].GetHeader("Authorization"), StringComparison.Ordinal);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", Body(script.Requests[1]).Get("continuation").AsString());
        Assert.Null(Body(script.Requests[1]).Get("browseId"));
    }

    [Fact]
    public async Task PodcastChannelsBrowsesTheChannelsSectionWithItsParams()
    {
        Script script = new([Step.Fixture("library-podcast-channels"), Step.Fixture("library-podcast-channels-continuation")]);
        InnerTubeClient client = script.CreateClient(TestCredentials);
        Page<Artist> page = await client.PodcastChannelsAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(page.Continuation);
        Page<Artist> next = await client.PodcastChannelsContinuationAsync(page.Continuation, TestContext.Current.CancellationToken);
        Assert.Equal(["fwdays"], page.Items.Select(a => a.Name));
        Assert.Equal(["DOU"], next.Items.Select(a => a.Name));
        Assert.Equal("/youtubei/v1/browse", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("FEmusic_library_non_music_audio_channels_list", Body(script.Requests[0]).Get("browseId").AsString());
        Assert.Equal("ggMCCAQ%3D", Body(script.Requests[0]).Get("params").AsString());
        Assert.Equal(page.Continuation, Body(script.Requests[1]).Get("continuation").AsString());
    }

    [Fact]
    public async Task SidebarFallsBackToTheLibraryPlaylists()
    {
        Script script = new([Step.Fixture("guide-guest"), Step.Fixture("library-playlists")]);
        var playlists = await script.CreateClient(TestCredentials).SidebarPlaylistsAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["/youtubei/v1/guide", "/youtubei/v1/browse"], script.Requests.Select(r => r.Uri?.AbsolutePath));
        Assert.Equal(BrowseTarget.LikedMusic.BrowseId, playlists[0].BrowseId);
    }

    [Fact]
    public async Task GuestSidebarIsEmpty()
    {
        Script script = new([Step.Fixture("guide-guest"), Step.Fixture("library-guest")]);
        Assert.Empty(await script.CreateClient().SidebarPlaylistsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task HistoryParsesDays()
    {
        Script script = new([Step.Fixture("history")]);
        var days = await script.CreateClient(TestCredentials).HistoryAsync(TestContext.Current.CancellationToken);
        Assert.Equal("FEmusic_history", Body(script.Requests[0]).Get("browseId").AsString());
        Assert.Equal(2, days.Count);
    }

    [Fact]
    public async Task WatchNextSendsOnlyTheGivenKeys()
    {
        Script script = new([Step.Fixture("next-radio"), Step.Fixture("next-continuation")]);
        InnerTubeClient client = script.CreateClient();
        var next = await client.WatchNextAsync(
            new WatchTarget(VideoId.Create("v"), PlaylistId.Create("RDx")),
            TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("/youtubei/v1/next", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("v", sent.Get("videoId").AsString());
        Assert.Equal("RDx", sent.Get("playlistId").AsString());
        Assert.False(sent.AsObject().ContainsKey("params"));
        Assert.NotNull(next.Queue.Continuation);
        var more = await client.WatchNextContinuationAsync(next.Queue.Continuation, TestContext.Current.CancellationToken);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", Body(script.Requests[1]).Get("continuation").AsString());
        Assert.Equal(2, more.Items.Count);
    }

    [Fact]
    public async Task TimedLyricsRetriesATransientFailureAndSendsNoVisitor()
    {
        Script script = new([Step.Status(503, string.Empty), Step.Fixture("timed-lyrics")]);
        var lyrics = await script.CreateClient().TimedLyricsAsync("MPLYt_a", TestContext.Current.CancellationToken);
        Assert.Equal(8, lyrics?.Lines.Count);
        Assert.Equal(2, script.Requests.Count);
        Assert.Equal("MPLYt_a", Body(script.Requests[1]).Get("browseId").AsString());
        Assert.Null(script.Requests[1].GetHeader("X-Goog-Visitor-Id"));
    }

    [Fact]
    public async Task LivePlaylistPagesPastOneHundredTracks()
    {
        if (Environment.GetEnvironmentVariable("INNERTUBE_LIVE") != "1")
        {
            return;
        }

        using InnerTubeClient client = InnerTubeClient.Sessionless();
        PlaylistPage first = await client.PlaylistAsync(new BrowseTarget("VLRDCLAK5uy_nZiG9ehz_MQoWQxY5yElsLHCcG0tv9PRg"), TestContext.Current.CancellationToken);
        Assert.NotNull(first.Tracks.Continuation);
        Page<Track> second = await client.PlaylistContinuationAsync(first.Tracks.Continuation, TestContext.Current.CancellationToken);
        Assert.Equal(100, first.Tracks.Items.Count);
        Assert.NotEmpty(second.Items);
        Assert.Empty(first.Tracks.Items.Select(t => t.VideoId).Intersect(second.Items.Select(t => t.VideoId)));
    }
}
