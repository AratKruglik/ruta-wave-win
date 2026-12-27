using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class SearchParserTests
{
    private static SearchResults ParseResults(string name) => SearchParser.Parse(Fixture.Json(name));

    [Fact]
    public void UnfilteredHasChipsTopResultAndFlatItems()
    {
        SearchResults search = ParseResults("search");
        Assert.Equal(
            ["Artists", "Albums", "Episodes", "Songs", "Videos", "Community playlists", "Featured playlists", "Podcasts"],
            search.Chips.Select(c => c.Title));
        Assert.DoesNotContain(search.Chips, c => c.SearchParams?.StartsWith("EgWKAQJY", StringComparison.Ordinal) == true);
        Assert.All(search.Chips, c =>
        {
            Assert.NotNull(c.SearchParams);
            Assert.Null(c.Target);
        });
        Artist top = Assert.IsType<MusicItem.ArtistItem>(search.TopResult).Value;
        Assert.Equal("Radiohead", top.Name);
        Assert.StartsWith("UC", top.BrowseId, StringComparison.Ordinal);
        Assert.Null(top.IsSubscribed);
        Assert.Null(top.ChannelId);
        Assert.Null(search.Items.Continuation);
        Assert.Null(search.Correction);
    }

    [Fact]
    public void ArtistTopResultCarriesSubscriptionAndChannel()
    {
        Artist top = Assert.IsType<MusicItem.ArtistItem>(ParseResults("search-artist-subscribe").TopResult).Value;
        Assert.True(top.IsSubscribed);
        Assert.Equal(ChannelId.Create("UCq19-LqvG35A-30oyAiPiqA"), top.ChannelId);
        Assert.NotEqual(top.BrowseId, top.ChannelId?.RawValue);
    }

    [Fact]
    public void UnfilteredItemsKeepServerOrderAndKinds()
    {
        List<string> kinds = ParseResults("search").Items.Items.Select(item => item switch
        {
            MusicItem.AlbumItem => "album",
            MusicItem.TrackItem t => t.Value.IsVideo ? "video" : "song",
            MusicItem.ArtistItem => "artist",
            MusicItem.PlaylistItem => "playlist",
            MusicItem.LinkItem => "link",
            MusicItem.PodcastItem => "podcast",
            MusicItem.EpisodeItem => "episode",
            _ => "unknown",
        }).ToList();
        Assert.Equal(["album", "episode", "song", "artist", "video", "playlist", "podcast"], kinds);
    }

    [Fact]
    public void ProfilesAreSkippedEpisodesAndPodcastsAreKept()
    {
        List<string> titles = ParseResults("search").Items.Items.Select(item => item switch
        {
            MusicItem.AlbumItem a => a.Value.Title,
            MusicItem.TrackItem t => t.Value.Title,
            MusicItem.ArtistItem a => a.Value.Name,
            MusicItem.PlaylistItem p => p.Value.Title,
            MusicItem.LinkItem l => l.Value.Title,
            MusicItem.PodcastItem p => p.Value.Title,
            MusicItem.EpisodeItem e => e.Value.Title,
            _ => string.Empty,
        }).ToList();
        Assert.All(titles, t => Assert.DoesNotContain("Placeholder Profile", t, StringComparison.Ordinal));
        Assert.Contains("Placeholder Podcast", titles);
        Assert.Equal(7, titles.Count);
    }

    [Fact]
    public void EpisodesFilterListsEpisodesWithTheirShow()
    {
        Page<MusicItem> page = ParseResults("search-episodes").Items;
        List<Episode> episodes = page.Items.OfType<MusicItem.EpisodeItem>().Select(i => i.Value).ToList();
        Assert.Equal(3, episodes.Count);
        Assert.Equal(3, page.Items.Count);
        Assert.Equal(VideoId.Create("4XjqOxsqjLk"), episodes[0].VideoId);
        Assert.Equal(new ItemRef("The Joe Rogan Experience", "MPSPPLk1Sqn_f33KuWf3tW9BBe_4TP7x8l0m3T"), episodes[0].Podcast);
        Assert.Equal("4d ago • The Joe Rogan Experience", episodes[0].Subtitle);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", page.Continuation);
    }

    [Fact]
    public void PodcastsFilterListsShowsThatOpenTheirPage()
    {
        Page<MusicItem> page = ParseResults("search-podcasts").Items;
        List<Podcast> shows = page.Items.OfType<MusicItem.PodcastItem>().Select(i => i.Value).ToList();
        Assert.Equal(3, shows.Count);
        Assert.Equal(3, page.Items.Count);
        Assert.Equal("MPSPPLk1Sqn_f33KuWf3tW9BBe_4TP7x8l0m3T", shows[0].BrowseId);
        Assert.Equal("The Joe Rogan Experience", shows[0].Title);
        Assert.Equal(PlaylistId.Create("PLk1Sqn_f33KuWf3tW9BBe_4TP7x8l0m3T"), shows[0].PlaylistId);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", page.Continuation);
    }

    [Fact]
    public void WithoutACardTheUntitledFirstShelfGivesTheTopResult()
    {
        SearchResults search = ParseResults("search-podcast-show");
        Podcast show = Assert.IsType<MusicItem.PodcastItem>(search.TopResult).Value;
        Assert.Equal("MPSPOLVhuCOTxjnhglIaUMroxzCQl0gT_E3ed0g", show.BrowseId);
        Assert.Equal("Бездушне Електро // Soulless Electro", show.Title);
        // The video and the community playlist come in their own item sections; the top result is not repeated.
        Assert.Equal(2, search.Items.Items.Count);
        Assert.DoesNotContain(search.Items.Items, item => item is MusicItem.PodcastItem);
        // The episode video links its channel, the way to the show's playlists for a guest (#230).
        Track video = Assert.IsType<MusicItem.TrackItem>(search.Items.Items[0]).Value;
        Assert.Equal(["UCoARnCIREsjOp-YlyqRAZ2w"], video.Artists.Select(a => a.BrowseId));
    }

    [Fact]
    public void ATitledShelfNeverGivesATopResult()
    {
        Assert.Null(ParseResults("search-songs").TopResult);
        Assert.Null(ParseResults("search-podcasts").TopResult);
    }

    [Fact]
    public void FiltersHideProfilesOnly()
    {
        var chips = ParseResults("search-episodes").Chips;
        Assert.Contains(chips, c => c.SearchParams?.StartsWith("EgWKAQJI", StringComparison.Ordinal) == true);
        Assert.Contains(chips, c => c.SearchParams?.StartsWith("EgWKAQJQ", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(chips, c => c.SearchParams?.StartsWith("EgWKAQJY", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void FilteredResultsHaveContinuationAndExplicitFlag()
    {
        SearchResults songs = ParseResults("search-songs");
        Assert.Null(songs.TopResult);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", songs.Items.Continuation);
        Track creep = Assert.IsType<MusicItem.TrackItem>(songs.Items.Items[0]).Value;
        Assert.Equal("Creep", creep.Title);
        Assert.True(creep.IsExplicit);
        Assert.Equal(TimeSpan.FromSeconds(239), creep.Duration);
        Assert.Equal(["Radiohead"], creep.Artists.Select(a => a.Name));
        Assert.Equal("Creep", creep.Album?.Name);
    }

    [Fact]
    public void FilteredSecondPageParsesItemsAndNextToken()
    {
        SearchResults next = ParseResults("search-songs-continuation");
        Assert.Empty(next.Chips);
        Assert.Equal(3, next.Items.Items.Count);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", next.Items.Continuation);
    }

    [Fact]
    public void CorrectionKeepsBothQueriesAndOriginalParams()
    {
        SearchResults search = ParseResults("search-correction");
        Assert.Equal(new SearchCorrection("radiohead", "radiohed", "QgIIAQ%3D%3D"), search.Correction);
        Assert.NotNull(search.TopResult);
        Assert.NotEmpty(search.Items.Items);
    }

    [Fact]
    public void NoResultsKeepsChipsAndHasNoItems()
    {
        SearchResults empty = ParseResults("search-empty");
        Assert.Equal(["Songs"], empty.Chips.Select(c => c.Title));
        Assert.Null(empty.TopResult);
        Assert.Equal(new Page<MusicItem>(default, null), empty.Items);
    }

    [Fact]
    public void ResponseWithoutResultsRootThrows()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => SearchParser.Parse(Fixture.Json("home")));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }
}
