using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.App.Shell;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;

namespace RutaWave.App.Search;

/// <summary>The results of a search: a top result and a section per type, or one filtered list (macOS <c>SearchScreen</c>).</summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI page; leaving the window releases the field.")]
internal sealed partial class SearchPage : RoutePage
{
    private const int PrefetchItems = 10;

    private readonly SearchViewModel _model;
    private readonly NavigationModel _navigation;
    private readonly IItemHost _host;
    private readonly Task _pushEnd = Task.Delay(MotionHelper.PushDuration);
    private readonly SelectionScope _scope = new();
    private readonly Border _chips = new();
    private readonly Border _bar = new();
    private readonly ScrollViewer _scroller;
    private readonly PagingFooter _footer;
    private readonly List<ShelfView> _carousels = [];
    private SearchState? _shown;
    private SearchContent? _shownContent;
    private EquatableList<Chip> _shownChips;
    private TopResultCard? _topResult;
    private ShelfView? _list;
    private CancellationTokenSource? _load;
    private PageLayout _layout;
    private bool _isFollowing;

    public SearchPage(SearchViewModel model, NavigationModel navigation, IItemHost host)
    {
        _model = model;
        _navigation = navigation;
        _host = host;
        _footer = new PagingFooter(Strings, model.RetryMore);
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
        Grid.SetRow(_bar, 1);
        Grid.SetRow(_scroller, 2);
        page.Children.Add(_chips);
        page.Children.Add(_bar);
        page.Children.Add(_scroller);
        Content = page;
        TrackListControls.Listen(this, () => _list?.Tracks, isPage: true);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private double PageMargin => AppResources.Get<double>(_layout.WidthStep >= AppResources.Get<double>("WidePageWidth") ? "Space32" : "Space24");

    private IStrings Strings => _host.Strings;

    public override void ApplyLayout(PageLayout layout)
    {
        if (_layout == layout)
        {
            return;
        }

        _layout = layout;
        foreach (ShelfView carousel in _carousels)
        {
            carousel.SetPageMargin(PageMargin);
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
        _model.PropertyChanged += OnModelChanged;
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
        StopLoad();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SearchViewModel.State):
                Show(_model.State);
                break;
            case nameof(SearchViewModel.LoadKey):
                StartLoad();
                break;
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
        if (!_isFollowing || _scroller.ViewportHeight <= 0 || _list is not { } list || _shownContent is not { Items.Count: > 0 and var count })
        {
            return;
        }

        double prefetched = list.ActualHeight * PrefetchItems / count;
        if (_scroller.ScrollableHeight - _scroller.VerticalOffset <= prefetched)
        {
            _model.LoadMore();
        }
    }

    // ---- States ----

    private void Show(SearchState state)
    {
        if (ReferenceEquals(_shown, state))
        {
            return;
        }

        _shown = state;
        ShowChips(state);
        switch (state)
        {
            case SearchState.Loaded { Content: var content }:
                if (_shownContent is not { } old || !Update(old, content))
                {
                    ShowContent(content);
                }

                _shownContent = content;
                _footer.Show(content.Paging);
                break;
            case SearchState.Loading:
                Forget();
                ShowInstead(MakeSkeleton(), VerticalAlignment.Top, isScrolling: false);
                break;
            case SearchState.Empty:
                Forget();
                ShowInstead(
                    new EmptyPageView(
                        Strings.Format(StringKeys.NoResultsForValue, _model.Query),
                        Strings.GetString(StringKeys.CheckTheSpellingOrTryANewSearch)),
                    VerticalAlignment.Center);
                break;
            case SearchState.Failed:
                Forget();
                ShowInstead(
                    new LoadErrorView(Strings.GetString(StringKeys.CouldntLoadSearchResults), Strings, isOnline: true, _model.Retry),
                    VerticalAlignment.Center);
                break;
        }
    }

    private void ShowInstead(FrameworkElement view, VerticalAlignment alignment, bool isScrolling = true)
    {
        _scroller.Content = view;
        _scroller.VerticalContentAlignment = alignment;
        _scroller.VerticalScrollMode = isScrolling ? ScrollMode.Enabled : ScrollMode.Disabled;
        _scroller.VerticalScrollBarVisibility = isScrolling ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        ApplyPadding();
        _ = _scroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void Forget()
    {
        (_footer.Parent as Panel)?.Children.Remove(_footer);
        _shownContent = null;
        _topResult = null;
        _list = null;
        _bar.Child = null;
        _carousels.Clear();
    }

    private void ApplyPadding()
    {
        // The chips stay above the results, which scroll under the player bar but not under them.
        double margin = PageMargin;
        bool hasChips = _chips.Child is not null;
        _chips.Padding = hasChips ? new Thickness(margin, _layout.TopClearance + margin, margin, AppResources.Get<double>("Space16")) : default;
        Thickness padding = new(
            margin, hasChips ? margin : _layout.TopClearance + margin, margin, _layout.BottomClearance + margin);
        switch (_scroller.Content)
        {
            case StackPanel page:
                page.Padding = padding;
                break;
            case FrameworkElement message:
                message.Margin = padding;
                break;
        }
    }

    private void ShowChips(SearchState state)
    {
        EquatableList<Chip> chips = _model.ChipItems();
        if (chips.Count > 0)
        {
            if (chips != _shownChips)
            {
                if (_chips.Child is not ChipRow row)
                {
                    _chips.Child = row = new ChipRow();
                }

                row.Show(chips, Strings, chip => _model.SelectChip(chip, _navigation));
            }
        }
        else
        {
            _chips.Child = state is SearchState.Loading ? Skeleton.Chips(6) : null;
        }

        _shownChips = chips;
    }

    // ---- Content ----

    private static StackPanel MakeStack() => new() { Spacing = AppResources.Get<double>("Space32") };

    private static StackPanel MakeSection(FrameworkElement header, FrameworkElement body)
    {
        StackPanel section = new() { Spacing = AppResources.Get<double>("Space16") };
        section.Children.Add(header);
        section.Children.Add(body);
        return section;
    }

    private static TextBlock MakeHeading(string title)
    {
        TextBlock heading = new()
        {
            Text = title,
            Style = AppResources.Style("ShelfTitleTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        return heading;
    }

    private ShelfView MakeShelf(ShelfLayout layout, EquatableList<MusicItem> items, bool isPlaceholder = false, bool isWholePage = false)
    {
        ShelfView shelf = new();
        shelf.Show(
            new Shelf(null, layout, items),
            _host,
            new ShelfOptions(PageMargin, ShowsEpisodeRows: true, IsPlaceholder: isPlaceholder, Scope: _scope, IsWholePage: isWholePage));
        if (layout == ShelfLayout.Cards)
        {
            _carousels.Add(shelf);
        }

        return shelf;
    }

    private void ShowContent(SearchContent content)
    {
        Forget();
        StackPanel page = MakeStack();
        // The chips and the bar are above the results.
        TrackListControls.KeepClear(page, () => (0, _layout.BottomClearance));
        ShowInstead(page, VerticalAlignment.Top);
        if (content.Correction is { } correction)
        {
            page.Children.Add(MakeCorrection(correction));
        }

        if (content.IsFiltered)
        {
            _list = MakeShelf(LayoutOf(content.Items), content.Items, isWholePage: true);
            _bar.Child = _list.Tracks?.Bar;
            _list.SizeChanged += (_, _) => LoadMoreNearTheEnd();
            page.Children.Add(_list);
            page.Children.Add(_footer);
            return;
        }

        if (content.TopResult is { } top)
        {
            _topResult = new TopResultCard(top, content.IsTopResultSubscribed, _host, _model.ToggleTopResultSubscribed);
            page.Children.Add(MakeSection(MakeHeading(Strings.GetString(StringKeys.TopResult)), _topResult));
        }

        foreach (SearchSection section in content.Sections)
        {
            ShelfLayout layout = section.Kind is SearchSectionKind.Songs or SearchSectionKind.Videos or SearchSectionKind.Episodes
                ? ShelfLayout.List
                : ShelfLayout.Cards;
            page.Children.Add(MakeSection(MakeHeader(section), MakeShelf(layout, section.Items)));
        }
    }

    /// <summary>The next part of a list, or a changed subscription: everything shown keeps its place.</summary>
    private bool Update(SearchContent old, SearchContent content)
    {
        int shown = old.Items.Count;
        if (content with { Items = old.Items, Paging = old.Paging, IsTopResultSubscribed = old.IsTopResultSubscribed } != old
            || LayoutOf(content.Items) != LayoutOf(old.Items)
            || !content.Items.Take(shown).SequenceEqual(old.Items))
        {
            return false;
        }

        _list?.Append(content.Items.Skip(shown));
        if (content.IsTopResultSubscribed is { } isSubscribed)
        {
            _topResult?.ShowSubscribed(isSubscribed);
        }

        return true;
    }

    /// <summary>Rows for tracks alone or episodes alone, cards for anything else.</summary>
    private static ShelfLayout LayoutOf(EquatableList<MusicItem> items) =>
        items.All(item => item is MusicItem.TrackItem) || items.All(item => item is MusicItem.EpisodeItem)
            ? ShelfLayout.List
            : ShelfLayout.Grid;

    private FrameworkElement MakeHeader(SearchSection section)
    {
        TextBlock heading = MakeHeading(Strings.GetString(section.Kind.TitleKey()));
        if (section.ShowAllParams is not { } filter)
        {
            return heading;
        }

        Button showAll = new() { Content = Strings.GetString(StringKeys.ShowAll), Style = AppResources.Style("PillButtonStyle") };
        showAll.Click += (_, _) => _navigation.Push(new Route.Search(_model.Query, filter));
        Grid header = new() { ColumnSpacing = AppResources.Get<double>("Space16") };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(showAll, 1);
        header.Children.Add(heading);
        header.Children.Add(showAll);
        return header;
    }

    private StackPanel MakeCorrection(SearchCorrection correction)
    {
        StackPanel lines = new() { Spacing = AppResources.Get<double>("Space4") };
        lines.Children.Add(new TextBlock
        {
            Text = Strings.Format(StringKeys.ShowingResultsForValue, correction.CorrectedQuery),
            Style = AppResources.Style("TitleTextStyle"),
            TextWrapping = TextWrapping.Wrap,
        });
        Button original = new()
        {
            Content = Strings.Format(StringKeys.SearchInsteadForValue, correction.OriginalQuery),
            Style = AppResources.Style("LinkButtonStyle"),
        };
        original.Click += (_, _) => _navigation.Push(new Route.Search(correction.OriginalQuery, correction.OriginalParams));
        lines.Children.Add(original);
        return lines;
    }

    private StackPanel MakeSkeleton()
    {
        MusicItem track = new MusicItem.TrackItem(new Track(VideoId.Create("placeholder"), ""));
        MusicItem episode = new MusicItem.EpisodeItem(new Episode(VideoId.Create("placeholder"), ""));
        ShelfView Placeholder(ShelfLayout layout, MusicItem item, int count) =>
            MakeShelf(layout, [.. Enumerable.Repeat(item, count)], isPlaceholder: true);

        StackPanel page = MakeStack();
        if (_model.IsAllSelected)
        {
            page.Children.Add(MakeSection(Skeleton.ShelfTitle(), TopResultCard.Placeholder()));
            page.Children.Add(Placeholder(ShelfLayout.List, track, SearchSections.RowLimit));
            page.Children.Add(Placeholder(ShelfLayout.Cards, track, 8));
            return page;
        }

        page.Children.Add(SearchSections.KindOf(_model.Filter) switch
        {
            SearchSectionKind.Albums or SearchSectionKind.Artists or SearchSectionKind.Playlists or SearchSectionKind.Podcasts =>
                Placeholder(ShelfLayout.Grid, track, 12),
            SearchSectionKind.Episodes => Placeholder(ShelfLayout.List, episode, 8),
            _ => Placeholder(ShelfLayout.List, track, 8),
        });
        return page;
    }
}
