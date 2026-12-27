using System.Text;
using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class AlbumParserTests
{
    [Fact]
    public void HeaderTypeYearAndAudioPlaylist()
    {
        AlbumPage album = AlbumParser.Parse(Fixture.Json("album"));
        Assert.Equal("OK Computer", album.Header.Title);
        Assert.Equal("Album • 1997", album.Header.Subtitle);
        Assert.Equal("12 songs • 53 minutes", album.Header.SecondSubtitle);
        Assert.Equal(["Radiohead"], album.Header.Artists.Select(a => a.Name));
        Assert.Equal("UCr_iyUANcn9OX_yy9piYoLw", album.Header.Artists[0].BrowseId);
        Assert.Equal("yt3.googleusercontent.com", album.Header.ThumbnailUrl?.Host);
        Assert.Equal("Album", album.Type);
        Assert.Equal("1997", album.Year);
        Assert.StartsWith("OLAK5uy_", album.AudioPlaylistId?.RawValue, StringComparison.Ordinal);
        Assert.Equal(new WatchTarget(PlaylistId: album.AudioPlaylistId), album.Header.Play);
    }

    [Fact]
    public void ShuffleAndMixAreFoundByIcon()
    {
        PageHeader header = AlbumParser.Parse(Fixture.Json("album")).Header;
        Assert.Equal(header.Play?.PlaylistId, header.Shuffle?.PlaylistId);
        Assert.NotNull(header.Shuffle?.Params);
        Assert.StartsWith("RDAMPL", header.Radio?.PlaylistId?.RawValue, StringComparison.Ordinal);
    }

    [Fact]
    public void TracksAreNumberedAndTakeTheirDurationFromTheFixedColumn()
    {
        var tracks = AlbumParser.Parse(Fixture.Json("album")).Tracks;
        Assert.Equal([1, 2, 3], tracks.Select(t => t.Number));
        Assert.Equal(["Airbag", "Paranoid Android", "Subterranean Homesick Alien"], tracks.Select(t => t.Track.Title));
        Assert.Equal(TimeSpan.FromSeconds(288), tracks[0].Track.Duration);
        Assert.Equal("jNY_wLukVW0", tracks[0].Track.VideoId.RawValue);
        Assert.Empty(tracks[0].Track.Artists);
        Assert.Equal([false, true, false], tracks.Select(t => t.Track.IsVideo));
    }

    [Fact]
    public void OtherShelvesAreKeptInOrderWithoutTheTrackList()
    {
        var shelves = AlbumParser.Parse(Fixture.Json("album")).Shelves;
        Assert.Equal(2, shelves.Count);
        Assert.All(shelves, s =>
        {
            Assert.Equal(ShelfLayout.Cards, s.Layout);
            Assert.NotEmpty(s.Items);
            Assert.NotNull(s.Title);
        });
    }

    [Fact]
    public void RowsCarryTheAudioPlaylistAndOtherVersionsCarryParams()
    {
        AlbumPage album = AlbumParser.Parse(Fixture.Json("album"));
        Assert.False(album.Header.IsSaved);
        Assert.All(album.Tracks, t => Assert.Equal(album.AudioPlaylistId, t.Track.PlaylistId));
        Album? otherVersion = album.Shelves
            .SelectMany(s => s.Items)
            .OfType<MusicItem.AlbumItem>()
            .Select(i => i.Value)
            .FirstOrDefault(a => a.BrowseId == "MPREb_b9Yfli6Cg79");
        Assert.NotNull(otherVersion?.Params);
    }

    [Fact]
    public void UnknownShelfIsSkipped()
    {
        AlbumPage before = AlbumParser.Parse(Fixture.Json("album"));
        string text = Encoding.UTF8.GetString(Fixture.Data("album"))
            .Replace("\"musicCarouselShelfRenderer\"", "\"someFutureShelfRenderer\"", StringComparison.Ordinal);
        AlbumPage after = AlbumParser.Parse(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(text)));
        Assert.Equal(before.Tracks, after.Tracks);
        Assert.Empty(after.Shelves);
    }

    [Fact]
    public void MissingAlbumIsNotAvailable()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => AlbumParser.Parse(Fixture.Json("playlist-missing")));
        Assert.Equal(InnerTubeErrorKind.NotAvailable, ex.Kind);
    }

    [Fact]
    public void UnknownRootIsUnexpected()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => AlbumParser.Parse(JsonNode.Parse("""{"contents":{}}""")!));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }
}
