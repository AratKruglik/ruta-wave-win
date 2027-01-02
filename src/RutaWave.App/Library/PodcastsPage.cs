using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RutaWave.App.Components;
using RutaWave.App.Entity;
using RutaWave.App.Shell;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Library;

/// <summary>Saved shows, Episodes for Later and the channels the user follows (macOS <c>PodcastsScreen</c>).</summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI page; leaving the window releases the field.")]
internal sealed partial class PodcastsPage : RoutePage
{
    private const int SkeletonCards = 8;
    private const int SkeletonRows = 4;

    private readonly PodcastsViewModel _model;
    private readonly PageContext _context;
    private readonly Task _pushEnd = Task.Delay(MotionHelper.PushDuration);
    private readonly ScrollViewer _scroller;
    private readonly StackPanel _body = new() { Spacing = AppResources.Get<double>("Space16") };
    private readonly PodcastsSectionView _shows;
    private readonly PodcastsSectionView _episodes;
    private readonly PodcastsSectionView _channels;
    private CancellationTokenSource? _load;
    private PageLayout _layout;
    private bool _isFollowing;
    private bool _isCheckingLater;

    public PodcastsPage(PodcastsViewModel model, PageContext context)
    {
        _model = model;
        _context = context;
        CardGrid grid = new(ShowCard, CardGrid.ResizeCard);
        _shows = new PodcastsSectionView(
            StringKeys.SavedShows, StringKeys.PodcastsYouSaveAppearHere, Strings, grid, grid.Items, MakeCardSkeleton,
            model.Retry, model.LoadMoreShows, model.RetryMoreShows);
        ItemsRepeater episodes = MakeRows(ShowEpisode);
        _episodes = new PodcastsSectionView(
            StringKeys.EpisodesForLater, StringKeys.EpisodesYouSaveForLaterAppearHere, Strings, episodes, new RepeaterItems(episodes),
            () => MakeRowSkeleton(Skeleton.EpisodeRow), model.Retry, model.LoadMoreEpisodes, model.RetryMoreEpisodes);
        ItemsRepeater channels = MakeRows(ShowChannel);
        _channels = new PodcastsSectionView(
            StringKeys.Channels, StringKeys.ChannelsYouSubscribeToAppearHere, Strings, channels, new RepeaterItems(channels),
            () => MakeRowSkeleton(() => Skeleton.ArtistRow()), model.Retry, model.LoadMoreChannels, model.RetryMoreChannels);

        _body.Children.Add(LibraryTitles.Page(Strings.GetString(StringKeys.Podcasts)));
        foreach (PodcastsSectionView section in Sections)
        {
            _body.Children.Add(section);
            section.SizeChanged += (_, _) => LoadMoreOnceLaidOut();
        }

        TrackListControls.KeepClear(_body, () => (_layout.TopClearance, _layout.BottomClearance));
        _scroller = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _scroller.ViewChanged += (_, _) => LoadMoreNearTheEnd();
        _scroller.SizeChanged += (_, _) => LoadMoreOnceLaidOut();
        Content = _scroller;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private IStrings Strings => _context.Items.Strings;

    private PodcastsSectionView[] Sections => [_shows, _episodes, _channels];

    private double PageMargin => AppResources.Get<double>(_layout.WidthStep >= AppResources.Get<double>("WidePageWidth") ? "Space32" : "Space24");

    public override void ApplyLayout(PageLayout layout)
    {
        if (_layout != layout)
        {
            _layout = layout;
            ApplyPadding();
        }
    }

    public override void ScrollToTop() => _ = _scroller.ChangeView(null, 0, null, !MotionHelper.AreAnimationsEnabled);

    // ---- Following the model ----

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isFollowing)
        {
            return;
        }

        _isFollowing = true;
        _model.PropertyChanged += OnModelChanged;
        ShowShows();
        ShowEpisodes();
        ShowChannels();
        ShowPage();
        StartLoad();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // A page put back at once is unloaded after it was loaded again.
        if (!_isFollowing || IsLoaded)
        {
            return;
        }

        _isFollowing = false;
        _model.PropertyChanged -= OnModelChanged;
        StopLoad();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PodcastsViewModel.Shows):
                ShowShows();
                break;
            case nameof(PodcastsViewModel.Episodes):
                ShowEpisodes();
                break;
            case nameof(PodcastsViewModel.Channels):
                ShowChannels();
                break;
            case nameof(PodcastsViewModel.LoadKey):
                StartLoad();
                return;
        }

        ShowPage();
    }

    private void StartLoad()
    {
        StopLoad();
        _load = new CancellationTokenSource();
        _ = _model.LoadAsync(_pushEnd, _load.Token);
    }

    private void StopLoad()
    {
        _load?.Cancel();
        _load?.Dispose();
        _load = null;
    }

    // A list is a few rows high until it is laid out in full, so the lists below it look closer than they are.
    private void LoadMoreOnceLaidOut()
    {
        if (!_isCheckingLater)
        {
            _isCheckingLater = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                _isCheckingLater = false;
                LoadMoreNearTheEnd();
            });
        }
    }

    private void LoadMoreNearTheEnd()
    {
        if (!_isFollowing || _scroller.ViewportHeight <= 0 || !ReferenceEquals(_scroller.Content, _body))
        {
            return;
        }

        foreach (PodcastsSectionView section in Sections)
        {
            section.LoadMoreNear(_scroller);
        }
    }

    // ---- Content ----

    private void ShowShows() => _shows.Show(_model.Shows, show => new MusicItem.PodcastItem(show));

    private void ShowEpisodes() => _episodes.Show(_model.Episodes, episode => episode);

    private void ShowChannels() => _channels.Show(_model.Channels, channel => channel);

    /// <summary>The sections, or one message when none of them could be loaded.</summary>
    private void ShowPage()
    {
        if (_model.AllFailed == _scroller.Content is LoadErrorView && _scroller.Content is not null)
        {
            return;
        }

        _scroller.Content = _model.AllFailed
            ? new LoadErrorView(Strings.GetString(StringKeys.CouldntLoadYourPodcasts), Strings, isOnline: true, _model.Retry)
            : _body;
        _scroller.VerticalContentAlignment = _model.AllFailed ? VerticalAlignment.Center : VerticalAlignment.Top;
        ApplyPadding();
    }

    private void ApplyPadding()
    {
        double margin = PageMargin;
        Thickness body = new(margin, _layout.TopClearance + margin, margin, _layout.BottomClearance + margin);
        _body.Padding = body;
        if (_scroller.Content is LoadErrorView message)
        {
            message.Margin = body;
        }
    }

    private static ItemsRepeater MakeRows(Func<object, ItemViewPool, UIElement> show) => new()
    {
        Layout = new StackLayout(),
        ItemTemplate = new ItemViewFactory(show),
        TabFocusNavigation = KeyboardNavigationMode.Local,
        XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
    };

    private static CardGrid MakeCardSkeleton()
    {
        CardGrid grid = new((_, _) => Skeleton.Card(), CardGrid.ResizeCard);
        grid.Items.Show([.. Enumerable.Range(0, SkeletonCards).Cast<object>()]);
        return grid;
    }

    private static StackPanel MakeRowSkeleton(Func<FrameworkElement> makeRow)
    {
        StackPanel rows = new();
        for (int i = 0; i < SkeletonRows; i++)
        {
            rows.Children.Add(makeRow());
        }

        return rows;
    }

    private MusicCard ShowCard(object data, ItemViewPool pool)
    {
        MusicCard card = pool.Take<MusicCard>();
        card.Show((MusicItem)data, AppResources.Get<double>("CardSize"), _context.Items);
        return card;
    }

    private EpisodeRow ShowEpisode(object data, ItemViewPool pool)
    {
        EpisodeRow row = pool.Take<EpisodeRow>();
        row.Show((Episode)data, _context.Items);
        return row;
    }

    private ArtistRow ShowChannel(object data, ItemViewPool pool)
    {
        ArtistRow row = pool.Take<ArtistRow>();
        row.Show((Artist)data, isRanked: false, _context.Items);
        return row;
    }
}
