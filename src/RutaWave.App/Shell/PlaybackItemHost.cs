using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.App.Shell;

/// <summary>Connects the cards and rows of every page to playback and navigation. Selection and the menus are row 4.11.</summary>
internal sealed class PlaybackItemHost : IItemHost
{
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly NavigationModel _navigation;
    private readonly GuestPrompt _guestPrompt;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private bool _isChangePending;

    public PlaybackItemHost(NowPlayingViewModel nowPlaying, NavigationModel navigation, GuestPrompt guestPrompt, IStrings strings)
    {
        _nowPlaying = nowPlaying;
        _navigation = navigation;
        _guestPrompt = guestPrompt;
        Strings = strings;
        nowPlaying.PropertyChanged += OnNowPlayingChanged;
    }

    public event EventHandler? Changed;

    public IStrings Strings { get; }

    public bool IsSignedIn => _nowPlaying.IsSignedIn;

    public bool IsPaused => _nowPlaying.Player.IsPaused;

    public void Close() => _nowPlaying.PropertyChanged -= OnNowPlayingChanged;

    public bool IsPlaying(MusicItem item) => _nowPlaying.IsPlaying(item);

    public bool IsPending(MusicItem item) => _nowPlaying.IsPending(item);

    public Rating? RatingOf(Track track) => _nowPlaying.RatingOf(track);

    public bool? IsSelected(Track track) => null;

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

    public void ToggleSelection(Track track)
    {
    }

    public void ShowMenu(FrameworkElement anchor, MusicItem item)
    {
        MenuFlyout menu = new();
        menu.Items.Add(new MenuFlyoutItem { Text = Strings.GetString(StringKeys.ComingSoon), IsEnabled = false });
        menu.ShowAt(anchor);
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        bool isShown = e.PropertyName is nameof(NowPlayingViewModel.Song) or nameof(NowPlayingViewModel.PendingItem)
            or nameof(NowPlayingViewModel.IsStartHeld) or nameof(NowPlayingViewModel.ShowsPlay)
            or nameof(NowPlayingViewModel.RowRatings) or nameof(NowPlayingViewModel.LikeRating);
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
