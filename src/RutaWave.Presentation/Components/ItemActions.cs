using RutaWave.Music.Catalog;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Components;

/// <summary>Where an item's menu opens.</summary>
public abstract record ItemPlace
{
    private ItemPlace() { }

    public sealed record Plain : ItemPlace;

    public sealed record OwnPlaylistRow : ItemPlace;

    public sealed record HistoryRow : ItemPlace;

    public sealed record QueueRow : ItemPlace;

    public sealed record PlayerBar : ItemPlace;

    /// <param name="IsOwned"><see langword="null"/> while the owner is unknown.</param>
    public sealed record SidebarPlaylist(bool? IsOwned) : ItemPlace;

    public sealed record EntityHeader(bool IsOwned, bool IsFiltered = false) : ItemPlace;
}

public enum ItemAction
{
    Play,
    PlayNext,
    AddToQueue,
    StartRadio,
    Shuffle,
    Open,
    AddToPlaylist,
    GoToAlbum,
    GoToArtist,
    Like,
    CopyLink,
    Share,
    RemoveFromPlaylist,
    RemoveFromHistory,
    RemoveFromQueue,
    Edit,
    LikeAll,
    DislikeAll,
    SaveToLibrary,
    RemoveFromLibrary,

    /// <summary>A playlist of the user's own, in the sidebar.</summary>
    DeletePlaylist,

    /// <summary>A playlist of someone else, in the sidebar.</summary>
    RemovePlaylist,

    /// <summary>A playlist in the sidebar whose owner is asked for first.</summary>
    RemoveOrDeletePlaylist,

    OpenPlayerPage,
    Repeat,
    ToggleShuffle,
    CancelHeldStart,
}

public enum LibraryToggle
{
    Save,
    Remove,
}

/// <summary>Which actions an item has in each place (docs/01-porting-map.md §9.11).</summary>
public static class ItemActions
{
    public static IReadOnlyList<ItemAction> For(MusicItem item, ItemPlace place, LibraryToggle? library = null)
    {
        List<ItemAction> actions = item switch
        {
            MusicItem.TrackItem { Value: var song } => SongActions(song, place),
            MusicItem.AlbumItem or MusicItem.PlaylistItem => CollectionActions(place, library),
            MusicItem.ArtistItem => place is ItemPlace.EntityHeader ? [] : [ItemAction.Open, ItemAction.Shuffle, ItemAction.StartRadio],
            MusicItem.LinkItem => [ItemAction.Open],
            MusicItem.PodcastItem => [ItemAction.Open, ItemAction.Play],
            MusicItem.EpisodeItem { Value.IsAvailable: var isAvailable } => isAvailable ? [ItemAction.Play] : [],
            _ => throw new ArgumentOutOfRangeException(nameof(item)),
        };
        if (item.ShareUrl() is not null)
        {
            // The header has a button for the link.
            actions.AddRange(place is ItemPlace.EntityHeader ? [ItemAction.Share] : [ItemAction.CopyLink, ItemAction.Share]);
        }

        return actions;
    }

    /// <summary>Whether the list that owns the menu carries the action out. Play next is the list's only at a queue row.</summary>
    public static bool IsHandledByHost(ItemAction action, ItemPlace place) => action switch
    {
        ItemAction.RemoveFromPlaylist or ItemAction.RemoveFromHistory or ItemAction.RemoveFromQueue
            or ItemAction.Edit or ItemAction.LikeAll or ItemAction.DislikeAll
            or ItemAction.DeletePlaylist or ItemAction.RemovePlaylist or ItemAction.RemoveOrDeletePlaylist => true,
        ItemAction.PlayNext => place is ItemPlace.QueueRow,
        _ => false,
    };

    /// <summary>
    /// What a card may do about the library. Liked music, episodes for later, mixes and the user's own playlists have no entry to
    /// save, and a saved playlist is removed only once it is known to be someone else's.
    /// </summary>
    /// <param name="isOwned"><see langword="null"/> while the owner is unknown.</param>
    public static LibraryToggle? LibraryToggleOf(MusicItem item, bool isSaved, bool? isOwned)
    {
        switch (item)
        {
            case MusicItem.AlbumItem { Value.PlayTarget.PlaylistId: not null }:
                return isSaved ? LibraryToggle.Remove : LibraryToggle.Save;
            case MusicItem.PlaylistItem { Value.BrowseId: var id }:
                if (id == Route.LikedMusicBrowseId || isOwned == true || Starts(id, "VLSE") || Starts(id, "RD")
                    || (Starts(id, "VLRD") && !Starts(id, "VLRDCLAK")))
                {
                    return null;
                }

                return !isSaved ? LibraryToggle.Save : isOwned == false ? LibraryToggle.Remove : null;
            default:
                return null;
        }
    }

    public static bool RequiresAccount(this ItemAction action) => action is ItemAction.AddToPlaylist or ItemAction.Like
        or ItemAction.RemoveFromPlaylist or ItemAction.RemoveFromHistory or ItemAction.Edit or ItemAction.LikeAll
        or ItemAction.DislikeAll or ItemAction.SaveToLibrary or ItemAction.RemoveFromLibrary;

    public static string SignInReasonKey(this ItemAction action) => action switch
    {
        ItemAction.Like or ItemAction.LikeAll => StringKeys.SignInToLikeSongs,
        ItemAction.DislikeAll => StringKeys.SignInToDislikeSongs,
        ItemAction.Edit or ItemAction.RemoveFromPlaylist => StringKeys.SignInToEditPlaylists,
        ItemAction.RemoveFromHistory => StringKeys.SignInToManageYourHistory,
        ItemAction.SaveToLibrary or ItemAction.RemoveFromLibrary => StringKeys.SignInToSaveToYourLibrary,
        _ => StringKeys.SignInToAddSongsToPlaylists,
    };

    /// <summary>The artists with a page, each page once.</summary>
    public static IReadOnlyList<ItemRef> NavigableArtists(this Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return [.. track.Artists.Where(artist => artist.BrowseId is not null).DistinctBy(artist => artist.BrowseId)];
    }

    /// <summary><see langword="null"/> without a public page: Liked music, a link, an album without an audio playlist.</summary>
    public static Uri? ShareUrl(this MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value.VideoId.RawValue: var id } => PlaylistLink.WatchUrl(id),
        MusicItem.EpisodeItem { Value.VideoId.RawValue: var id } => PlaylistLink.WatchUrl(id),
        MusicItem.AlbumItem { Value.PlayTarget.PlaylistId: { } id } => PlaylistLink.ListUrl(id.RawValue),
        MusicItem.PlaylistItem { Value.BrowseId: var id } => PlaylistLink.ShareUrl(id),
        MusicItem.ArtistItem { Value.BrowseId: var id } => new Uri("https://music.youtube.com/channel/" + Uri.EscapeDataString(id)),
        MusicItem.PodcastItem { Value.BrowseId: var id } => new Uri("https://music.youtube.com/browse/" + Uri.EscapeDataString(id)),
        _ => null,
    };

    private static List<ItemAction> SongActions(Track song, ItemPlace place)
    {
        List<ItemAction> actions = [];
        bool canQueue = song.IsAvailable;
        switch (place)
        {
            case ItemPlace.QueueRow:
                actions.AddRange(canQueue
                    ? [ItemAction.PlayNext, ItemAction.RemoveFromQueue, ItemAction.AddToPlaylist]
                    : [ItemAction.RemoveFromQueue]);
                break;
            case ItemPlace.PlayerBar:
                actions.AddRange([ItemAction.StartRadio, ItemAction.AddToPlaylist]);
                break;
            default:
                if (canQueue)
                {
                    actions.AddRange(
                        [ItemAction.Play, ItemAction.StartRadio, ItemAction.PlayNext, ItemAction.AddToQueue, ItemAction.AddToPlaylist]);
                }

                break;
        }

        if (place is ItemPlace.OwnPlaylistRow)
        {
            actions.Add(ItemAction.RemoveFromPlaylist);
        }

        if (place is ItemPlace.HistoryRow)
        {
            actions.Add(ItemAction.RemoveFromHistory);
        }

        if (song.Album?.BrowseId is not null)
        {
            actions.Add(ItemAction.GoToAlbum);
        }

        if (song.NavigableArtists().Count > 0)
        {
            actions.Add(ItemAction.GoToArtist);
        }

        if (place is ItemPlace.QueueRow)
        {
            actions.Add(ItemAction.Like);
        }

        return actions;
    }

    private static List<ItemAction> CollectionActions(ItemPlace place, LibraryToggle? library)
    {
        switch (place)
        {
            case ItemPlace.EntityHeader header:
                List<ItemAction> actions = [ItemAction.PlayNext, ItemAction.AddToQueue];
                if (!header.IsFiltered)
                {
                    actions.AddRange([ItemAction.LikeAll, ItemAction.DislikeAll]);
                }

                if (header.IsOwned)
                {
                    actions.Add(ItemAction.Edit);
                }

                return actions;
            case ItemPlace.SidebarPlaylist:
                return [ItemAction.Play, ItemAction.Shuffle, ItemAction.PlayNext, ItemAction.AddToQueue];
            default:
                List<ItemAction> card = [ItemAction.Open, ItemAction.Play, ItemAction.StartRadio, ItemAction.PlayNext, ItemAction.AddToQueue];
                if (library is { } toggle)
                {
                    card.Add(toggle == LibraryToggle.Save ? ItemAction.SaveToLibrary : ItemAction.RemoveFromLibrary);
                }

                return card;
        }
    }

    private static bool Starts(string id, string prefix) => id.StartsWith(prefix, StringComparison.Ordinal);
}
