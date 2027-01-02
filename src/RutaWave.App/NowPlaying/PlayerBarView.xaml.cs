using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using RutaWave.App.Components;
using RutaWave.App.Shell;
using RutaWave.App.Theme;
using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using Windows.ApplicationModel.DataTransfer;

namespace RutaWave.App.NowPlaying;

/// <summary>
/// The floating bar at the bottom of the window (macOS <c>PlayerBar</c>). Everything shown follows
/// <see cref="NowPlayingViewModel"/>; the player page it opens comes with row 4.12.
/// </summary>
public sealed partial class PlayerBarView : UserControl
{
    private static readonly string WidestTimeText = $"{TimeText.FormatTime(36_000)} / {TimeText.FormatRemaining(0, 36_000)}";

    private NowPlayingViewModel _nowPlaying = null!;
    private NavigationModel _navigation = null!;
    private Preferences _preferences = null!;
    private PlaybackItemHost _items = null!;
    private GuestPrompt _guestPrompt = null!;
    private IStrings _strings = null!;
    private PlayerBarContent? _content;
    private bool _isCompact;

    public PlayerBarView()
    {
        InitializeComponent();
        Tapped += OnTapped;
        // A mouse click leaves the focus where it was, so Space keeps playing and pausing.
        foreach (ButtonBase button in new ButtonBase[]
        {
            PreviousButton, PlayButton, NextButton, TimeButton, RepeatButton, ShuffleButton, ArtworkButton, TitleButton,
            LikeButton, DislikeButton, MoreButton, UpNextButton, LyricsButton, PageButton,
        })
        {
            button.AllowFocusOnInteraction = false;
        }
    }

    internal void Attach(
        NowPlayingViewModel nowPlaying,
        NavigationModel navigation,
        Preferences preferences,
        PlaybackItemHost items,
        GuestPrompt guestPrompt,
        IStrings strings)
    {
        _items = items;
        _nowPlaying = nowPlaying;
        _navigation = navigation;
        _preferences = preferences;
        _guestPrompt = guestPrompt;
        _strings = strings;

        SetLabel(PreviousButton, StringKeys.Previous);
        SetLabel(NextButton, StringKeys.Next);
        SetLabel(RepeatButton, StringKeys.Repeat);
        SetLabel(ShuffleButton, StringKeys.Shuffle);
        SetLabel(ArtworkButton, StringKeys.OpenPlayerPage);
        SetLabel(LikeButton, StringKeys.Like);
        SetLabel(DislikeButton, StringKeys.Dislike);
        SetLabel(MoreButton, StringKeys.MoreActions);
        SetLabel(UpNextButton, StringKeys.UpNext);
        SetLabel(LyricsButton, StringKeys.Lyrics);
        ToolTipService.SetToolTip(TitleButton, strings.GetString(StringKeys.OpenPlayerPage));
        AutomationProperties.SetName(TimeButton, strings.GetString(StringKeys.PlaybackTime));
        ToolTipService.SetToolTip(TimeButton, strings.GetString(StringKeys.ShowRemainingTime));
        WidestTime.Text = WidestTimeText;
        TimeButton.Status = () => Time.Text;

        AutomationProperties.SetName(Progress, strings.GetString(StringKeys.PlaybackPosition));
        Progress.DescribeValue = (elapsed, duration) => strings.Format(StringKeys.ValueOfValue, elapsed, duration);
        Progress.SeekRequested += (_, seconds) => _nowPlaying.Seek(seconds);
        Progress.SkipRequested += (_, seconds) => _nowPlaying.Skip(seconds);
        Volume.Attach(nowPlaying, strings);

        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        navigation.PropertyChanged += OnNavigationChanged;
        preferences.Changed += OnPreferenceChanged;
        UpdateAll();
    }

    internal void Close()
    {
        _nowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _navigation.PropertyChanged -= OnNavigationChanged;
        _preferences.Changed -= OnPreferenceChanged;
    }

    // ---- Model changes ----

    private void UpdateAll()
    {
        UpdateTime();
        UpdateTransport();
        UpdateModes();
        UpdateContent();
        UpdateRatings();
        UpdateOptions();
    }

    // The time changes four times a second, so it touches nothing but the line and the label.
    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NowPlayingViewModel.Elapsed) or nameof(NowPlayingViewModel.TimeShowsRemaining):
                UpdateTime();
                break;
            case nameof(NowPlayingViewModel.Song) or nameof(NowPlayingViewModel.IsAd):
                UpdateTime();
                UpdateTransport();
                UpdateContent();
                break;
            case nameof(NowPlayingViewModel.ShowsSpinner) or nameof(NowPlayingViewModel.ShowsPlay)
                or nameof(NowPlayingViewModel.IsStarting) or nameof(NowPlayingViewModel.IsStartHeld):
                UpdateTransport();
                UpdateRatings();
                break;
            case nameof(NowPlayingViewModel.PendingItem):
                UpdateContent();
                UpdateRatings();
                break;
            case nameof(NowPlayingViewModel.CurrentDetails):
                UpdateContent();
                break;
            case nameof(NowPlayingViewModel.LikeRating):
                UpdateRatings();
                break;
            case nameof(NowPlayingViewModel.RepeatMode) or nameof(NowPlayingViewModel.IsShuffled):
                UpdateModes();
                break;
            case nameof(NowPlayingViewModel.Volume) or nameof(NowPlayingViewModel.IsMuted):
                Volume.Update();
                break;
            case nameof(NowPlayingViewModel.IsLyricsUnavailable):
                UpdateOptions();
                break;
            case nameof(NowPlayingViewModel.LikePrompt):
                ShowLikePrompt();
                break;
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NavigationModel.IsPlayerPagePresented) or nameof(NavigationModel.PlayerPageTab))
        {
            UpdateOptions();
        }
    }

    private void OnPreferenceChanged(object? sender, string key)
    {
        if (key == Preferences.Keys.ShowDislikeButton)
        {
            UpdateRatings();
        }
    }

    private void UpdateTime()
    {
        double elapsed = _nowPlaying.Elapsed;
        double duration = _nowPlaying.Song?.Duration ?? 0;
        Progress.Update(elapsed, duration, _nowPlaying.IsAd);
        string end = _nowPlaying.TimeShowsRemaining ? TimeText.FormatRemaining(elapsed, duration) : TimeText.FormatTime(duration);
        Time.Text = $"{TimeText.FormatTime(elapsed)} / {end}";
    }

    private void UpdateTransport()
    {
        bool isLoading = _nowPlaying.IsStarting && !_nowPlaying.IsStartHeld;
        SetLabel(PlayButton, isLoading ? StringKeys.Loading : _nowPlaying.ShowsPlay ? StringKeys.Play : StringKeys.Pause);
        PlayIcon.Glyph = AppResources.Get<string>(_nowPlaying.ShowsPlay ? "IconPlayGlyph" : "IconPauseGlyph");
        PlayIcon.Visibility = VisibleIf(!_nowPlaying.ShowsSpinner);
        PlayRing.IsActive = _nowPlaying.ShowsSpinner;
        NextButton.IsEnabled = !_nowPlaying.IsAd;
    }

    private void UpdateModes()
    {
        RepeatMode mode = _nowPlaying.RepeatMode;
        RepeatButton.IsChecked = mode != RepeatMode.Off;
        RepeatIcon.Glyph = AppResources.Get<string>(mode == RepeatMode.One ? "IconRepeatOneGlyph" : "IconRepeatAllGlyph");
        AutomationProperties.SetItemStatus(RepeatButton, _strings.GetString(RepeatValueKey));
        ShuffleButton.IsChecked = _nowPlaying.IsShuffled;
    }

    private string RepeatValueKey => _nowPlaying.RepeatMode switch
    {
        RepeatMode.All => StringKeys.All,
        RepeatMode.One => StringKeys.One,
        _ => StringKeys.Off,
    };

    private void UpdateContent()
    {
        PlayerBarContent content = PlayerBarContent.Of(_nowPlaying);
        if (content == _content)
        {
            return;
        }

        _content = content;
        TitleText.Text = content.Title ?? _strings.GetString(StringKeys.Ad);
        AutomationProperties.SetName(TitleButton, TitleText.Text);
        ShowSubtitle(content);

        Artwork.Width = AppResources.Get<double>(content.IsVideo ? "VideoArtworkWidth" : "ArtworkSize");
        // The same picture is not loaded again: details arrive after the song and change only the texts.
        if (content.ArtworkUrl is null)
        {
            ArtworkImage.Source = null;
        }
        else if ((ArtworkImage.Source as BitmapImage)?.UriSource != content.ArtworkUrl)
        {
            ArtworkImage.Source = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                // Wide enough for a video too, whose size is known only once the details are in.
                DecodePixelWidth = (int)AppResources.Get<double>("VideoArtworkWidth"),
                UriSource = content.ArtworkUrl,
            };
        }
    }

    private void ShowSubtitle(PlayerBarContent content)
    {
        // An empty line would still take its height and push the title up.
        SubtitleText.Visibility = VisibleIf(content.Subtitle.Count > 0);
        SubtitleText.Inlines.Clear();
        foreach (ItemRef part in content.Subtitle)
        {
            Run text = new() { Text = part.Name };
            if (part.BrowseId is not { } browseId)
            {
                SubtitleText.Inlines.Add(text);
                continue;
            }

            Hyperlink link = new()
            {
                Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
                UnderlineStyle = UnderlineStyle.None,
            };
            link.Inlines.Add(text);
            link.Click += (_, _) => _navigation.Push(new BrowseTarget(browseId).ToRoute());
            SubtitleText.Inlines.Add(link);
        }
    }

    private void UpdateRatings()
    {
        // Like, Dislike and the menu act on the playing track, which the bar does not show while another one starts.
        bool isPending = _nowPlaying.PendingItem is not null;
        Rating rating = _nowPlaying.LikeRating;
        ThemeBehavior.SetIsActive(LikeButton, rating == Rating.Like);
        ThemeBehavior.SetIsActive(DislikeButton, rating == Rating.Dislike);
        LikeButton.Status = () => rating == Rating.Like ? _strings.GetString(StringKeys.Liked) : "";
        LikeButton.IsEnabled = !isPending;
        DislikeButton.IsEnabled = !isPending;
        DislikeButton.Visibility = VisibleIf(_preferences.ShowDislikeButton);
        MoreButton.IsEnabled = !isPending || CanCancelHeldStart;
    }

    private void UpdateOptions()
    {
        bool isPresented = _navigation.IsPlayerPagePresented;
        UpNextButton.IsChecked = isPresented && _navigation.PlayerPageTab == PlayerPageTab.UpNext;
        LyricsButton.IsChecked = isPresented && _navigation.PlayerPageTab == PlayerPageTab.Lyrics;
        LyricsButton.IsEnabled = !_nowPlaying.IsLyricsUnavailable;
        PageIcon.Glyph = AppResources.Get<string>(isPresented ? "IconChevronDownGlyph" : "IconChevronUpGlyph");
        SetLabel(PageButton, isPresented ? StringKeys.ClosePlayerPage : StringKeys.OpenPlayerPage);
    }

    private void ShowLikePrompt()
    {
        if (_nowPlaying.LikePrompt is not { } prompt)
        {
            return;
        }

        _nowPlaying.LikePrompt = null;
        _ = prompt == LikePrompt.Like
            ? _guestPrompt.Allows(LikeButton, StringKeys.SignInToLikeSongs)
            : _guestPrompt.Allows(DislikeButton, StringKeys.SignInToDislikeSongs);
    }

    private bool CanCancelHeldStart => _nowPlaying.IsStartHeld && _preferences.ResumeAfterCall;

    private MusicItem.TrackItem? CurrentItem => _nowPlaying.Song is { } song && !_nowPlaying.IsAd
        ? new MusicItem.TrackItem(new Track(
            song.VideoId,
            song.Title,
            PlaylistId: song.PlaylistId,
            Artists: _nowPlaying.CurrentDetails?.Artists ?? [],
            Album: _nowPlaying.CurrentDetails?.Album,
            IsVideo: _nowPlaying.CurrentDetails?.IsVideo ?? false))
        : null;

    private void OnMoreClick(object sender, RoutedEventArgs e) => _items.ShowPlayerBarMenu(
        MoreButton,
        CurrentItem,
        new PlayerBarMenuState(_nowPlaying.PendingItem is not null, _isCompact, CanCancelHeldStart, RepeatValueKey, _nowPlaying.IsShuffled),
        OnMenuAction);

    private void OnMenuAction(ItemAction action)
    {
        switch (action)
        {
            case ItemAction.OpenPlayerPage:
                _navigation.IsPlayerPagePresented = true;
                break;
            case ItemAction.Repeat:
                _nowPlaying.CycleRepeat();
                break;
            case ItemAction.ToggleShuffle:
                _nowPlaying.ToggleShuffle();
                break;
            case ItemAction.CancelHeldStart:
                _nowPlaying.Perform(new PlayerCommand.Pause());
                break;
        }
    }

    // ---- Songs dropped on the bar play next ----

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (ItemDrag.Hovering(e) is not null && _nowPlaying.CanEditQueue)
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = _strings.GetString(StringKeys.PlayNext);
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (await ItemDrag.ReadAsync(e) is { } drag)
        {
            _ = _nowPlaying.Enqueue([drag], playNext: true);
        }
    }

    // ---- Input ----

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _isCompact = e.NewSize.Width < AppResources.Get<double>("CompactBarWidth");
        WideControls.Visibility = VisibleIf(!_isCompact);
        Volume.AlwaysShowsSlider = e.NewSize.Width >= AppResources.Get<double>("VolumeSliderAlwaysWidth");
    }

    private void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        for (DependencyObject? element = e.OriginalSource as DependencyObject;
            element is not null && !ReferenceEquals(element, this);
            element = VisualTreeHelper.GetParent(element))
        {
            // A click on a control reaches the bar too. So does one on a link of the subtitle, which has no element of its own.
            if (element is ButtonBase or VolumeControl
                || (ReferenceEquals(element, SubtitleText) && SubtitleText.Inlines.Any(inline => inline is Hyperlink)))
            {
                return;
            }
        }

        TogglePage();
    }

    private void TogglePage() => _navigation.IsPlayerPagePresented = !_navigation.IsPlayerPagePresented;

    private void OnTogglePageClick(object sender, RoutedEventArgs e) => TogglePage();

    private void OnPreviousClick(object sender, RoutedEventArgs e) => _nowPlaying.Previous();

    private void OnPlayClick(object sender, RoutedEventArgs e) => _nowPlaying.TogglePlay();

    private void OnNextClick(object sender, RoutedEventArgs e) => _nowPlaying.Next();

    private void OnTimeClick(object sender, RoutedEventArgs e) => _nowPlaying.TimeShowsRemaining = !_nowPlaying.TimeShowsRemaining;

    // A toggle button flips itself on a click; the page decides, so its state is put back until the page reports the change.
    private void OnRepeatClick(object sender, RoutedEventArgs e)
    {
        _nowPlaying.CycleRepeat();
        UpdateModes();
    }

    private void OnShuffleClick(object sender, RoutedEventArgs e)
    {
        _nowPlaying.ToggleShuffle();
        UpdateModes();
    }

    private void OnLikeClick(object sender, RoutedEventArgs e) => _nowPlaying.ToggleLike();

    private void OnDislikeClick(object sender, RoutedEventArgs e) => _nowPlaying.ToggleDislike();

    private void OnUpNextClick(object sender, RoutedEventArgs e) => TogglePage(PlayerPageTab.UpNext);

    private void OnLyricsClick(object sender, RoutedEventArgs e) => TogglePage(PlayerPageTab.Lyrics);

    private void TogglePage(PlayerPageTab tab)
    {
        _navigation.TogglePlayerPage(tab);
        UpdateOptions();
    }

    private void SetLabel(ButtonBase button, string key)
    {
        string label = _strings.GetString(key);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
}
