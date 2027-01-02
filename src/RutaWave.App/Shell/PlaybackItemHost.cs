using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.App.Platform;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Shell;
using Windows.Foundation;

namespace RutaWave.App.Shell;

/// <summary>Connects the cards and rows of every page to playback and navigation, and opens the one menu of an item.</summary>
internal sealed class PlaybackItemHost : IItemHost
{
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly ShellViewModel _shell;
    private readonly NavigationModel _navigation;
    private readonly GuestPrompt _guestPrompt;
    private readonly ToastCenter _toasts;
    private readonly Action<string, Uri> _share;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private bool _isChangePending;

    /// <param name="share">Opens the Windows share dialog with a title and an address.</param>
    public PlaybackItemHost(
        NowPlayingViewModel nowPlaying, ShellViewModel shell, GuestPrompt guestPrompt, ToastCenter toasts, Action<string, Uri> share, IStrings strings)
    {
        _nowPlaying = nowPlaying;
        _shell = shell;
        _navigation = shell.Navigation;
        _guestPrompt = guestPrompt;
        _toasts = toasts;
        _share = share;
        Strings = strings;
        nowPlaying.PropertyChanged += OnNowPlayingChanged;
    }

    public event EventHandler? Changed;

    public IStrings Strings { get; }

    public bool IsSignedIn => _nowPlaying.IsSignedIn;

    public bool IsPaused => _nowPlaying.Player.IsPaused;

    public bool CanEditQueue => _nowPlaying.CanEditQueue;

    public void Close() => _nowPlaying.PropertyChanged -= OnNowPlayingChanged;

    public bool IsPlaying(MusicItem item) => _nowPlaying.IsPlaying(item);

    public bool IsPending(MusicItem item) => _nowPlaying.IsPending(item);

    public Rating? RatingOf(Track track) => _nowPlaying.RatingOf(track);

    public void Play(MusicItem item)
    {
        if (item is MusicItem.TrackItem { Value: { IsAvailable: true } track })
        {
            _nowPlaying.NoteStartingRating(RatingOf(track), track.VideoId);
        }

        _nowPlaying.Play(item);
    }

    public void StartRadio(Track track)
    {
        if (track.IsAvailable)
        {
            _nowPlaying.NoteStartingRating(RatingOf(track), track.VideoId);
            _nowPlaying.StartRadio(track);
        }
    }

    public void StartRadio(MusicItem item) => _nowPlaying.StartRadio(item);

    public void Shuffle(MusicItem item) => _nowPlaying.Shuffle(item);

    public bool AllowsAccountAction(FrameworkElement anchor, string reasonKey) => _guestPrompt.Allows(anchor, reasonKey);

    public void Activate(MusicItem item)
    {
        if (item.ToRoute() is { } route)
        {
            _navigation.Push(route);
        }
        else
        {
            Play(item);
        }
    }

    public void Open(BrowseTarget target) => _navigation.Push(target.ToRoute());

    public void Rate(FrameworkElement anchor, Track track, Rating rating)
    {
        if (AllowsAccountAction(anchor, rating == Rating.Like ? StringKeys.SignInToLikeSongs : StringKeys.SignInToDislikeSongs))
        {
            _nowPlaying.Rate(track.VideoId, RatingOf(track) == rating ? Rating.Indifferent : rating);
        }
    }

    public void Enqueue(IReadOnlyList<VideoId> songs, bool playNext) => _nowPlaying.Enqueue(songs, playNext);

    public void AddToPlaylist(FrameworkElement anchor, IReadOnlyList<VideoId> songs, Point? position = null)
    {
        if (songs.Count > 0 && AllowsAccountAction(anchor, StringKeys.SignInToAddSongsToPlaylists))
        {
            new AddToPlaylistFlyout(songs, _shell.Sidebar, _navigation, Strings).ShowAt(anchor, position);
        }
    }

    // The menu of a playlist in the library says "Remove" only once its owner is known.
    public void Prepare(MusicItem item)
    {
        if (item is MusicItem.PlaylistItem { Value.BrowseId: var browseId } && _shell.Sidebar.Lists(browseId)
            && _shell.Sidebar.OwnershipOf(browseId) is null)
        {
            _ = _shell.Sidebar.ResolveOwnershipAsync(browseId);
        }
    }

    public void ShowMenu(FrameworkElement anchor, MusicItem item, MenuRequest? request = null)
    {
        request ??= new MenuRequest();
        ItemPlace place = request.Place ?? new ItemPlace.Plain();
        ItemMenuContext context = new(IsSignedIn, CanEditQueue, LibraryToggleOf(item));
        MenuFlyout menu = ItemMenuFlyout.Make(
            ItemMenuBuilder.Build(item, place, context), Strings, entry => Perform(entry, anchor, item, request));
        ItemMenuFlyout.Show(menu, anchor, request);
    }

    /// <summary>The ⋯ menu of the player bar: the actions of the playing track and the bar's own.</summary>
    /// <param name="onBarAction">Opens the player page, changes the modes and cancels a held start.</param>
    public void ShowPlayerBarMenu(FrameworkElement anchor, MusicItem? item, PlayerBarMenuState state, Action<ItemAction> onBarAction)
    {
        MenuRequest request = new(
            new ItemPlace.PlayerBar(), onBarAction, Placement: Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Top);
        MenuFlyout menu = ItemMenuFlyout.Make(
            ItemMenuBuilder.BuildForPlayerBar(item, new ItemMenuContext(IsSignedIn, CanEditQueue), state),
            Strings,
            entry => Perform(entry, anchor, item, request));
        ItemMenuFlyout.Show(menu, anchor, request);
    }

    private LibraryToggle? LibraryToggleOf(MusicItem item) => item switch
    {
        MusicItem.PlaylistItem { Value.BrowseId: var id } =>
            ItemActions.LibraryToggleOf(item, _shell.Sidebar.Lists(id), _shell.Sidebar.OwnershipOf(id)),
        MusicItem.AlbumItem { Value.BrowseId: var id } => ItemActions.LibraryToggleOf(
            item, _shell.Browse.AlbumOverrides.TryGetValue(id, out bool isSaved) ? isSaved : _shell.Browse.Library.ContainsAlbum(id), isOwned: null),
        _ => null,
    };

    private void Perform(ItemMenuEntry entry, FrameworkElement anchor, MusicItem? item, MenuRequest request)
    {
        if (entry.SignInReasonKey is { } reason && !AllowsAccountAction(anchor, reason))
        {
            return;
        }

        if (item is null || ItemActions.IsHandledByHost(entry.Action, request.Place ?? new ItemPlace.Plain()))
        {
            request.OnHostAction?.Invoke(entry.Action);
            return;
        }

        switch (entry.Action)
        {
            case ItemAction.Play:
                Play(item);
                break;
            case ItemAction.PlayNext or ItemAction.AddToQueue:
                _nowPlaying.Enqueue(item, playNext: entry.Action == ItemAction.PlayNext);
                break;
            case ItemAction.StartRadio:
                StartRadio(item);
                break;
            case ItemAction.Shuffle:
                Shuffle(item);
                break;
            case ItemAction.Open:
                Activate(item);
                break;
            case ItemAction.AddToPlaylist when item is MusicItem.TrackItem { Value.VideoId: var song }:
                AddToPlaylist(anchor, [song], request.Position);
                break;
            case ItemAction.GoToAlbum when entry.Target?.BrowseId is { } album:
                _navigation.Push(new Route.Album(album));
                break;
            case ItemAction.GoToArtist when entry.Target?.BrowseId is { } artist:
                _navigation.Push(new Route.Artist(artist));
                break;
            case ItemAction.Like when item is MusicItem.TrackItem { Value.VideoId: var song }:
                _nowPlaying.Rate(song, Rating.Like);
                break;
            case ItemAction.CopyLink when item.ShareUrl() is { } url:
                LinkClipboard.Copy(url, _toasts, Strings);
                break;
            case ItemAction.Share when item.ShareUrl() is { } url:
                _share(item.CardTitle(), url);
                break;
            case ItemAction.SaveToLibrary or ItemAction.RemoveFromLibrary:
                _ = _shell.Browse.SetSavedAsync(item, isSaved: entry.Action == ItemAction.SaveToLibrary);
                break;
            default:
                request.OnHostAction?.Invoke(entry.Action);
                break;
        }
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        bool isShown = e.PropertyName is nameof(NowPlayingViewModel.Song) or nameof(NowPlayingViewModel.PendingItem)
            or nameof(NowPlayingViewModel.IsStartHeld) or nameof(NowPlayingViewModel.ShowsPlay)
            or nameof(NowPlayingViewModel.RowRatings) or nameof(NowPlayingViewModel.LikeRating)
            or nameof(NowPlayingViewModel.CanEditQueue) or nameof(NowPlayingViewModel.QueueSongs);
        // One event of the player changes several of these, and every shown item reads all of them again.
        if (isShown && !_isChangePending)
        {
            _isChangePending = _dispatcher.TryEnqueue(() =>
            {
                _isChangePending = false;
                Changed?.Invoke(this, EventArgs.Empty);
            });
        }
    }
}
