using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Navigation;
using Xunit;
using static RutaWave.Presentation.Components.ItemAction;

namespace RutaWave.Presentation.Tests.Components;

public sealed class ItemActionsTests
{
    private static readonly MusicItem Song = new MusicItem.TrackItem(new Track(
        VideoId.Create("v1"), "T", Artists: [new ItemRef("A", "UC1")], Album: new ItemRef("Al", "MPREb1")));

    private static readonly MusicItem Album = new MusicItem.AlbumItem(new Album(
        "MPREb1", "Al", PlayTarget: new WatchTarget(PlaylistId: PlaylistId.Create("OLAK1"))));

    private static readonly MusicItem Playlist = PlaylistOf("VLPL1");
    private static readonly MusicItem Artist = new MusicItem.ArtistItem(new Artist("UC1", "A"));

    [Fact]
    public void PlainSongHasTheFullQueueAndNavigationSet() => Assert.Equal(
        [Play, StartRadio, PlayNext, AddToQueue, AddToPlaylist, GoToAlbum, GoToArtist, CopyLink, Share],
        ItemActions.For(Song, new ItemPlace.Plain()));

    [Theory]
    [InlineData("", "")]
    [InlineData("X:", "")]
    [InlineData("A:UC_A|B:UC_B", "A|B")]
    [InlineData("A:UC_A|B:UC_B|A:UC_A", "A|B")]
    [InlineData("A:UC_A|A feat.:UC_A", "A")]
    [InlineData("A:UC_A|X:", "A")]
    public void NavigableArtistsKeepOnePerPageInOrder(string artists, string names)
    {
        ItemRef[] refs = [.. artists.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(part => part.Split(':'))
            .Select(part => new ItemRef(part[0], part[1].Length > 0 ? part[1] : null))];
        Track track = new(VideoId.Create("v3"), "T", Artists: new EquatableList<ItemRef>(refs));
        Assert.Equal(names, string.Join('|', track.NavigableArtists().Select(artist => artist.Name)));
        Assert.Equal(names.Length > 0, ItemActions.For(new MusicItem.TrackItem(track), new ItemPlace.Plain()).Contains(GoToArtist));
    }

    [Fact]
    public void ArtistHasNoQueueActions() =>
        Assert.Equal([Open, Shuffle, StartRadio, CopyLink, Share], ItemActions.For(Artist, new ItemPlace.Plain()));

    [Fact]
    public void RemovalsFollowThePlace()
    {
        Assert.Contains(RemoveFromPlaylist, ItemActions.For(Song, new ItemPlace.OwnPlaylistRow()));
        Assert.Contains(RemoveFromHistory, ItemActions.For(Song, new ItemPlace.HistoryRow()));
        Assert.Contains(RemoveFromQueue, ItemActions.For(Song, new ItemPlace.QueueRow()));
        Assert.DoesNotContain(RemoveFromPlaylist, ItemActions.For(Song, new ItemPlace.Plain()));
    }

    [Fact]
    public void UnavailableSongHasNoQueueActions()
    {
        MusicItem gone = new MusicItem.TrackItem(new Track(VideoId.Create("v2"), "T", IsAvailable: false));
        Assert.Equal([CopyLink, Share], ItemActions.For(gone, new ItemPlace.Plain()));
    }

    [Fact]
    public void EntityHeaderOffersEditOnlyToTheOwner()
    {
        Assert.Contains(Edit, ItemActions.For(Playlist, new ItemPlace.EntityHeader(IsOwned: true)));
        IReadOnlyList<ItemAction> guestView = ItemActions.For(Playlist, new ItemPlace.EntityHeader(IsOwned: false));
        Assert.DoesNotContain(Edit, guestView);
        Assert.Contains(LikeAll, guestView);
    }

    [Fact]
    public void EntityHeaderHidesBulkRatingWhileFiltered() => Assert.Equal(
        [PlayNext, AddToQueue, Edit, Share],
        ItemActions.For(Playlist, new ItemPlace.EntityHeader(IsOwned: true, IsFiltered: true)));

    /// <summary>The header already has buttons for the rest; macOS has no ⋯ there.</summary>
    [Fact]
    public void AnArtistHeaderOnlyShares() =>
        Assert.Equal([Share], ItemActions.For(Artist, new ItemPlace.EntityHeader(IsOwned: false)));

    [Fact]
    public void AccountActionsAreFlagged()
    {
        Assert.True(AddToPlaylist.RequiresAccount() && LikeAll.RequiresAccount());
        Assert.False(PlayNext.RequiresAccount() || AddToQueue.RequiresAccount());
    }

    [Fact]
    public void ShareUrls()
    {
        Assert.Equal("https://music.youtube.com/watch?v=v1", Song.ShareUrl()?.AbsoluteUri);
        Assert.Equal("https://music.youtube.com/playlist?list=OLAK1", Album.ShareUrl()?.AbsoluteUri);
        Assert.Equal("https://music.youtube.com/playlist?list=PL1", Playlist.ShareUrl()?.AbsoluteUri);
        Assert.Equal("https://music.youtube.com/channel/UC1", Artist.ShareUrl()?.AbsoluteUri);
        Assert.Null(PlaylistOf(Route.LikedMusicBrowseId).ShareUrl());
    }

    [Fact]
    public void PlayNextBelongsToTheHostOnlyInTheQueue()
    {
        Assert.True(ItemActions.IsHandledByHost(PlayNext, new ItemPlace.QueueRow()));
        foreach (ItemPlace place in new ItemPlace[]
        {
            new ItemPlace.Plain(), new ItemPlace.OwnPlaylistRow(), new ItemPlace.HistoryRow(), new ItemPlace.PlayerBar(),
            new ItemPlace.EntityHeader(IsOwned: true),
        })
        {
            Assert.False(ItemActions.IsHandledByHost(PlayNext, place));
        }

        Assert.True(ItemActions.IsHandledByHost(RemoveFromHistory, new ItemPlace.HistoryRow()));
        Assert.False(ItemActions.IsHandledByHost(Play, new ItemPlace.Plain()));
    }

    [Fact]
    public void PodcastsAndEpisodesOfferOnlyPlayAndSharing()
    {
        MusicItem show = new MusicItem.PodcastItem(new Podcast("MPSPPLx", "S"));
        Assert.Equal([Open, Play, CopyLink, Share], ItemActions.For(show, new ItemPlace.Plain()));
        MusicItem episode = new MusicItem.EpisodeItem(new Episode(VideoId.Create("e1"), "E"));
        Assert.Equal([Play, CopyLink, Share], ItemActions.For(episode, new ItemPlace.Plain()));
        MusicItem gone = new MusicItem.EpisodeItem(new Episode(VideoId.Create("e2"), "E", IsAvailable: false));
        Assert.Equal([CopyLink, Share], ItemActions.For(gone, new ItemPlace.Plain()));
        Assert.Equal("https://music.youtube.com/browse/MPSPPLx", show.ShareUrl()?.AbsoluteUri);
        Assert.Equal("https://music.youtube.com/watch?v=e1", episode.ShareUrl()?.AbsoluteUri);
    }

    [Fact]
    public void AlbumToggleFollowsSavedStateAndNeedsAnAudioPlaylist()
    {
        Assert.Equal(LibraryToggle.Save, ItemActions.LibraryToggleOf(Album, isSaved: false, isOwned: null));
        Assert.Equal(LibraryToggle.Remove, ItemActions.LibraryToggleOf(Album, isSaved: true, isOwned: null));
        MusicItem bare = new MusicItem.AlbumItem(new Album("MPREb2", "B"));
        Assert.Null(ItemActions.LibraryToggleOf(bare, isSaved: false, isOwned: null));
    }

    [Theory]
    [InlineData(false, null, LibraryToggle.Save)]
    [InlineData(true, false, LibraryToggle.Remove)]
    [InlineData(true, null, null)]
    [InlineData(true, true, null)]
    [InlineData(false, true, null)]
    public void PlaylistToggleNeedsKnownOwnershipToRemove(bool isSaved, bool? isOwned, LibraryToggle? expected) =>
        Assert.Equal(expected, ItemActions.LibraryToggleOf(Playlist, isSaved, isOwned));

    [Theory]
    [InlineData("VLLM")]
    [InlineData("RDAMPL1")]
    [InlineData("VLRDEM1")]
    [InlineData("VLSE")]
    [InlineData("VLSE1")]
    public void PlaylistsWithoutALibraryEntryHaveNoToggle(string browseId) =>
        Assert.Null(ItemActions.LibraryToggleOf(PlaylistOf(browseId), isSaved: false, isOwned: false));

    [Fact]
    public void EditorialRadioPlaylistsCanBeSaved() => Assert.Equal(
        LibraryToggle.Save, ItemActions.LibraryToggleOf(PlaylistOf("VLRDCLAK5uy_x"), isSaved: false, isOwned: false));

    [Fact]
    public void OtherItemsHaveNoLibraryToggle()
    {
        Assert.Null(ItemActions.LibraryToggleOf(Song, isSaved: false, isOwned: null));
        Assert.Null(ItemActions.LibraryToggleOf(Artist, isSaved: false, isOwned: null));
    }

    [Fact]
    public void TheToggleJoinsCollectionCardsOnly()
    {
        ItemPlace plain = new ItemPlace.Plain();
        Assert.Contains(SaveToLibrary, ItemActions.For(Album, plain, LibraryToggle.Save));
        Assert.Contains(RemoveFromLibrary, ItemActions.For(Playlist, plain, LibraryToggle.Remove));
        Assert.DoesNotContain(SaveToLibrary, ItemActions.For(Album, plain));
        Assert.DoesNotContain(SaveToLibrary, ItemActions.For(Album, new ItemPlace.EntityHeader(IsOwned: false), LibraryToggle.Save));
        Assert.DoesNotContain(SaveToLibrary, ItemActions.For(Song, plain, LibraryToggle.Save));
        Assert.True(SaveToLibrary.RequiresAccount() && RemoveFromLibrary.RequiresAccount());
        Assert.False(ItemActions.IsHandledByHost(SaveToLibrary, plain));
    }

    private static MusicItem.PlaylistItem PlaylistOf(string browseId) => new(new Playlist(browseId, "P"));
}
