using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using Xunit;
using static RutaWave.Presentation.Components.ItemAction;

namespace RutaWave.Presentation.Tests.Components;

/// <summary>The menus of docs/01-porting-map.md §9.11, and what the macOS <c>ItemMenu</c> shows of each action.</summary>
public sealed class ItemMenuBuilderTests
{
    private static readonly Track Song = new(
        VideoId.Create("v1"), "T", Artists: [new ItemRef("A", "UC1"), new ItemRef("B", "UC2")], Album: new ItemRef("Al", "MPREb1"));

    private static readonly ItemMenuContext SignedIn = new(IsSignedIn: true, CanEditQueue: true);

    private static readonly MusicItem Playlist = new MusicItem.PlaylistItem(new Playlist("VLPL1", "P"));

    public static TheoryData<MusicItem, ItemPlace, ItemAction[]> Table => new()
    {
        { Item(Song), new ItemPlace.Plain(), [Play, StartRadio, PlayNext, AddToQueue, AddToPlaylist, GoToAlbum, GoToArtist, CopyLink, Share] },
        {
            Item(Song), new ItemPlace.OwnPlaylistRow(),
            [Play, StartRadio, PlayNext, AddToQueue, AddToPlaylist, RemoveFromPlaylist, GoToAlbum, GoToArtist, CopyLink, Share]
        },
        {
            Item(Song), new ItemPlace.HistoryRow(),
            [Play, StartRadio, PlayNext, AddToQueue, AddToPlaylist, RemoveFromHistory, GoToAlbum, GoToArtist, CopyLink, Share]
        },
        { Item(Song), new ItemPlace.QueueRow(), [PlayNext, RemoveFromQueue, AddToPlaylist, GoToAlbum, GoToArtist, Like, CopyLink, Share] },
        { Playlist, new ItemPlace.Plain(), [Open, Play, StartRadio, PlayNext, AddToQueue, SaveToLibrary, CopyLink, Share] },
        { Playlist, new ItemPlace.SidebarPlaylist(true), [Play, Shuffle, PlayNext, AddToQueue, CopyLink, Share, DeletePlaylist] },
        { Playlist, new ItemPlace.SidebarPlaylist(false), [Play, Shuffle, PlayNext, AddToQueue, CopyLink, Share, RemovePlaylist] },
        { Playlist, new ItemPlace.SidebarPlaylist(null), [Play, Shuffle, PlayNext, AddToQueue, CopyLink, Share, RemoveOrDeletePlaylist] },
        {
            new MusicItem.PlaylistItem(new Playlist(Route.LikedMusicBrowseId, "L")), new ItemPlace.SidebarPlaylist(null),
            [Play, Shuffle, PlayNext, AddToQueue]
        },
        { Playlist, new ItemPlace.EntityHeader(IsOwned: true), [PlayNext, AddToQueue, LikeAll, DislikeAll, Edit, Share] },
        { new MusicItem.LinkItem(new NavigationLink("L", new BrowseTarget("FEx"))), new ItemPlace.Plain(), [Open] },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void EveryMenuHasTheActionsOfTheTable(MusicItem item, ItemPlace place, ItemAction[] expected) =>
        Assert.Equal(expected, ItemMenuBuilder.Build(item, place, SignedIn with { Library = LibraryToggle.Save }).Select(entry => entry.Action));

    [Fact]
    public void QueueActionsAreOffWhileTheQueueIsLocked()
    {
        IReadOnlyList<ItemMenuEntry> locked = ItemMenuBuilder.Build(Item(Song), new ItemPlace.QueueRow(), SignedIn with { CanEditQueue = false });
        Assert.Equal([PlayNext, RemoveFromQueue], locked.Where(entry => !entry.IsEnabled).Select(entry => entry.Action));
    }

    [Fact]
    public void AGuestIsAskedToSignInByTheAccountActions()
    {
        IReadOnlyList<ItemMenuEntry> guest = ItemMenuBuilder.Build(Item(Song), new ItemPlace.OwnPlaylistRow(), SignedIn with { IsSignedIn = false });
        Assert.Equal(StringKeys.SignInToAddSongsToPlaylists, Entry(guest, AddToPlaylist).SignInReasonKey);
        Assert.Equal(StringKeys.SignInToEditPlaylists, Entry(guest, RemoveFromPlaylist).SignInReasonKey);
        Assert.True(Entry(guest, AddToPlaylist).IsEnabled);
        Assert.Null(Entry(guest, Play).SignInReasonKey);
        Assert.Null(Entry(ItemMenuBuilder.Build(Item(Song), new ItemPlace.Plain(), SignedIn), AddToPlaylist).SignInReasonKey);
    }

    [Theory]
    [InlineData(Like, StringKeys.SignInToLikeSongs)]
    [InlineData(LikeAll, StringKeys.SignInToLikeSongs)]
    [InlineData(DislikeAll, StringKeys.SignInToDislikeSongs)]
    [InlineData(Edit, StringKeys.SignInToEditPlaylists)]
    [InlineData(RemoveFromPlaylist, StringKeys.SignInToEditPlaylists)]
    [InlineData(RemoveFromHistory, StringKeys.SignInToManageYourHistory)]
    [InlineData(SaveToLibrary, StringKeys.SignInToSaveToYourLibrary)]
    [InlineData(RemoveFromLibrary, StringKeys.SignInToSaveToYourLibrary)]
    [InlineData(AddToPlaylist, StringKeys.SignInToAddSongsToPlaylists)]
    public void EveryAccountActionSaysWhyToSignIn(ItemAction action, string expected) => Assert.Equal(expected, action.SignInReasonKey());

    [Fact]
    public void SeveralArtistsOpenASubmenuAndOneDoesNot()
    {
        ItemMenuEntry several = Entry(ItemMenuBuilder.Build(Item(Song), new ItemPlace.Plain(), SignedIn), GoToArtist);
        Assert.Equal(["A", "B"], several.Submenu.Select(entry => entry.Target?.Name));
        Assert.All(several.Submenu, entry => Assert.Equal(GoToArtist, entry.Action));
        Assert.Null(several.Target);

        Track solo = Song with { Artists = [new ItemRef("A", "UC1")] };
        ItemMenuEntry one = Entry(ItemMenuBuilder.Build(Item(solo), new ItemPlace.Plain(), SignedIn), GoToArtist);
        Assert.Empty(one.Submenu);
        Assert.Equal("UC1", one.Target?.BrowseId);
        Assert.Equal("MPREb1", Entry(ItemMenuBuilder.Build(Item(solo), new ItemPlace.Plain(), SignedIn), GoToAlbum).Target?.BrowseId);
    }

    [Fact]
    public void RemovingAPlaylistStandsApartInTheSidebar()
    {
        IReadOnlyList<ItemMenuEntry> menu = ItemMenuBuilder.Build(Playlist, new ItemPlace.SidebarPlaylist(true), SignedIn);
        Assert.Equal(DeletePlaylist, Assert.Single(menu, entry => entry.StartsGroup).Action);
        Assert.True(Entry(menu, DeletePlaylist).IsDestructive);
    }

    [Fact]
    public void TheBarsMenuAddsThePlayerPageAfterTheSongsActions()
    {
        IReadOnlyList<ItemMenuEntry> menu = ItemMenuBuilder.BuildForPlayerBar(Item(Song), SignedIn, new PlayerBarMenuState());
        Assert.Equal([StartRadio, AddToPlaylist, GoToAlbum, GoToArtist, CopyLink, Share, OpenPlayerPage], menu.Select(entry => entry.Action));
    }

    [Fact]
    public void ACompactBarMovesRepeatAndShuffleIntoTheMenu()
    {
        IReadOnlyList<ItemMenuEntry> menu = ItemMenuBuilder.BuildForPlayerBar(
            item: null, SignedIn, new PlayerBarMenuState(IsCompact: true, RepeatValueKey: StringKeys.One, IsShuffled: true));
        Assert.Equal([OpenPlayerPage, Repeat, ToggleShuffle], menu.Select(entry => entry.Action));
        Assert.True(Entry(menu, Repeat).StartsGroup);
        Assert.Equal(StringKeys.One, Entry(menu, Repeat).ValueKey);
        Assert.True(Entry(menu, ToggleShuffle).IsChecked);
    }

    [Fact]
    public void WhileAnotherTrackStartsTheBarOffersOnlyToCancelAHeldStart()
    {
        IReadOnlyList<ItemMenuEntry> pending = ItemMenuBuilder.BuildForPlayerBar(
            Item(Song), SignedIn, new PlayerBarMenuState(IsPending: true, CanCancelHeldStart: true));
        ItemMenuEntry only = Assert.Single(pending);
        Assert.Equal(CancelHeldStart, only.Action);
        Assert.False(only.StartsGroup);
        Assert.True(ItemMenuBuilder.BuildForPlayerBar(Item(Song), SignedIn, new PlayerBarMenuState(CanCancelHeldStart: true))[^1].StartsGroup);
    }

    /// <summary>An action added without a text would show its key.</summary>
    [Fact]
    public void EveryActionHasAText() =>
        Assert.All(Enum.GetValues<ItemAction>(), action => Assert.False(string.IsNullOrEmpty(action.TextKey())));

    private static MusicItem.TrackItem Item(Track track) => new(track);

    private static ItemMenuEntry Entry(IReadOnlyList<ItemMenuEntry> menu, ItemAction action) => menu.Single(entry => entry.Action == action);
}
