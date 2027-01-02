using System.Globalization;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Tests.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

/// <summary>Windows only: on macOS these rules sit inside the views.</summary>
public sealed class ItemTextTests
{
    private static readonly ItemRef Artist = new("Artist", "UC1");
    private static readonly ItemRef Album = new("Album", "MPREb1");
    private static readonly DictionaryStrings Strings = DictionaryStrings.FromResw("en-US");

    private static Track Song(string? subtitle = null, params ItemRef[] artists) =>
        new(Id("video1"), "Song", Subtitle: subtitle, Artists: new EquatableList<ItemRef>(artists), Album: Album, Duration: TimeSpan.FromSeconds(227));

    private static VideoId Id(string value) => VideoId.TryCreate(value, out VideoId id) ? id : throw new ArgumentException(value);

    [Fact]
    public void ARowLinksItsArtists()
    {
        Track song = Song(null, Artist, new ItemRef("Guest", null));
        Assert.Equal(song.Artists, TrackRowText.LinkedArtists(song));
        Assert.Equal("Artist, Guest", TrackRowText.ArtistLine(song, TrackRowDensity.Compact));
    }

    [Fact]
    public void AnArtistsOwnPageHidesTheArtist()
    {
        Track song = Song("Artist • Album • 12M plays", Artist);
        Assert.Null(TrackRowText.LinkedArtists(song, hiddenArtistId: "UC1"));
        Assert.Equal("12M plays", TrackRowText.ArtistLine(song, TrackRowDensity.Detailed, "UC1"));
        Assert.Null(TrackRowText.ArtistLine(song, TrackRowDensity.Compact, "UC1"));
    }

    [Fact]
    public void ASongWithAGuestKeepsItsArtistsOnTheArtistsPage()
    {
        Track song = Song(null, Artist, new ItemRef("Guest", "UC2"));
        Assert.Equal(song.Artists, TrackRowText.LinkedArtists(song, hiddenArtistId: "UC1"));
    }

    [Fact]
    public void WithoutArtistsTheSubtitleShowsWithoutTheAlbumColumnsText()
    {
        Assert.Equal("Various • 2020", TrackRowText.ArtistLine(Song("Various • Album • 2020"), TrackRowDensity.Detailed));
        Assert.Equal("Various • Album • 2020", TrackRowText.ArtistLine(Song("Various • Album • 2020"), TrackRowDensity.Compact));
        Assert.Null(TrackRowText.ArtistLine(Song("Album"), TrackRowDensity.Detailed));
    }

    [Fact]
    public void ARowReadsEverythingInOrder()
    {
        Track song = Song(null, Artist);
        Assert.Equal("Song, Artist, Album, 3:47", ItemAccessibility.TrackName(song, TrackRowDensity.Compact, default, Strings));
        Assert.Equal(
            "7, Song, Artist, Album, 3:47, Liked, Now playing, Paused, Unavailable",
            ItemAccessibility.TrackName(
                song with { IsAvailable = false },
                TrackRowDensity.Numbered,
                new TrackRowState(Number: 7, IsLiked: true, IsCurrent: true, IsPaused: true),
                Strings));
    }

    [Fact]
    public void AnArtistRowReadsItsRankOnlyInAChart()
    {
        Artist artist = new("UC1", "Artist", "1M subscribers", Rank: new ChartRank(3, ChartTrend.Up));
        Assert.Equal("3, Artist, 1M subscribers, Rising", ItemAccessibility.ArtistName(artist, isRanked: true, Strings));
        Assert.Equal("Artist, 1M subscribers", ItemAccessibility.ArtistName(artist, isRanked: false, Strings));
    }

    [Theory]
    [InlineData(null, false, "Episode, Show, 20 min")]
    [InlineData(40, false, "Episode, Show, 20 min, Played 40%")]
    [InlineData(100, false, "Episode, Show, 20 min, Played")]
    [InlineData(40, true, "Episode, Show, 20 min, Now playing")]
    public void AnEpisodeReadsItsProgressUnlessItPlays(int? played, bool isCurrent, string expected)
    {
        Episode episode = new(Id("episode1"), "Episode", "Show", DurationText: "20 min", PlayedPercent: played);
        Assert.Equal(expected, ItemAccessibility.EpisodeName(episode, isCurrent, isPaused: false, Strings));
    }

    [Fact]
    public void ACardReadsItsTitleAndSubtitle()
    {
        MusicItem item = new MusicItem.AlbumItem(new Album("MPREb1", "Album", "Album • Artist"));
        Assert.Equal("Album, Album • Artist, Now playing", ItemAccessibility.CardName(item, isPlaying: true, Strings));
    }

    [Theory]
    [InlineData("https://lh3.googleusercontent.com/a", true)]
    [InlineData("https://i9.ytimg.com/a", true)]
    [InlineData("https://yt3.ggpht.com/a", true)]
    [InlineData("http://lh3.googleusercontent.com/a", false)]
    [InlineData("https://evilytimg.com/a", false)]
    [InlineData("https://ytimg.com.evil.test/a", false)]
    public void OnlyKnownHostsServePictures(string url, bool isAllowed) => Assert.Equal(isAllowed, ImageHosts.IsAllowed(new Uri(url)));

    [Fact]
    public void AShelfOfExploreLinksIsTilesAndAnotherShelfOfLinksIsAGrid()
    {
        MusicItem charts = new MusicItem.LinkItem(new NavigationLink("Charts", BrowseTarget.Charts));
        MusicItem mood = new MusicItem.LinkItem(new NavigationLink("Chill", new BrowseTarget(BrowseRouting.MoodCategoryId, "p")));
        MusicItem album = new MusicItem.AlbumItem(new Album("MPREb1", "Album"));
        Assert.Equal(ShelfKind.ExploreTiles, new Shelf(null, ShelfLayout.Grid, [charts]).Kind());
        Assert.Equal(ShelfKind.LinkGrid, new Shelf(null, ShelfLayout.Grid, [charts, mood]).Kind());
        Assert.Equal(ShelfKind.Items, new Shelf(null, ShelfLayout.Grid, [charts, album]).Kind());
        Assert.Equal(ShelfKind.Items, new Shelf(null, ShelfLayout.Cards, []).Kind());
    }
}
