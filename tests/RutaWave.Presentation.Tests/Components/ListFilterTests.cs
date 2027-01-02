using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

public sealed class ListFilterTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void BlankQueryIsInactiveAndMatchesEverything(string query)
    {
        ListFilter filter = new(query);
        Assert.False(filter.IsActive);
        Assert.True(filter.Matches(Song("Halo")));
    }

    [Fact]
    public void IgnoresCaseAndDiacritics()
    {
        Track halo = Song("Halo", ["Beyoncé"]);
        Assert.True(new ListFilter("beyonce").Matches(halo));
        Assert.True(new ListFilter("HALO").Matches(halo));
    }

    [Fact]
    public void EveryWordMustMatchSomeField()
    {
        Track halo = Song("Halo", ["Beyoncé"], "I Am... Sasha Fierce");
        Assert.True(new ListFilter("halo beyonce").Matches(halo));
        Assert.True(new ListFilter("sasha  halo").Matches(halo));
        Assert.False(new ListFilter("halo adele").Matches(halo));
    }

    [Fact]
    public void UkrainianLettersFoldLikeFinder()
    {
        Assert.True(new ListFilter("и").Matches(Song("Йод")));
        Assert.True(new ListFilter("і").Matches(Song("Їжак")));
    }

    [Fact]
    public void EachKindMatchesItsOwnFields()
    {
        MusicItem album = new MusicItem.AlbumItem(new Album("a", "Lemonade", Artists: [new ItemRef("Beyoncé", null)]));
        Assert.True(new ListFilter("beyonce").Matches(album));
        MusicItem playlist = new MusicItem.PlaylistItem(new Playlist("p", "Road trip", "Auto-generated"));
        Assert.True(new ListFilter("road").Matches(playlist));
        Assert.False(new ListFilter("auto").Matches(playlist));
        MusicItem artist = new MusicItem.ArtistItem(new Artist("u", "Måneskin"));
        Assert.True(new ListFilter("maneskin").Matches(artist));
    }

    [Fact]
    public void SurroundingWhitespaceIsIgnored() => Assert.True(new ListFilter("  halo \n").Matches(Song("Halo")));

    [Fact]
    public void AQueryNeverMatchesAMissingField()
    {
        Track bare = Song("Halo");
        Assert.False(new ListFilter("beyonce").Matches(bare));
        Assert.False(new ListFilter("fierce").Matches(bare));
    }

    [Fact]
    public void UkrainianLettersFoldBothWays()
    {
        Assert.True(new ListFilter("й").Matches(Song("Іди")));
        Assert.True(new ListFilter("ї").Matches(Song("Ліс")));
    }

    [Fact]
    public void WordsMayMatchDifferentFieldsOfTheSameRow()
    {
        Track halo = Song("Halo", ["Beyoncé"], "Lemonade");
        Assert.True(new ListFilter("lemon halo").Matches(halo));
        Assert.False(new ListFilter("lemon adele").Matches(halo));
    }

    [Fact]
    public void LinksPodcastsAndEpisodesMatchTheirTitle()
    {
        MusicItem link = new MusicItem.LinkItem(new NavigationLink("Chill", new BrowseTarget("FEx")));
        MusicItem podcast = new MusicItem.PodcastItem(new Podcast("MPSPx", "Радіо"));
        MusicItem episode = new MusicItem.EpisodeItem(new Episode(VideoId.Create("abcdefghijk"), "Pilot"));
        Assert.True(new ListFilter("chi").Matches(link));
        Assert.True(new ListFilter("радіо").Matches(podcast));
        Assert.True(new ListFilter("pilot").Matches(episode));
        Assert.False(new ListFilter("zzz").Matches(episode));
    }

    [Fact]
    public void HalfOfASurrogatePairDoesNotThrow()
    {
        Assert.False(new ListFilter("\uD83D").Matches(Song("Halo")));
        Assert.True(new ListFilter("halo").Matches(Song("Halo \uD83D")));
    }

    private static Track Song(string title, string[]? artists = null, string? album = null) => new(
        VideoId.Create("abcdefghijk"),
        title,
        Artists: [.. (artists ?? []).Select(name => new ItemRef(name, null))],
        Album: album is null ? null : new ItemRef(album, null));
}
