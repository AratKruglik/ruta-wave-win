using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Components;

/// <param name="Library">What the card may do about the library, see <see cref="ItemActions.LibraryToggleOf"/>.</param>
public sealed record ItemMenuContext(bool IsSignedIn, bool CanEditQueue, LibraryToggle? Library = null);

/// <param name="IsPending">Another track is starting, and the bar does not show the playing one.</param>
/// <param name="RepeatValueKey">A <see cref="StringKeys"/> key.</param>
public sealed record PlayerBarMenuState(
    bool IsPending = false,
    bool IsCompact = false,
    bool CanCancelHeldStart = false,
    string RepeatValueKey = StringKeys.Off,
    bool IsShuffled = false);

/// <summary>One line of a menu, without a view.</summary>
/// <param name="StartsGroup">A separator comes before it.</param>
/// <param name="SignInReasonKey">Set for a guest: the click asks to sign in and does nothing else.</param>
/// <param name="ValueKey">A <see cref="StringKeys"/> key shown at the end of the line.</param>
/// <param name="IsChecked"><see langword="null"/> for a line that is no switch.</param>
/// <param name="Target">The album or artist to open.</param>
/// <param name="Submenu">One line for each artist, named by its <paramref name="Target"/>.</param>
public sealed record ItemMenuEntry(
    ItemAction Action,
    bool IsEnabled = true,
    bool StartsGroup = false,
    string? SignInReasonKey = null,
    string? ValueKey = null,
    bool? IsChecked = null,
    ItemRef? Target = null,
    EquatableList<ItemMenuEntry> Submenu = default)
{
    public string TextKey => Action.TextKey();

    /// <summary>A key of the app's icon dictionary.</summary>
    public string? IconKey => Action.IconKey();

    public bool IsDestructive => Action is ItemAction.RemoveFromPlaylist or ItemAction.RemoveFromHistory or ItemAction.RemoveFromQueue
        or ItemAction.DeletePlaylist;
}

/// <summary>The one source of every ⋯ menu and right click. The view turns the lines into a flyout and carries the actions out.</summary>
public static class ItemMenuBuilder
{
    public static IReadOnlyList<ItemMenuEntry> Build(MusicItem item, ItemPlace place, ItemMenuContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        List<ItemMenuEntry> entries =
        [
            .. ItemActions.For(item, place, place is ItemPlace.Plain ? context.Library : null).Select(action => Entry(action, item, context)),
        ];
        if (place is ItemPlace.SidebarPlaylist { IsOwned: var isOwned }
            && item is MusicItem.PlaylistItem { Value.BrowseId: not Route.LikedMusicBrowseId })
        {
            entries.Add(new ItemMenuEntry(
                isOwned switch
                {
                    true => ItemAction.DeletePlaylist,
                    false => ItemAction.RemovePlaylist,
                    null => ItemAction.RemoveOrDeletePlaylist,
                },
                StartsGroup: true));
        }

        return entries;
    }

    /// <param name="item">What plays; <see langword="null"/> before the first track and during an ad.</param>
    public static IReadOnlyList<ItemMenuEntry> BuildForPlayerBar(MusicItem? item, ItemMenuContext context, PlayerBarMenuState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        List<ItemMenuEntry> entries = [];
        if (!state.IsPending)
        {
            if (item is not null)
            {
                entries.AddRange(Build(item, new ItemPlace.PlayerBar(), context));
            }

            entries.Add(new ItemMenuEntry(ItemAction.OpenPlayerPage));
            if (state.IsCompact)
            {
                entries.Add(new ItemMenuEntry(ItemAction.Repeat, StartsGroup: true, ValueKey: state.RepeatValueKey));
                entries.Add(new ItemMenuEntry(ItemAction.ToggleShuffle, IsChecked: state.IsShuffled));
            }
        }

        if (state.CanCancelHeldStart)
        {
            entries.Add(new ItemMenuEntry(ItemAction.CancelHeldStart, StartsGroup: entries.Count > 0));
        }

        return entries;
    }

    /// <summary>A <see cref="StringKeys"/> key.</summary>
    public static string TextKey(this ItemAction action) => action switch
    {
        ItemAction.Play => StringKeys.Play,
        ItemAction.PlayNext => StringKeys.PlayNext,
        ItemAction.AddToQueue => StringKeys.AddToQueue,
        ItemAction.StartRadio => StringKeys.StartRadio,
        ItemAction.Shuffle or ItemAction.ToggleShuffle => StringKeys.Shuffle,
        ItemAction.Open => StringKeys.Open,
        ItemAction.AddToPlaylist => StringKeys.AddToPlaylistEllipsis,
        ItemAction.GoToAlbum => StringKeys.GoToAlbum,
        ItemAction.GoToArtist => StringKeys.GoToArtist,
        ItemAction.Like => StringKeys.Like,
        ItemAction.CopyLink => StringKeys.CopyLink,
        ItemAction.Share => StringKeys.Share,
        ItemAction.RemoveFromPlaylist => StringKeys.RemoveFromPlaylist,
        ItemAction.RemoveFromHistory => StringKeys.RemoveFromHistory,
        ItemAction.RemoveFromQueue => StringKeys.RemoveFromQueue,
        ItemAction.Edit => StringKeys.EditPlaylistEllipsis,
        ItemAction.LikeAll => StringKeys.LikeAll,
        ItemAction.DislikeAll => StringKeys.DislikeAll,
        ItemAction.SaveToLibrary => StringKeys.SaveToLibrary,
        ItemAction.RemoveFromLibrary or ItemAction.RemovePlaylist => StringKeys.RemoveFromLibrary,
        ItemAction.DeletePlaylist => StringKeys.DeletePlaylistEllipsis,
        ItemAction.RemoveOrDeletePlaylist => StringKeys.RemoveFromLibraryOrDeleteEllipsis,
        ItemAction.OpenPlayerPage => StringKeys.OpenPlayerPage,
        ItemAction.Repeat => StringKeys.Repeat,
        ItemAction.CancelHeldStart => StringKeys.DontPlayAfterTheCall,
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    internal static string? IconKey(this ItemAction action) => action switch
    {
        ItemAction.Play => "IconPlayGlyph",
        ItemAction.PlayNext => "IconNextGlyph",
        ItemAction.AddToQueue => "IconBulletedListGlyph",
        ItemAction.StartRadio => "IconRadioPathData",
        ItemAction.Shuffle => "IconShuffleGlyph",
        ItemAction.AddToPlaylist => "IconAddGlyph",
        ItemAction.GoToAlbum => "IconMusicNotePathData",
        ItemAction.GoToArtist => "IconContactGlyph",
        ItemAction.Like or ItemAction.LikeAll => "IconLikeGlyph",
        ItemAction.DislikeAll => "IconDislikeGlyph",
        ItemAction.CopyLink => "IconLinkGlyph",
        ItemAction.Share => "IconShareGlyph",
        ItemAction.Edit => "IconEditGlyph",
        ItemAction.RemoveFromPlaylist or ItemAction.RemoveFromHistory or ItemAction.RemoveFromQueue => "IconRemoveGlyph",
        ItemAction.SaveToLibrary => "IconBookmarkPathData",
        ItemAction.RemoveFromLibrary or ItemAction.RemovePlaylist => "IconBookmarkFilledPathData",
        ItemAction.DeletePlaylist or ItemAction.RemoveOrDeletePlaylist => "IconDeleteGlyph",
        ItemAction.OpenPlayerPage => "IconChevronUpGlyph",
        ItemAction.Repeat => "IconRepeatAllGlyph",
        _ => null,
    };

    private static ItemMenuEntry Entry(ItemAction action, MusicItem item, ItemMenuContext context)
    {
        bool changesQueue = action is ItemAction.PlayNext or ItemAction.AddToQueue or ItemAction.RemoveFromQueue;
        ItemMenuEntry entry = new(
            action,
            IsEnabled: !changesQueue || context.CanEditQueue,
            SignInReasonKey: action.RequiresAccount() && !context.IsSignedIn ? action.SignInReasonKey() : null);
        if (item is not MusicItem.TrackItem { Value: var song })
        {
            return entry;
        }

        switch (action)
        {
            case ItemAction.GoToAlbum:
                return entry with { Target = song.Album };
            case ItemAction.GoToArtist:
                IReadOnlyList<ItemRef> artists = song.NavigableArtists();
                return artists.Count == 1
                    ? entry with { Target = artists[0] }
                    : entry with { Submenu = new EquatableList<ItemMenuEntry>(artists.Select(artist => new ItemMenuEntry(action, Target: artist))) };
            default:
                return entry;
        }
    }
}
