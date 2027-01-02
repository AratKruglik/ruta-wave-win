using System.ComponentModel;
using RutaWave.AppSettings;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>
/// The page over the content that the player bar opens (macOS <c>PlayerPage</c>). <see cref="NavigationModel"/> knows whether it is open
/// and on which tab.
/// </summary>
public sealed class PlayerPageViewModel : IDisposable
{
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly NavigationModel _navigation;

    public PlayerPageViewModel(
        NowPlayingViewModel nowPlaying, NavigationModel navigation, TrackTabsModel tabs, Preferences preferences, TimeProvider? timeProvider = null)
    {
        _nowPlaying = nowPlaying;
        _navigation = navigation;
        UpNext = new UpNextViewModel(nowPlaying, navigation, timeProvider);
        Lyrics = new LyricsViewModel(nowPlaying, tabs, preferences, timeProvider);
        Related = new RelatedViewModel(nowPlaying, tabs);
        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        navigation.PropertyChanged += OnNavigationChanged;
        LeaveMissingLyrics();
    }

    public UpNextViewModel UpNext { get; }

    public LyricsViewModel Lyrics { get; }

    public RelatedViewModel Related { get; }

    /// <summary>The page is open or still slides away.</summary>
    public bool IsVisible
    {
        get;
        set
        {
            field = value;
            UpNext.IsPageVisible = value;
            ShowTab();
        }
    }

    /// <summary>The cover in its column: a square up to <paramref name="max"/>, or 16:9 as wide for a video.</summary>
    public static (double Width, double Height) ArtworkSize(double width, double height, bool isVideo, double max)
    {
        double side = Math.Max(Math.Min(Math.Min(width, height), max), 0);
        return (side, isVideo ? side * 9 / 16 : side);
    }

    public bool IsEnabled(PlayerPageTab tab) => tab != PlayerPageTab.Lyrics || !_nowPlaying.IsLyricsUnavailable;

    public void SelectTab(PlayerPageTab tab)
    {
        if (IsEnabled(tab))
        {
            _navigation.PlayerPageTab = tab;
        }
    }

    public void Close() => _navigation.IsPlayerPagePresented = false;

    /// <summary>Esc clears the selection first and closes the page after that. False when the page is not open.</summary>
    public bool Escape()
    {
        if (!_navigation.IsPlayerPagePresented)
        {
            return false;
        }

        if (UpNext.Selection.Count > 0)
        {
            UpNext.Selection.Clear();
        }
        else
        {
            Close();
        }

        return true;
    }

    public void Dispose()
    {
        _nowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _navigation.PropertyChanged -= OnNavigationChanged;
        UpNext.Dispose();
        Lyrics.Dispose();
        Related.Dispose();
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NowPlayingViewModel.IsLyricsUnavailable))
        {
            LeaveMissingLyrics();
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NavigationModel.PlayerPageTab) or nameof(NavigationModel.IsPlayerPagePresented))
        {
            UpNext.Selection.Clear();
            ShowTab();
        }
    }

    private void ShowTab()
    {
        Lyrics.IsShown = IsVisible && _navigation.PlayerPageTab == PlayerPageTab.Lyrics;
        Related.IsShown = IsVisible && _navigation.PlayerPageTab == PlayerPageTab.Related;
    }

    private void LeaveMissingLyrics()
    {
        if (!IsEnabled(_navigation.PlayerPageTab))
        {
            _navigation.PlayerPageTab = PlayerPageTab.UpNext;
        }
    }
}
