using RutaWave.Music.Catalog;
using RutaWave.Presentation.NowPlaying;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

/// <summary>Ported from macOS <c>AppTests/ItemLinksTests.swift</c>.</summary>
public sealed class ItemLinksTests
{
    private static readonly ItemRef Artist = new("Radiohead", "UC1");

    [Fact]
    public void SubtitlePartsNamingAnArtistBecomeLinks()
    {
        MusicItem album = new MusicItem.AlbumItem(new Album("MPREb1", "OK", "Album • Radiohead • 1997", [Artist]));
        Assert.Equal([new ItemRef("Album", null), Artist, new ItemRef("1997", null)], album.SubtitleRefs());
    }

    [Fact]
    public void ASubtitleWithNothingToLinkStaysPlain()
    {
        MusicItem unknown = new MusicItem.AlbumItem(new Album("MPREb1", "OK", "Album • Various", [Artist]));
        MusicItem noId = new MusicItem.AlbumItem(new Album("MPREb1", "OK", "Album • Radiohead", [new ItemRef("Radiohead", null)]));
        MusicItem playlist = new MusicItem.PlaylistItem(new Playlist("VL1", "P", "Playlist • Radiohead"));
        Assert.Null(unknown.SubtitleRefs());
        Assert.Null(noId.SubtitleRefs());
        Assert.Null(playlist.SubtitleRefs());
    }
}
