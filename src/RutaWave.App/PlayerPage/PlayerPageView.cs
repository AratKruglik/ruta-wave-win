using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Theme;

namespace RutaWave.App.PlayerPage;

/// <summary>
/// The page over the content with the artwork and the panel of Up next, Lyrics and Related (macOS <c>PlayerPage</c>).
/// It is built once and only slides after that.
/// </summary>
internal sealed partial class PlayerPageView : UserControl
{
    private static readonly PlayerPageTab[] Tabs = [PlayerPageTab.UpNext, PlayerPageTab.Lyrics, PlayerPageTab.Related];

    private readonly PlayerPageViewModel _model;
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly NavigationModel _navigation;
    private readonly IStrings _strings;
    private readonly Grid _root;
    private readonly Grid _columns;
    private readonly Border _artworkColumn = new();
    private readonly Button _artworkButton;
    private readonly ArtworkImage _artwork = new();
    private readonly Grid _artworkHover;
    private readonly FontIcon _artworkGlyph;
    private readonly SegmentedPicker _tabs;
    private readonly UpNextView _upNext;
    private readonly LyricsView _lyrics;
    private readonly RelatedView _related;
    private readonly TranslateTransform _slide = new();
    private Storyboard? _sliding;
    private bool _isPresented;

    public PlayerPageView(PlayerPageViewModel model, NowPlayingViewModel nowPlaying, NavigationModel navigation, IItemHost items)
    {
        _model = model;
        _nowPlaying = nowPlaying;
        _navigation = navigation;
        _strings = items.Strings;
        IsTabStop = false;
        UseSystemFocusVisuals = false;
        Visibility = Visibility.Collapsed;
        RenderTransform = _slide;
        AutomationProperties.SetName(this, _strings.GetString(StringKeys.PlayerPage));
        // Focusable only to take the focus from the content it covers (see FocusPage).
        LosingFocus += (_, _) => IsTabStop = false;

        _artworkGlyph = new FontIcon
        {
            FontSize = AppResources.Get<double>("PlayerArtworkGlyphSize"),
            Foreground = AppResources.Get<Brush>("TextPrimaryBrush"),
        };
        _artworkHover = new Grid
        {
            Background = AppResources.Get<Brush>("ScrimBrush"),
            CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusCover"),
            Opacity = 0,
            IsHitTestVisible = false,
            Children = { _artworkGlyph },
        };
        _artworkButton = MakeArtworkButton();
        _artworkColumn.Child = _artworkButton;
        _artworkColumn.SizeChanged += (_, _) => ShowArtwork();

        _tabs = new SegmentedPicker(_strings.GetString(StringKeys.PlayerPageTabs), index => _model.SelectTab(Tabs[index]));
        _upNext = new UpNextView(model.UpNext, navigation, items);
        _lyrics = new LyricsView(model.Lyrics, _strings);
        _related = new RelatedView(model.Related, items);
        TrackListControls.Listen(this, () => navigation.PlayerPageTab == PlayerPageTab.UpNext ? _upNext.Tracks : null, isPage: true);

        Grid panel = new() { RowSpacing = AppResources.Get<double>("Space16") };
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition());
        Grid content = new() { Children = { _upNext, _lyrics, _related } };
        Grid.SetRow(content, 1);
        panel.Children.Add(_tabs);
        panel.Children.Add(content);

        _columns = new Grid { Margin = AppResources.Get<Thickness>("PlayerPageMargin") };
        _columns.ColumnDefinitions.Add(new ColumnDefinition());
        _columns.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(panel, 1);
        _columns.Children.Add(_artworkColumn);
        _columns.Children.Add(panel);

        _root = new Grid { Background = AppResources.Get<Brush>("ThemeBaseBrush"), Children = { MakeCloseButton(), _columns } };
        _root.SizeChanged += (_, _) => ShowColumns();
        Content = _root;

        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        navigation.PropertyChanged += OnNavigationChanged;
        ShowColumns();
        ShowTabs();
        ShowPlayState();
    }

    /// <summary>The title bar and the player bar lie over the page.</summary>
    public double BottomClearance
    {
        set => _root.Padding = new Thickness(0, AppResources.Get<double>("TitleBarHeight"), 0, value);
    }

    public void Close()
    {
        _nowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _navigation.PropertyChanged -= OnNavigationChanged;
        _sliding?.Stop();
        _upNext.Close();
        _lyrics.Close();
        _related.Close();
        _model.Dispose();
    }

    /// <summary>Esc; see <see cref="PlayerPageViewModel.Escape"/>.</summary>
    public bool Escape() => _model.Escape();

    /// <summary>Slides the page in or out.</summary>
    /// <param name="height">The height of the column it covers.</param>
    /// <param name="isAnimated">False when the page takes the place of one that was open.</param>
    public void Present(bool isPresented, double height, bool isAnimated = true)
    {
        if (_isPresented == isPresented)
        {
            return;
        }

        _isPresented = isPresented;
        IsHitTestVisible = isPresented;
        if (isPresented && Visibility == Visibility.Collapsed)
        {
            _slide.Y = height;
            Visibility = Visibility.Visible;
            _model.IsVisible = true;
            ShowArtwork();
            // The rows are built before the slide begins, not during it.
            UpdateLayout();
        }

        double to = isPresented ? 0 : height;
        // An unfinished slide goes on from where it is.
        double from = _slide.Y;
        _sliding?.Stop();
        _sliding = null;
        _slide.Y = from;
        if (!isAnimated || MotionHelper.CreateEaseOutDoubleAnimation(to, MotionTokens.PageSeconds, useCubic: true) is not { } animation)
        {
            Settle(to);
            return;
        }

        animation.From = from;
        Storyboard.SetTarget(animation, _slide);
        Storyboard.SetTargetProperty(animation, "Y");
        Storyboard storyboard = new() { Children = { animation } };
        storyboard.Completed += (_, _) =>
        {
            if (ReferenceEquals(_sliding, storyboard))
            {
                storyboard.Stop();
                _sliding = null;
                Settle(to);
            }
        };
        _sliding = storyboard;
        storyboard.Begin();
    }

    /// <summary>Takes the focus without showing it: Space then still plays and pauses, and Tab goes to the first control here.</summary>
    public void FocusPage()
    {
        IsTabStop = true;
        _ = Focus(FocusState.Programmatic);
    }

    private void Settle(double y)
    {
        _slide.Y = y;
        if (!_isPresented)
        {
            _model.IsVisible = false;
            Visibility = Visibility.Collapsed;
        }
    }

    // ---- The models ----

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NowPlayingViewModel.Song) or nameof(NowPlayingViewModel.CurrentDetails):
                ShowArtwork();
                break;
            case nameof(NowPlayingViewModel.ShowsPlay):
                ShowPlayState();
                break;
            case nameof(NowPlayingViewModel.IsLyricsUnavailable):
                ShowTabs();
                break;
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NavigationModel.PlayerPageTab))
        {
            ShowTabs();
        }
    }

    private void ShowTabs()
    {
        _tabs.Show(
            [.. Tabs.Select(TitleOf)], Array.IndexOf(Tabs, _navigation.PlayerPageTab), index => _model.IsEnabled(Tabs[index]));
        _upNext.Visibility = VisibleOn(PlayerPageTab.UpNext);
        _lyrics.Visibility = VisibleOn(PlayerPageTab.Lyrics);
        _related.Visibility = VisibleOn(PlayerPageTab.Related);
    }

    private Visibility VisibleOn(PlayerPageTab tab) => _navigation.PlayerPageTab == tab ? Visibility.Visible : Visibility.Collapsed;

    private string TitleOf(PlayerPageTab tab) => _strings.GetString(tab switch
    {
        PlayerPageTab.UpNext => StringKeys.UpNext,
        PlayerPageTab.Lyrics => StringKeys.Lyrics,
        _ => StringKeys.Related,
    });

    // ---- The columns ----

    private void ShowColumns()
    {
        bool showsArtwork = _root.ActualWidth >= AppResources.Get<double>("HeaderRowWidth");
        _artworkColumn.Visibility = showsArtwork ? Visibility.Visible : Visibility.Collapsed;
        _columns.ColumnSpacing = showsArtwork ? AppResources.Get<double>("Space32") : 0;
        _columns.ColumnDefinitions[0].Width = new GridLength(showsArtwork ? 1 : 0, GridUnitType.Star);
        _columns.ColumnDefinitions[1].Width =
            showsArtwork ? new GridLength(AppResources.Get<double>("PlayerPanelMaxWidth")) : new GridLength(1, GridUnitType.Star);
    }

    private void ShowArtwork()
    {
        double max = AppResources.Get<double>("PlayerArtworkMaxSize");
        (double width, double height) = PlayerPageViewModel.ArtworkSize(
            _artworkColumn.ActualWidth, _artworkColumn.ActualHeight, _nowPlaying.CurrentDetails?.IsVideo == true, max);
        if (Visibility == Visibility.Visible && width > 0)
        {
            _artwork.Show(_nowPlaying.Song?.ArtworkUrl, width, height, AppResources.Get<double>("RadiusCover"), decodeHeight: max);
        }
    }

    private void ShowPlayState()
    {
        string label = _strings.GetString(_nowPlaying.ShowsPlay ? StringKeys.Play : StringKeys.Pause);
        AutomationProperties.SetName(_artworkButton, label);
        ToolTipService.SetToolTip(_artworkButton, label);
        _artworkGlyph.Glyph = AppResources.Get<string>(_nowPlaying.ShowsPlay ? "IconPlayGlyph" : "IconPauseGlyph");
    }

    private Button MakeArtworkButton()
    {
        Button button = new()
        {
            Content = new Grid { Children = { _artwork, _artworkHover } },
            Style = AppResources.Style("IconButtonNoneStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AllowFocusOnInteraction = false,
        };
        ThemeBehavior.SetUseHandCursor(button, true);
        button.Click += (_, _) => _nowPlaying.TogglePlay();
        button.PointerEntered += (_, _) => MotionHelper.Fade(_artworkHover, 1, MotionTokens.HoverSeconds);
        button.PointerExited += (_, _) => MotionHelper.Fade(_artworkHover, 0, MotionTokens.HoverSeconds);
        button.PointerCanceled += (_, _) => MotionHelper.Fade(_artworkHover, 0, MotionTokens.HoverSeconds);
        return button;
    }

    private Button MakeCloseButton()
    {
        double size = AppResources.Get<double>("HitTargetMinSize");
        string label = _strings.GetString(StringKeys.ClosePlayerPage);
        Button close = new()
        {
            Content = new FontIcon { Glyph = AppResources.Get<string>("IconChevronDownGlyph"), FontSize = AppResources.Get<double>("IconBarSize") },
            Style = AppResources.Style("IconButtonCircleStyle"),
            Width = size,
            Height = size,
            Margin = new Thickness(AppResources.Get<double>("Space12")),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            AllowFocusOnInteraction = false,
        };
        AutomationProperties.SetName(close, label);
        ToolTipService.SetToolTip(close, label);
        close.Click += (_, _) => _model.Close();
        return close;
    }
}
