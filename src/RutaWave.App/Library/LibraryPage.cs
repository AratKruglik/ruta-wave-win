using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Entity;
using RutaWave.App.Shell;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using Windows.Foundation;

namespace RutaWave.App.Library;

/// <summary>The user's playlists, songs, albums and artists (macOS <c>LibraryScreen</c>).</summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI page; leaving the window releases the field.")]
internal sealed partial class LibraryPage : RoutePage
{
    private const int PrefetchItems = 10;
    private const int SkeletonItems = 8;

    /// <summary>Stands for the "New playlist" card among the items of the grid.</summary>
    private static readonly object NewPlaylist = new();

    private readonly LibraryViewModel _model;
    private readonly PageContext _context;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Task _pushEnd = Task.Delay(MotionHelper.PushDuration);
    private readonly StackPanel _top = new() { Spacing = AppResources.Get<double>("Space16") };
    private readonly Border _switcher = new();
    private readonly SegmentedPicker _picker;
    private readonly FilterField _filter = new();
    private readonly ActionPill _sort;
    private readonly ScrollViewer _scroller;
    private readonly PagingFooter _footer;
    private readonly Border _note = new();
    private readonly TrackListControls _tracks;
    private readonly SelectionTip _tip;
    private ItemsRepeater? _rows;
    private ListFilter _rule = new("");
    private LibraryState? _shown;
    private LibraryContent? _shownContent;
    private string? _shownSection;
    private RepeaterItems? _items;
    private FrameworkElement? _list;
    private StackPanel? _page;
    private FrameworkElement? _songActions;
    private NewPlaylistCard? _newPlaylist;
    private CancellationTokenSource? _load;
    private PageLayout _layout;
    private bool _isFollowing;

    public LibraryPage(LibraryViewModel model, PageContext context)
    {
        _model = model;
        _context = context;
        _filter.ApplyStrings(Strings);
        _filter.TextChanged += OnFilterTextChanged;
        _filter.GotFocus += (_, _) => _context.Navigation.IsFilterFocused = true;
        _filter.LostFocus += (_, _) => _context.Navigation.IsFilterFocused = false;
        _footer = new PagingFooter(Strings, model.RetryMore);
        _sort = new ActionPill(ShowSortMenu);
        _picker = new SegmentedPicker(Strings.GetString(StringKeys.Library), SelectSection);

        ActionPill history = new(() => _context.Navigation.Push(new Route.History()));
        history.Show(Strings.GetString(StringKeys.History), PageActions.Glyph("IconClockGlyph"), isProminent: false);
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space12") };
        buttons.Children.Add(_sort);
        buttons.Children.Add(history);
        _top.Children.Add(new LibraryHeader(LibraryTitles.Page(Strings.GetString(StringKeys.Library)), _filter, buttons));
        _top.Children.Add(_switcher);

        _scroller = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _scroller.ViewChanged += (_, _) => LoadMoreNearTheEnd();
        _scroller.SizeChanged += (_, _) => LoadMoreNearTheEnd();
        Grid page = new();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        _tip = new SelectionTip(context.Preferences, Strings);
        _tracks = new TrackListControls(context.Items, new SelectionScope(), RowOf);
        _tracks.Listen(this, isPage: true);
        Grid.SetRow(_tracks.Bar, 1);
        Grid.SetRow(_scroller, 2);
        page.Children.Add(_top);
        page.Children.Add(_tracks.Bar);
        page.Children.Add(_scroller);
        Content = page;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private IStrings Strings => _context.Items.Strings;

    private double PageMargin => AppResources.Get<double>(_layout.WidthStep >= AppResources.Get<double>("WidePageWidth") ? "Space32" : "Space24");

    private LibrarySectionKind Kind => LibraryViewModel.KindOf(_model.Section);

    private bool IsGrid => _shownContent?.Kind is LibrarySectionKind.Playlists or LibrarySectionKind.Albums;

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
        _context.Navigation.PropertyChanged += OnNavigationChanged;
        _context.Navigation.SetFilter(_owner);
        _context.Navigation.SetReveal(_owner, ScrollToCurrent);
        _model.LoadsAll = _rule.IsActive;
        ShowSections();
        ShowSort();
        Show(_model.State);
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
        _context.Navigation.PropertyChanged -= OnNavigationChanged;
        _context.Navigation.ClearFilter(_owner);
        _context.Navigation.ClearReveal(_owner);
        _model.LoadsAll = false;
        StopLoad();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(LibraryViewModel.State):
                Show(_model.State);
                break;
            case nameof(LibraryViewModel.Sections):
                ShowSections();
                break;
            case nameof(LibraryViewModel.SortOptions):
                ShowSort();
                break;
            case nameof(LibraryViewModel.LoadKey):
                StartLoad();
                break;
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NavigationModel.FilterFocusRequests) && _context.Navigation.FilterOwner == _owner)
        {
            _filter.FocusText();
        }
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

    private void LoadMoreNearTheEnd()
    {
        if (!_isFollowing || _scroller.ViewportHeight <= 0 || _shownContent is not { Paging: BrowsePaging.Idle })
        {
            return;
        }

        double prefetched = _items is { Count: > 0 and var count } && _list is not null ? _list.ActualHeight * PrefetchItems / count : 0;
        if (_scroller.ScrollableHeight - _scroller.VerticalOffset <= Math.Max(prefetched, 1))
        {
            _model.LoadMore();
        }
    }

    // ---- The header ----

    private void ShowSections()
    {
        EquatableList<Chip> sections = _model.Sections;
        if (sections.Count > 0)
        {
            _picker.Show([.. sections.Select(_model.TitleOf)], sections.ToList().FindIndex(chip => chip.IsSelected));
            _switcher.Child = _picker;
        }
        else
        {
            _switcher.Child = _model.State is LibraryState.Loading ? Skeleton.Segments() : null;
        }

        _switcher.Visibility = PageActions.VisibleIf(_switcher.Child is not null);
    }

    private void SelectSection(int index)
    {
        if (index < _model.Sections.Count)
        {
            _model.SelectSection(_model.Sections[index]);
        }
    }

    private void ShowSort()
    {
        string sort = Strings.GetString(StringKeys.Sort);
        string? selected = _model.SortOptions.FirstOrDefault(option => option.IsSelected)?.Title;
        _sort.Visibility = PageActions.VisibleIf(_model.SortOptions.Count > 0);
        _sort.Show(selected ?? sort, PageActions.Glyph("IconSortGlyph"), isProminent: false);
        AutomationProperties.SetName(_sort, sort);
        AutomationProperties.SetItemStatus(_sort, selected ?? "");
        ToolTipService.SetToolTip(_sort, sort);
    }

    private void ShowSortMenu()
    {
        MenuFlyout menu = new() { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (LibrarySortOption option in _model.SortOptions)
        {
            ToggleMenuFlyoutItem item = new() { Text = option.Title, IsChecked = option.IsSelected };
            item.Click += (_, _) => _model.SelectSort(option);
            menu.Items.Add(item);
        }

        menu.ShowAt(_sort);
    }

    private void OnFilterTextChanged(object? sender, EventArgs e)
    {
        _rule = new ListFilter(_filter.Text);
        if (_shownContent is { } content)
        {
            Update(content);
        }

        if (_isFollowing)
        {
            _model.LoadsAll = _rule.IsActive;
        }
    }

    // ---- The playing row ----

    private bool ScrollToCurrent()
    {
        if (!_isFollowing || _shownContent is not { Kind: LibrarySectionKind.Songs } || _items is not { } items || _list is null)
        {
            return false;
        }

        VideoId? wanted = _context.NowPlaying.TrackToReveal;
        int index = Enumerable.Range(0, items.Count)
            .FirstOrDefault(i => items[i] is TrackEntry { Song.VideoId: var id } && id == wanted, -1);
        if (index < 0)
        {
            return false;
        }

        _scroller.UpdateLayout();
        double row = AppResources.Get<double>("RowHeightDetailed");
        double top = _list.TransformToVisual((UIElement)_scroller.Content).TransformPoint(new Point(0, 0)).Y + (index * row);
        _ = _scroller.ChangeView(
            null, Math.Max(top - ((_scroller.ViewportHeight - row) / 2), 0), null, !MotionHelper.AreAnimationsEnabled);
        return true;
    }

    // ---- States ----

    private void Show(LibraryState state)
    {
        if (ReferenceEquals(_shown, state) && _shownSection == _model.Section)
        {
            return;
        }

        bool isSameSection = _shownSection == _model.Section;
        _shown = state;
        _shownSection = _model.Section;
        ShowSections();
        switch (state)
        {
            case LibraryState.Loaded { Content: var content }:
                if (_shownContent?.Kind != content.Kind || !isSameSection)
                {
                    Build(content);
                }

                Update(content);
                break;
            case LibraryState.Loading:
                ShowInstead(MakeSkeleton(), VerticalAlignment.Top, isScrolling: false);
                break;
            case LibraryState.Failed:
                ShowInstead(
                    new LoadErrorView(Strings.GetString(StringKeys.CouldntLoadYourLibrary), Strings, isOnline: true, _model.Retry),
                    VerticalAlignment.Center);
                break;
        }
    }

    private void ShowInstead(FrameworkElement view, VerticalAlignment alignment, bool isScrolling = true)
    {
        _shownContent = null;
        _items = null;
        _list = null;
        _rows = null;
        _tracks.Selection.Show([]);
        _filter.IsLoading = false;
        SetContent(view, alignment, isScrolling);
    }

    private void SetContent(FrameworkElement view, VerticalAlignment alignment, bool isScrolling)
    {
        _scroller.Content = view;
        _scroller.VerticalContentAlignment = alignment;
        _scroller.VerticalScrollMode = isScrolling ? ScrollMode.Enabled : ScrollMode.Disabled;
        _scroller.VerticalScrollBarVisibility = isScrolling ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        ApplyPadding();
        _ = _scroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void ApplyPadding()
    {
        double margin = PageMargin;
        _tracks.Bar.Margin = new Thickness(margin, 0, margin, 0);
        _top.Padding = new Thickness(margin, _layout.TopClearance + margin, margin, AppResources.Get<double>("Space16"));
        Thickness body = new(margin, 0, margin, _layout.BottomClearance + margin);
        switch (_scroller.Content)
        {
            case StackPanel page:
                page.Padding = body;
                break;
            case FrameworkElement message:
                message.Margin = body;
                break;
        }
    }

    private StackPanel MakeSkeleton()
    {
        StackPanel page = new();
        if (Kind is LibrarySectionKind.Playlists or LibrarySectionKind.Albums)
        {
            CardGrid grid = new((_, _) => Skeleton.Card(), CardGrid.ResizeCard);
            grid.Items.Show([.. Enumerable.Range(0, SkeletonItems).Cast<object>()]);
            page.Children.Add(grid);
            return page;
        }

        for (int i = 0; i < SkeletonItems; i++)
        {
            page.Children.Add(Kind == LibrarySectionKind.Songs ? Skeleton.TrackRow(TrackRowDensity.Detailed) : Skeleton.ArtistRow());
        }

        return page;
    }

    // ---- Content ----

    private void Build(LibraryContent content)
    {
        // Asking a part for its parent is no use: a page already out of the window is not reported.
        _page?.Children.Clear();
        StackPanel page = _page = new StackPanel { Spacing = AppResources.Get<double>("Space16") };
        _songActions = null;
        _newPlaylist = null;
        _rows = null;
        if (content.Kind is LibrarySectionKind.Playlists or LibrarySectionKind.Albums)
        {
            CardGrid grid = new(ShowCard, CardGrid.ResizeCard);
            _items = grid.Items;
            _list = grid;
        }
        else
        {
            if (content.Kind == LibrarySectionKind.Songs)
            {
                _songActions = MakeSongActions();
                page.Children.Add(_songActions);
                page.Children.Add(_tip);
            }

            ItemsRepeater rows = new()
            {
                Layout = new StackLayout(),
                ItemTemplate = new ItemViewFactory(ShowRow),
                TabFocusNavigation = KeyboardNavigationMode.Local,
                XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
            };
            TrackListControls.KeepClear(rows, () => (0, _layout.BottomClearance));
            _items = new RepeaterItems(rows);
            _list = _rows = rows;
        }

        _list.SizeChanged += (_, _) => LoadMoreNearTheEnd();
        page.Children.Add(_list);
        page.Children.Add(_note);
        page.Children.Add(_footer);
        SetContent(page, VerticalAlignment.Top, isScrolling: true);
    }

    private void Update(LibraryContent content)
    {
        LibraryContent? old = _shownContent;
        _shownContent = content;
        int shown = _items!.Count;
        List<object> items = [];
        if (content.Kind == LibrarySectionKind.Playlists && !_rule.IsActive)
        {
            items.Add(NewPlaylist);
        }

        if (content.LikedMusic is { } liked && new MusicItem.PlaylistItem(liked) is var card && (!_rule.IsActive || _rule.Matches(card)))
        {
            items.Add(card);
        }

        MusicItem[] shownItems = [.. content.Items.Where(item => !_rule.IsActive || _rule.Matches(item))];
        _tracks.Selection.Show(
            content.Kind == LibrarySectionKind.Songs ? [.. shownItems.OfType<MusicItem.TrackItem>().Select(item => item.Value)] : []);
        items.AddRange(content.Kind == LibrarySectionKind.Songs ? TrackEntry.Of(_tracks.Selection) : shownItems);
        _tip.Show(content.Kind == LibrarySectionKind.Songs && content.Items.Count > 0);
        bool isComplete = content.Paging is BrowsePaging.Done or BrowsePaging.Failed;
        bool hasNoMatch = _rule.IsActive && items.Count == 0 && isComplete;
        _items.Show(items);
        _list!.Visibility = PageActions.VisibleIf(items.Count > 0);
        _songActions?.Visibility = PageActions.VisibleIf(content.Items.Count > 0 && !hasNoMatch);
        _filter.IsLoading = _rule.IsActive && !isComplete;
        _note.Child = hasNoMatch
            ? new EmptyPageView(
                Strings.Format(StringKeys.NoResultsForValue, _filter.Text.Trim()), Strings.GetString(StringKeys.CheckTheSpellingOrTryANewSearch))
            : content.Items.Count == 0 && HintKey(content.Kind) is { } hint ? LibraryTitles.Hint(Strings.GetString(hint)) : null;
        _note.Visibility = PageActions.VisibleIf(_note.Child is not null);
        _footer.Show(hasNoMatch ? BrowsePaging.Done : content.Paging);

        // A page that adds no item changes no size, so nothing else would ask for the next one.
        if (old is not null && old.Paging != content.Paging && shown == _items.Count)
        {
            LoadMoreNearTheEnd();
        }
    }

    private string? HintKey(LibrarySectionKind kind) => kind switch
    {
        LibrarySectionKind.Albums => StringKeys.AlbumsYouSaveAppearHere,
        LibrarySectionKind.Songs => StringKeys.SongsYouLikeAppearHere,
        LibrarySectionKind.Artists when _model.Section == BrowseTarget.LibrarySubscriptions.BrowseId => StringKeys.ArtistsYouSubscribeToAppearHere,
        LibrarySectionKind.Artists => StringKeys.ArtistsYouListenToAppearHere,
        _ => null,
    };

    private StackPanel MakeSongActions()
    {
        MusicItem liked = new MusicItem.PlaylistItem(new Playlist(Route.LikedMusicBrowseId, Strings.GetString(StringKeys.LikedMusic)));
        Button play = new() { Content = Strings.GetString(StringKeys.Play), Style = AppResources.Style("ProminentPillButtonStyle") };
        play.Click += (_, _) => _context.Items.Play(liked);
        ActionPill shuffle = new(() => _context.Items.Shuffle(liked));
        shuffle.Show(Strings.GetString(StringKeys.Shuffle), PageActions.Glyph("IconShuffleGlyph"), isProminent: false);
        StackPanel actions = new() { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space12") };
        actions.Children.Add(play);
        actions.Children.Add(shuffle);
        return actions;
    }

    private UIElement ShowCard(object data, ItemViewPool pool)
    {
        if (ReferenceEquals(data, NewPlaylist))
        {
            _newPlaylist ??= new NewPlaylistCard(
                Strings.GetString(StringKeys.NewPlaylist), () => _context.Navigation.RequestNewPlaylist());
            return _newPlaylist;
        }

        MusicCard card = pool.Take<MusicCard>();
        card.Show((MusicItem)data, AppResources.Get<double>("CardSize"), _context.Items);
        return card;
    }

    private TrackRow? RowOf(string key) =>
        _tracks.Selection.Keys.ToList().IndexOf(key) is >= 0 and var index ? _rows?.GetOrCreateElement(index) as TrackRow : null;

    private UIElement ShowRow(object data, ItemViewPool pool)
    {
        switch (data)
        {
            case TrackEntry { Key: var key, Song: var track }:
                TrackRow row = pool.Take<TrackRow>();
                row.Show(
                    // The section lists only liked songs, and the server leaves the rating out.
                    track with { Rating = track.Rating ?? Rating.Like },
                    new TrackRowOptions(TrackRowDensity.Detailed, List: _tracks.Selection, Key: key),
                    _context.Items);
                return row;
            case MusicItem.ArtistItem { Value: var artist }:
                ArtistRow artistRow = pool.Take<ArtistRow>();
                artistRow.Show(artist, isRanked: false, _context.Items);
                return artistRow;
            default:
                // The server mixes nothing else into these sections.
                return new Border();
        }
    }
}
