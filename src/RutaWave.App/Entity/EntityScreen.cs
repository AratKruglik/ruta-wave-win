using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using RutaWave.App.Components;
using RutaWave.App.Shell;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using Windows.Foundation;

namespace RutaWave.App.Entity;

/// <summary>
/// The page of an album, an artist, a playlist or a podcast (macOS <c>EntityScreen</c>). The rows of the user's own playlist can be removed and
/// dragged to another place.
/// </summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI page; leaving the window releases the field.")]
internal sealed partial class EntityScreen : RoutePage
{
    private const int PrefetchRows = 10;
    private const int SkeletonRows = 8;
    private const int ArtistSkeletonRows = 5;

    private readonly EntityViewModel _model;
    private readonly Route _route;
    private readonly PageContext _context;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Task _pushEnd = Task.Delay(MotionHelper.PushDuration);
    private readonly ScrollViewer _scroller;
    private readonly Rectangle _gradient;
    private readonly StackPanel _outer = new() { Spacing = AppResources.Get<double>("Space24") };
    private readonly StackPanel _body = new() { Spacing = AppResources.Get<double>("Space24") };
    private readonly StackPanel _list = new();
    private readonly StackPanel _shelves = new();
    private readonly Border _note = new();
    private readonly PagingFooter _footer;
    private readonly FilterField _filter = new();
    private readonly EntityHeaderView _header;
    private readonly ItemsRepeater _repeater;
    private readonly RepeaterItems _rows;
    private readonly SelectionScope _scope = new();
    private readonly TrackListControls _tracks;
    private readonly ReorderArea _reorder;
    private readonly SelectionTip _tip;
    private readonly List<ShelfView> _shelfViews = [];
    private ArtistHeaderView? _artistHeader;
    private ListFilter _rule = new("");
    private EntityState? _shown;
    private EntityContent? _shownContent;
    private EquatableList<Shelf> _shownShelves;
    private string? _currentKey;
    private bool _showsArtwork = true;
    private bool _couldEdit;
    private CancellationTokenSource? _load;
    private PageLayout _layout;
    private bool _isFollowing;

    public EntityScreen(EntityViewModel model, Route route, PageContext context)
    {
        _model = model;
        _route = route;
        _context = context;
        _filter.ApplyStrings(Strings);
        _filter.TextChanged += OnFilterTextChanged;
        _filter.GotFocus += (_, _) => _context.Navigation.IsFilterFocused = true;
        _filter.LostFocus += (_, _) => _context.Navigation.IsFilterFocused = false;
        _header = new EntityHeaderView(model, context, _filter);
        _footer = new PagingFooter(Strings, model.RetryMore);
        _repeater = new ItemsRepeater
        {
            Layout = new StackLayout(),
            ItemTemplate = new ItemViewFactory(ShowRow),
            TabFocusNavigation = KeyboardNavigationMode.Local,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
        };
        _rows = new RepeaterItems(_repeater) { IsShown = true };
        _tip = new SelectionTip(context.Preferences, Strings);
        _tracks = new TrackListControls(context.Items, _scope, RowOf);
        _tracks.Listen(this, isPage: true);
        _list.Children.Add(_note);
        _list.Children.Add(_footer);
        _gradient = new Rectangle
        {
            Height = AppResources.Get<double>("HeaderGradientHeight"),
            VerticalAlignment = VerticalAlignment.Top,
            Fill = AppResources.Get<Brush>("HeaderGradientBrush"),
            IsHitTestVisible = false,
        };
        _scroller = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _scroller.ViewChanged += (_, _) => LoadMoreNearTheEnd();
        _scroller.SizeChanged += (_, _) => LoadMoreNearTheEnd();
        _outer.SizeChanged += (_, _) => LoadMoreNearTheEnd();
        _reorder = new ReorderArea(_repeater, _scroller, () => RowHeight, index => _tracks.Selection.Keys[index], () => _rows.Count, DropRows);
        _list.Children.Insert(0, _reorder);
        TrackListControls.KeepClear(
            _outer, () => (_layout.TopClearance + AppResources.Get<double>("SelectionBarOuterHeight"), _layout.BottomClearance));
        Grid page = new();
        page.Children.Add(_scroller);
        page.Children.Add(_tracks.Bar);
        Content = page;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private IStrings Strings => _context.Items.Strings;

    private double PageMargin => AppResources.Get<double>(_layout.WidthStep >= AppResources.Get<double>("WidePageWidth") ? "Space32" : "Space24");

    private bool IsHeaderWide => _layout.WidthStep >= AppResources.Get<double>("HeaderRowWidth");

    private bool IsAlbum => _model.Kind is EntityKind.Album;

    private bool IsArtist => _model.Kind is EntityKind.Artist;

    private double RowHeight => AppResources.Get<double>(IsAlbum ? "RowHeightNumbered" : "RowHeightDetailed");

    public override void ApplyLayout(PageLayout layout)
    {
        if (_layout == layout)
        {
            return;
        }

        bool wasWide = IsHeaderWide;
        _layout = layout;
        _header.SetWide(IsHeaderWide);
        foreach (ShelfView shelf in _shelfViews)
        {
            shelf.SetPageMargin(PageMargin);
        }

        if (wasWide != IsHeaderWide && _model.State is EntityState.Loading)
        {
            ShowSkeleton();
        }

        ApplyPadding();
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
        _model.IsOnScreen = true;
        _model.PropertyChanged += OnModelChanged;
        _context.Navigation.PropertyChanged += OnNavigationChanged;
        _context.NowPlaying.PropertyChanged += OnNowPlayingChanged;
        _context.Navigation.SetReveal(_owner, ScrollToCurrent, _route);
        _model.LoadsAll = _rule.IsActive;
        Show(_model.VisibleState);
        UpdateFilterOwner();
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
        _context.NowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _context.Navigation.ClearFilter(_owner);
        _context.Navigation.ClearReveal(_owner);
        _model.LoadsAll = false;
        _model.IsOnScreen = false;
        _context.Toasts.DropUndo(_model);
        StopLoad();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EntityViewModel.VisibleState):
                Show(_model.VisibleState);
                UpdateFilterOwner();
                break;
            case nameof(EntityViewModel.LoadKey):
                StartLoad();
                break;
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NavigationModel.FilterFocusRequests) when _context.Navigation.FilterOwner == _owner:
                _filter.FocusText();
                break;
            case nameof(NavigationModel.IsRevealPending):
                RevealIfPending();
                break;
        }
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NowPlayingViewModel.Song))
        {
            UpdateCurrentKey();
            RevealIfPending();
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
        if (!_isFollowing || _shownContent is not { } content || _scroller.ViewportHeight <= 0)
        {
            return;
        }

        double left = _scroller.ScrollableHeight - _scroller.VerticalOffset;
        // Episode rows differ in height.
        double row = _model.IsPodcast && _rows.Count > 0 ? _repeater.ActualHeight / _rows.Count : RowHeight;
        if (content.Paging == BrowsePaging.Idle && left <= PrefetchRows * row)
        {
            _model.LoadMore();
        }
        else if (content.Paging == BrowsePaging.Done && left <= _scroller.ViewportHeight)
        {
            _model.LoadSections();
        }
    }

    // ---- The filter ----

    /// <summary>Ctrl+F goes to this page's field only while it shows one.</summary>
    private void UpdateFilterOwner()
    {
        if (_isFollowing && _shownContent is not null && !IsArtist && !_model.IsPodcast)
        {
            _context.Navigation.SetFilter(_owner);
        }
        else
        {
            _context.Navigation.ClearFilter(_owner);
        }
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

    private void UpdateCurrentKey()
    {
        _currentKey = _shownContent is { Page: EntityPage.Playlist, Tracks: var tracks } && _context.NowPlaying.CurrentRow(tracks) is { } row
            ? tracks[row].RowKey()
            : null;
    }

    private void RevealIfPending()
    {
        if (_context.Navigation.IsRevealPending && ScrollToCurrent())
        {
            _context.Navigation.RevealDone();
        }
    }

    private bool ScrollToCurrent()
    {
        if (!_isFollowing || _shownContent is not { } content)
        {
            return false;
        }

        if (content.Page is EntityPage.Podcast)
        {
            return ScrollToEpisode(_context.NowPlaying.RowToReveal(content.Episodes));
        }

        int index = content.Page switch
        {
            EntityPage.Album { Value.Tracks: var tracks } =>
                _context.NowPlaying.RowToReveal([.. tracks.Select(row => row.Track)]) is { } row ? RowIndexOf(tracks[row].Track) : -1,
            EntityPage.Playlist => _context.NowPlaying.RowToReveal(content.Tracks) is { } row ? RowIndexOf(content.Tracks[row]) : -1,
            _ => -1,
        };
        if (index < 0)
        {
            return false;
        }

        _scroller.UpdateLayout();
        double top = _repeater.TransformToVisual((UIElement)_scroller.Content).TransformPoint(new Point(0, 0)).Y + (index * RowHeight);
        _ = _scroller.ChangeView(
            null, Math.Max(top - ((_scroller.ViewportHeight - RowHeight) / 2), 0), null, !MotionHelper.AreAnimationsEnabled);
        return true;
    }

    /// <summary>Episode rows differ in height, so the row is made first and then asked to come into view.</summary>
    private bool ScrollToEpisode(int? index)
    {
        if (index is not { } row)
        {
            return false;
        }

        _scroller.UpdateLayout();
        UIElement view = _repeater.GetOrCreateElement(row);
        view.UpdateLayout();
        view.StartBringIntoView(new BringIntoViewOptions
        {
            VerticalAlignmentRatio = 0.5,
            AnimationDesired = MotionHelper.AreAnimationsEnabled,
        });
        return true;
    }

    // ---- States ----

    private void Show(EntityState state)
    {
        if (ReferenceEquals(_shown, state))
        {
            return;
        }

        _shown = state;
        switch (state)
        {
            case EntityState.Loaded { Content: var content }:
                ShowContent(content);
                break;
            case EntityState.Loading:
                ShowSkeleton();
                break;
            case EntityState.NotAvailable:
                ShowInstead(MakeUnavailable(), VerticalAlignment.Center);
                break;
            case EntityState.Failed:
                ShowInstead(
                    new LoadErrorView(
                        Strings.GetString(KeyFor(
                            StringKeys.CouldntLoadThisAlbum, StringKeys.CouldntLoadThisArtist, StringKeys.CouldntLoadThisPlaylist,
                            StringKeys.CouldntLoadThisPodcast)),
                        Strings,
                        isOnline: true,
                        _model.Retry),
                    VerticalAlignment.Center);
                break;
        }
    }

    private string KeyFor(string album, string artist, string playlist, string podcast) => _model.Kind switch
    {
        EntityKind.Album => album,
        EntityKind.Artist => artist,
        EntityKind.Podcast => podcast,
        _ => playlist,
    };

    private void ShowInstead(FrameworkElement view, VerticalAlignment alignment, bool isScrolling = true)
    {
        _shownContent = null;
        _tracks.Selection.Clear();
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
        double bottom = _layout.BottomClearance + margin;
        _tracks.Bar.Margin = new Thickness(margin, _layout.TopClearance, margin, 0);
        // The photo of an artist reaches under the title bar; the other pages start below it, with the gradient behind the bar.
        Thickness body = IsArtist ? new(margin, 0, margin, bottom) : new(margin, _layout.TopClearance + margin, margin, bottom);
        _body.Padding = body;
        _artistHeader?.SetPageMargin(margin);
        switch (_scroller.Content)
        {
            case Grid:
                break;
            case StackPanel skeleton:
                ((StackPanel)skeleton.Children[^1]).Padding = body;
                break;
            case FrameworkElement message:
                message.Margin = new Thickness(margin, _layout.TopClearance + margin, margin, bottom);
                break;
        }
    }

    private void ShowSkeleton()
    {
        StackPanel page = new() { Spacing = AppResources.Get<double>("Space24") };
        StackPanel body = new() { Spacing = AppResources.Get<double>("Space24") };
        StackPanel rows = new();
        for (int i = 0; i < (IsArtist ? ArtistSkeletonRows : SkeletonRows); i++)
        {
            rows.Children.Add(
                _model.IsPodcast ? Skeleton.EpisodeRow()
                : Skeleton.TrackRow(IsAlbum ? TrackRowDensity.Numbered : TrackRowDensity.Detailed));
        }

        if (IsArtist)
        {
            page.Children.Add(ArtistHeaderView.Placeholder());
            body.Children.Add(Skeleton.ShelfTitle());
        }
        else
        {
            body.Children.Add(EntityHeaderView.Placeholder(IsHeaderWide));
        }

        body.Children.Add(rows);
        page.Children.Add(body);
        ShowInstead(page, VerticalAlignment.Top, isScrolling: false);
    }

    private UserControl MakeUnavailable()
    {
        Button back = new()
        {
            Content = Strings.GetString(StringKeys.Back),
            Style = AppResources.Style("ProminentPillButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        back.Click += (_, _) => _context.Navigation.Back();
        StackPanel stack = PageMessages.Stack("Space12");
        stack.Children.Add(PageMessages.Text(
            Strings.GetString(KeyFor(
                StringKeys.ThisAlbumIsntAvailable, StringKeys.ThisArtistIsntAvailable, StringKeys.ThisPlaylistIsntAvailable,
                StringKeys.ThisPodcastIsntAvailable)),
            "TitleTextStyle",
            "TextPrimaryBrush",
            AutomationHeadingLevel.Level1));
        stack.Children.Add(back);
        return new UserControl { Content = stack, IsTabStop = false };
    }

    // ---- Content ----

    private void ShowContent(EntityContent content)
    {
        bool isFirst = _shownContent is null;
        if (isFirst)
        {
            _shownShelves = default;
            _shelfViews.Clear();
            _shelves.Children.Clear();
            _body.Children.Clear();
            _outer.Children.Clear();
            (_outer.Parent as Panel)?.Children.Clear();
        }

        Update(content);
        if (isFirst)
        {
            Grid page = new();
            if (!IsArtist)
            {
                page.Children.Add(_gradient);
            }

            page.Children.Add(_outer);
            SetContent(page, VerticalAlignment.Top, isScrolling: true);
        }

        RevealIfPending();
    }

    private void Update(EntityContent content)
    {
        EntityContent? old = _shownContent;
        _shownContent = content;
        int rows = _rows.Count;
        switch (content.Page)
        {
            case EntityPage.Album { Value: var album }:
                ShowAlbum(album, content);
                break;
            case EntityPage.Playlist { Value: var playlist }:
                ShowPlaylist(playlist, content);
                break;
            case EntityPage.Podcast { Value: var podcast }:
                ShowPodcast(podcast, content);
                break;
            case EntityPage.Artist { Value: var artist }:
                ShowArtist(artist, content, isNew: old?.Page != content.Page);
                break;
        }

        // A page that adds no row changes no size, so nothing else would ask for the next one.
        if (old is not null && old.Paging != content.Paging && rows == _rows.Count)
        {
            LoadMoreNearTheEnd();
        }
    }

    private void ShowAlbum(AlbumPage album, EntityContent content)
    {
        AddListParts();
        _header.Show(album.Header, content.IsSaved, _rule.IsActive, IsHeaderWide);
        bool showsArtwork = album.Tracks.Any(row => row.Track.ThumbnailUrl is not null);
        bool isSameLook = showsArtwork == _showsArtwork;
        _showsArtwork = showsArtwork;
        AlbumTrack[] rows = [.. album.Tracks.Where(row => _rule.Matches(row.Track))];
        _tracks.Selection.Show([.. rows.Select(row => row.Track)]);
        _rows.Show([.. rows.Select((row, i) => new TrackEntry(_tracks.Selection.Keys[i], row.Track, row.Number))], isSameLook);
        _footer.Show(BrowsePaging.Done);
        ShowNote(
            _rule.IsActive && _rows.Count == 0 ? MakeNoResults()
            : album.Tracks.Count == 0 ? MakeNote(StringKeys.ThisAlbumHasNoSongsAvailable)
            : null);
        ShowShelves(album.Shelves, "Space48", MakeShelf);
    }

    private void ShowPlaylist(PlaylistPage playlist, EntityContent content)
    {
        AddListParts();
        _header.Show(playlist.Header, content.IsSaved, _rule.IsActive, IsHeaderWide);
        _filter.IsLoading = _rule.IsActive && content.Paging is BrowsePaging.Idle or BrowsePaging.Loading;
        UpdateCurrentKey();
        bool canEdit = _model.CanEdit;
        bool isSameLook = canEdit == _couldEdit;
        _couldEdit = canEdit;
        _tip.Show(_context.Items.IsSignedIn && content.Tracks.Count > 0);
        _tracks.Selection.Show([.. content.Tracks.Where(_rule.Matches)]);
        _rows.Show(TrackEntry.Of(_tracks.Selection), isSameLook);
        _tracks.SetRemove(canEdit ? _model.RemoveRows : null);
        _tracks.OnMove = canEdit && !_rule.IsActive ? MoveNeighbour : null;
        _reorder.Accept(canEdit && !_rule.IsActive ? PlaylistId : null, content.Paging == BrowsePaging.Done);
        _footer.Show(content.Paging);
        bool isComplete = content.Paging is BrowsePaging.Done or BrowsePaging.Failed;
        ShowNote(
            _rule.IsActive && _rows.Count == 0 && isComplete ? MakeNoResults()
            : content.Tracks.Count > 0 || content.Paging != BrowsePaging.Done ? null
            : playlist.IsOwned ? MakeNote(StringKeys.ThisPlaylistHasNoSongsYet)
            : MakeNote(StringKeys.ThisPlaylistIsEmpty, StringKeys.SongsAddedToItWillShowUpHere));
        ShowShelves(
            content.Sections,
            "Space24",
            shelf => _model.CanAddSuggestions ? new SuggestionsView(shelf, _context.Items, _scope, _model.Add) : MakeShelf(shelf));
    }

    private void ShowPodcast(PodcastPage podcast, EntityContent content)
    {
        AddListParts();
        _header.Show(podcast.Header, content.IsSaved, isFiltered: false, IsHeaderWide);
        _rows.Show([.. content.Episodes]);
        _footer.Show(content.Paging);
        ShowNote(content.Episodes.Count == 0 && content.Paging == BrowsePaging.Done ? MakeNote(StringKeys.ThisPodcastHasNoEpisodes) : null);
    }

    private void ShowArtist(ArtistPage artist, EntityContent content, bool isNew)
    {
        if (!isNew)
        {
            _artistHeader?.ShowSubscribed(content.IsSubscribed);
            return;
        }

        _artistHeader = new ArtistHeaderView(_model, artist, _context);
        _artistHeader.SetPageMargin(PageMargin);
        _artistHeader.ShowSubscribed(content.IsSubscribed);
        _outer.Children.Clear();
        _outer.Children.Add(_artistHeader);
        _outer.Children.Add(_body);
        _body.Children.Clear();
        if (artist.Shelves.Count == 0)
        {
            _body.Children.Add(MakeNote(StringKeys.NothingFromThisArtistYet));
        }

        _body.Children.Add(_shelves);
        ShowShelves([.. artist.Shelves.Select(shelf => shelf.HidingUncapturedMore())], "Space48", MakeShelf);
        if (artist.Description is { Length: > 0 } || artist.ViewCountText is not null)
        {
            _body.Children.Add(MakeAbout(artist));
        }
    }

    private void AddListParts()
    {
        if (_body.Children.Count == 0)
        {
            _body.Children.Add(_header);
            _body.Children.Add(_tip);
            _body.Children.Add(_list);
            _body.Children.Add(_shelves);
            _outer.Children.Add(_body);
        }
    }

    // ---- Rows ----

    private string? PlaylistId => _model.Kind is EntityKind.Playlist { BrowseId: var browseId } ? browseId : null;

    private UIElement ShowRow(object data, ItemViewPool pool)
    {
        if (data is Episode episode)
        {
            EpisodeRow episodeRow = pool.Take<EpisodeRow>();
            episodeRow.Show(episode, _context.Items);
            return episodeRow;
        }

        (string key, Track song, int? number) = (TrackEntry)data;
        bool canEdit = !IsAlbum && _model.CanEdit;
        TrackRow row = pool.Take<TrackRow>();
        row.Show(
            // The page lists only liked songs, and the server leaves the rating out.
            _model.IsLikedMusic ? song with { Rating = song.Rating ?? Rating.Like } : song,
            new TrackRowOptions(
                IsAlbum ? TrackRowDensity.Numbered : TrackRowDensity.Detailed,
                number,
                ShowsArtwork: !IsAlbum || _showsArtwork,
                IsCurrent: IsAlbum ? null : IsCurrentRow,
                List: _tracks.Selection,
                Key: key,
                Place: canEdit ? new ItemPlace.OwnPlaylistRow() : null,
                OnAction: action =>
                {
                    if (action == ItemAction.RemoveFromPlaylist)
                    {
                        _model.RemoveRows([key]);
                    }
                },
                SourcePlaylistId: canEdit ? PlaylistId : null),
            _context.Items);
        return row;
    }

    private TrackRow? RowOf(string key) =>
        RowIndexOf(key) is >= 0 and var index ? _repeater.GetOrCreateElement(index) as TrackRow : null;

    private int RowIndexOf(string key) => _tracks.Selection.Keys.ToList().IndexOf(key);

    private int RowIndexOf(Track song) => _tracks.Selection.Songs.ToList().IndexOf(song);

    private void MoveNeighbour(int from, int to)
    {
        (string row, string? before) = PlaylistDropTarget.NeighbourMove((from, to), _tracks.Selection.Keys);
        _model.MoveRows([row], before);
    }

    private void DropRows(TrackDrag drag, PlaylistDropTarget target) =>
        _model.MoveRows([.. drag.SetVideoIds], target.RowBelow(_tracks.Selection.Keys));

    private bool IsCurrentRow(Track track) => track.RowKey() == _currentKey;

    // ---- The rest of the page ----

    private void ShowShelves(EquatableList<Shelf> shelves, string spacingKey, Func<Shelf, FrameworkElement> make)
    {
        if (_shownShelves == shelves)
        {
            return;
        }

        _shownShelves = shelves;
        _shelfViews.Clear();
        _shelves.Children.Clear();
        _shelves.Spacing = AppResources.Get<double>(spacingKey);
        foreach (Shelf shelf in shelves)
        {
            _shelves.Children.Add(make(shelf));
        }
    }

    private ShelfView MakeShelf(Shelf shelf)
    {
        ShelfView view = new();
        view.Show(
            shelf,
            _context.Items,
            new ShelfOptions(PageMargin, HiddenArtistId: _model.Kind is EntityKind.Artist { BrowseId: var artistId } ? artistId : null, Scope: _scope));
        _shelfViews.Add(view);
        return view;
    }

    private void ShowNote(FrameworkElement? note) => _note.Child = note;

    private EmptyPageView MakeNoResults() => new(
        Strings.Format(StringKeys.NoResultsForValue, _filter.Text.Trim()), Strings.GetString(StringKeys.CheckTheSpellingOrTryANewSearch));

    private StackPanel MakeNote(string titleKey, string? messageKey = null)
    {
        StackPanel note = PageMessages.Stack("Space4");
        note.Padding = AppResources.Get<Thickness>("InlineErrorPadding");
        note.Children.Add(PageMessages.Text(Strings.GetString(titleKey), "BodyTextStyle", "TextPrimaryBrush"));
        if (messageKey is not null)
        {
            note.Children.Add(PageMessages.Text(Strings.GetString(messageKey), "CaptionTextStyle", "TextSecondaryBrush"));
        }

        return note;
    }

    private StackPanel MakeAbout(ArtistPage artist)
    {
        StackPanel about = new() { Spacing = AppResources.Get<double>("Space12") };
        TextBlock heading = new() { Text = Strings.GetString(StringKeys.About), Style = AppResources.Style("ShelfTitleTextStyle") };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        about.Children.Add(heading);
        if (artist.Description is { Length: > 0 } description)
        {
            about.Children.Add(new ExpandableText(description, Strings));
        }

        if (artist.ViewCountText is { } views)
        {
            about.Children.Add(new TextBlock
            {
                Text = views,
                Style = AppResources.Style("BodyTextStyle"),
                Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
            });
        }

        return about;
    }
}
