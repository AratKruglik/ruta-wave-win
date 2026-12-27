using System.Text;
using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class PodcastParserTests
{
    private static PodcastPage ParsePage(string name = "podcast") => PodcastParser.Parse(Fixture.Json(name));

    [Fact]
    public void HeaderHasTitleAndAuthorChannelAndNoPlayTargets()
    {
        PageHeader header = ParsePage().Header;
        Assert.Equal("The Joe Rogan Experience", header.Title);
        Assert.Equal(new EquatableList<ItemRef>([new ItemRef("PowerfulJRE", "UCzQUP1qoWDoEbmsQxvdjxgQ")]), header.Artists);
        Assert.NotNull(header.ThumbnailUrl);
        Assert.Null(header.Description);
        Assert.Null(header.Play);
        Assert.Null(header.Shuffle);
        Assert.Null(header.Radio);
        Assert.False(header.IsSaved);
    }

    [Fact]
    public void SaveTargetIsTheBarePlaylistId()
    {
        Assert.Equal(PlaylistId.Create("PLk1Sqn_f33KuWf3tW9BBe_4TP7x8l0m3T"), ParsePage().PlaylistId);
    }

    [Fact]
    public void EpisodesKeepServerOrderAndCarryTheirDisplayText()
    {
        PodcastPage show = ParsePage();
        Assert.Equal(3, show.Episodes.Items.Count);
        Episode first = show.Episodes.Items[0];
        Assert.Equal(VideoId.Create("cf1n4m2TajQ"), first.VideoId);
        Assert.Equal("Joe Rogan Experience #2588 - Deric Poston & Ehsan Ahmad", first.Title);
        Assert.Equal("627K views \u2022 2d ago", first.Subtitle);
        Assert.Equal("2 hr 53 min", first.DurationText);
        Assert.Equal(0, first.PlayedPercent);
        Assert.StartsWith("Deric Poston and Ehsan Ahmad", first.Description, StringComparison.Ordinal);
        Assert.NotNull(first.ThumbnailUrl);
        Assert.True(first.IsAvailable);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", show.Episodes.Continuation);
    }

    [Fact]
    public void ContinuationIsAMusicShelfContinuation()
    {
        Page<Episode> next = PodcastParser.ParseContinuation(Fixture.Json("podcast-continuation"));
        Assert.Equal(3, next.Items.Count);
        Assert.NotNull(next.Continuation);
        InnerTubeException ex = Assert.Throws<InnerTubeException>(
            () => PodcastParser.ParseContinuation(Fixture.Json("playlist-continuation")));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void MissingShowIsNotAvailable()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => ParsePage("podcast-missing"));
        Assert.Equal(InnerTubeErrorKind.NotAvailable, ex.Kind);
    }

    [Fact]
    public void PageWithoutAShowHeaderIsUnexpected()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => PodcastParser.Parse(Fixture.Json("home")));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void SavedShowAndPartlyPlayedEpisodeReadFromTheirToggleAndPercentage()
    {
        PodcastPage show = ParsePage("podcast-saved");
        Assert.True(show.Header.IsSaved);
        Assert.NotNull(show.Header.Description);
        Assert.Equal("UC6If-LcFxUDJhgL9dmB8oMA", show.Header.Artists[0].BrowseId);
        Assert.Equal([30, 100, 0], show.Episodes.Items.Select(e => e.PlayedPercent));
        Assert.Equal("1 год і 48 хв", show.Episodes.Items[0].DurationText);
        Assert.NotNull(show.Episodes.Continuation);
    }

    [Fact]
    public void SavedShowKeepsUkrainianTextFromTheRealCapture()
    {
        PodcastPage show = ParsePage("podcast-saved");
        Assert.Contains("DOU", show.Header.Title, StringComparison.Ordinal);
        Episode first = show.Episodes.Items[0];
        Assert.StartsWith("Освіта, Трамп", first.Title, StringComparison.Ordinal);
        Assert.Contains("Інтро", first.Description, StringComparison.Ordinal);
        Assert.All(show.Episodes.Items, e =>
        {
            Assert.False(string.IsNullOrEmpty(e.Title));
            Assert.False(string.IsNullOrEmpty(e.VideoId.RawValue));
        });
    }

    [Fact]
    public void SavedShowContinuationIsTheLastPage()
    {
        Page<Episode> next = PodcastParser.ParseContinuation(Fixture.Json("podcast-saved-continuation"));
        Assert.Equal(3, next.Items.Count);
        Assert.Null(next.Continuation);
    }

    [Fact]
    public void EmptyEpisodesForLaterIsAnEmptyPage()
    {
        Page<Episode> later = PlaylistParser.ParseEpisodesPlaylist(Fixture.Json("episodes-for-later-empty"));
        Assert.Empty(later.Items);
        Assert.Null(later.Continuation);
    }

    [Fact]
    public void EpisodeBrowseIdsAndPlaylistRowsStayOutOfPlaylists()
    {
        JsonNode? row = Fixture.Json("podcast")
            .TwoColumnSections()
            .Get("contents").At(0)
            .Get("musicShelfRenderer")
            .Get("contents").At(0);
        Assert.NotNull(row);
        Assert.Null(ItemParser.Song(row));
        Assert.Null(ItemParser.PlaylistRow(row));
        Assert.Null(ItemParser.LibraryItem(row));
    }

    [Fact]
    public void EpisodesForLaterParsesTheSignedInCapture()
    {
        Page<Episode> later = PlaylistParser.ParseEpisodesPlaylist(Fixture.Json("episodes-for-later"));
        Episode episode = Assert.Single(later.Items);
        Assert.Null(later.Continuation);
        Assert.Equal(VideoId.Create("-tAON7KHPFE"), episode.VideoId);
        Assert.StartsWith("Вибори в США", episode.Title, StringComparison.Ordinal);
        Assert.Equal("DOU Podcast", episode.Podcast?.Name);
    }

    [Fact]
    public void EpisodesForLaterListsEpisodeRowsOnly()
    {
        Page<Episode> later = PlaylistParser.ParseEpisodesPlaylist(Fixture.Json("episodes-for-later-mixed"));
        Assert.Equal(2, later.Items.Count);
        Assert.Equal(VideoId.Create("4XjqOxsqjLk"), later.Items[0].VideoId);
        Assert.Equal("Joe Rogan Experience #2586 - Jocko Willink", later.Items[0].Title);
        Assert.Equal("The Joe Rogan Experience", later.Items[0].Podcast?.Name);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", later.Continuation);
    }

    [Fact]
    public void EpisodesForLaterContinuationUsesThePlaylistEnvelope()
    {
        Page<Episode> next = PlaylistParser.ParseEpisodesContinuation(Fixture.Json("episodes-for-later-continuation"));
        Assert.Single(next.Items);
        Assert.Null(next.Continuation);
    }

    [Fact]
    public void EpisodesForLaterWithoutContentsIsNotAvailable()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(
            () => PlaylistParser.ParseEpisodesPlaylist(InnerTubeJson.ParseResponse("{}"u8)));
        Assert.Equal(InnerTubeErrorKind.NotAvailable, ex.Kind);
    }

    [Fact]
    public void EpisodesForLaterWithoutAShelfIsEmpty()
    {
        Page<Episode> page = PlaylistParser.ParseEpisodesPlaylist(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes("""{"contents":{}}""")));
        Assert.Empty(page.Items);
        Assert.Null(page.Continuation);
    }
}
