using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.NowPlaying;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

public sealed class TrackDragTests
{
    [Fact]
    public void ASongDragsAsItsWatchUrl() =>
        Assert.Equal("https://music.youtube.com/watch?v=v1", new TrackDrag(["v1", "v2"]).ExternalUrl.AbsoluteUri);

    [Fact]
    public void APlaylistOrAlbumDragsAsItsPlaylistUrl()
    {
        Assert.Equal("https://music.youtube.com/playlist?list=PL1", new TrackDrag(PlaylistId: "PL1").ExternalUrl.AbsoluteUri);
        Assert.Equal("https://music.youtube.com/playlist?list=OLAK1", new TrackDrag(PlaylistId: "OLAK1").ExternalUrl.AbsoluteUri);
    }

    /// <summary>macOS encodes the payload for its own process only; here the payload stays in the process and a token travels.</summary>
    [Fact]
    public void RoundTripsThroughItsToken()
    {
        TrackDragBox box = new();
        TrackDrag drag = new(["a"], SourcePlaylistId: "PL1", SetVideoIds: ["s1"]);
        string token = box.Put(drag);
        Assert.Equal(drag, box.Get(token));
        Assert.DoesNotContain("PL1", token, StringComparison.Ordinal);
    }

    [Fact]
    public void ATokenOfAnotherDragOrAnotherAppGivesNothing()
    {
        TrackDragBox box = new();
        string first = box.Put(new TrackDrag(["a"]));
        _ = box.Put(new TrackDrag(["b"]));
        Assert.Null(box.Get(first));
        Assert.Null(box.Get("made up"));
        Assert.Null(box.Get(null));
    }

    [Fact]
    public void RejectsMalformedPayloads()
    {
        TrackDragBox box = new();
        bool Decodes(TrackDrag drag) => box.Get(box.Put(drag)) is not null;
        Assert.False(Decodes(new TrackDrag(["bad id"])));
        Assert.False(Decodes(new TrackDrag(["a"], SetVideoIds: ["x/y"])));
        Assert.False(Decodes(new TrackDrag(PlaylistId: "PL 1")));
        Assert.False(Decodes(new TrackDrag(["a"], SourcePlaylistId: "")));
        Assert.False(Decodes(new TrackDrag(["a"], SetVideoIds: ["s1", "s2"])));
        Assert.False(Decodes(new TrackDrag(new EquatableList<string>(Enumerable.Repeat("a", TrackDrag.MaxRows + 1)))));
        Assert.True(Decodes(new TrackDrag(new EquatableList<string>(Enumerable.Repeat("a", TrackDrag.MaxRows)))));
    }

    [Fact]
    public void ACardDragsItsSongOrItsPlaylist()
    {
        PlaylistId audio = PlaylistId.Create("OLAK1");
        Assert.Equal(new TrackDrag(["v1"]), TrackDrag.Of(new MusicItem.TrackItem(new Track(VideoId.Create("v1"), "T"))));
        Assert.Equal(new TrackDrag(PlaylistId: "OLAK1"), TrackDrag.Of(new MusicItem.AlbumItem(new Album("MPREb1", "A", PlayTarget: new WatchTarget(PlaylistId: audio)))));
        Assert.Equal(new TrackDrag(PlaylistId: "PL1"), TrackDrag.Of(new MusicItem.PlaylistItem(new Playlist("VLPL1", "P"))));
    }

    [Fact]
    public void OtherCardsDoNotDrag()
    {
        Assert.Null(TrackDrag.Of(new MusicItem.AlbumItem(new Album("MPREb1", "A"))));
        Assert.Null(TrackDrag.Of(new MusicItem.ArtistItem(new Artist("UC1", "A"))));
        Assert.Null(TrackDrag.Of(new MusicItem.PodcastItem(new Podcast("MPSPPL1", "P"))));
        Assert.Null(TrackDrag.Of(new MusicItem.EpisodeItem(new Episode(VideoId.Create("e1"), "E"))));
        Assert.Null(TrackDrag.Of(new MusicItem.LinkItem(new NavigationLink("L", new BrowseTarget("FEx")))));
    }
}
