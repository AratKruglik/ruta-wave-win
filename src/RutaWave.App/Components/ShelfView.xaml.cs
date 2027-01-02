using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>A titled section of a page: a carousel of cards or rows, a grid, a list, or navigation tiles.</summary>
public sealed partial class ShelfView : UserControl
{
    private Shelf? _shelf;
    private ShelfOptions _options = new();
    private IItemHost? _host;
    private Carousel? _carousel;
    private ObservableCollection<object>? _items;

    public ShelfView() => InitializeComponent();

    internal void Show(Shelf shelf, IItemHost host, ShelfOptions? options = null)
    {
        _shelf = shelf;
        _host = host;
        _options = options ?? new ShelfOptions();
        ShowHeader(shelf, host.Strings);

        _carousel = null;
        LeftArrow.Visibility = RightArrow.Visibility = Visibility.Collapsed;
        Body.Children.Clear();
        Body.Children.Add(MakeBody(shelf, host));
    }

    /// <summary>The next part of a grid or a list; the items already there keep their place.</summary>
    internal void Append(IEnumerable<MusicItem> items)
    {
        foreach (MusicItem item in items)
        {
            _items!.Add(item);
        }
    }

    internal void SetPageMargin(double margin)
    {
        _options = _options with { PageMargin = margin };
        _carousel?.SetPageMargin(margin);
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private static List<object> ItemsOf(Shelf shelf) => [.. shelf.Items];

    /// <summary>A list as tall as its items; the page around it scrolls, and only the rows near the visible part exist.</summary>
    private static ItemsRepeater MakeRepeater(IEnumerable<object> items, VirtualizingLayout layout, Func<object, ItemViewPool, UIElement> show) => new()
    {
        ItemsSource = items,
        Layout = layout,
        ItemTemplate = new ItemViewFactory(show),
        TabFocusNavigation = KeyboardNavigationMode.Local,
        XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
    };

    private void ShowHeader(Shelf shelf, IStrings strings)
    {
        bool isPlaceholder = _options.IsPlaceholder;
        Header.Visibility = VisibleIf(shelf.Title is not null || shelf.Strapline is not null);
        StraplineText.Text = shelf.Strapline?.ToUpper(CultureInfo.CurrentCulture) ?? "";
        StraplineText.Visibility = VisibleIf(shelf.Strapline is not null && !isPlaceholder);
        TitleText.Text = shelf.Title ?? "";
        TitleText.Visibility = VisibleIf(shelf.Title is not null && !isPlaceholder);
        TitlePlaceholder.Child = isPlaceholder && shelf.Title is not null ? Skeleton.ShelfTitle() : null;
        TitlePlaceholder.Visibility = VisibleIf(TitlePlaceholder.Child is not null);

        ShowAllButton.Content = strings.GetString(StringKeys.ShowAll);
        ShowAllButton.Visibility = VisibleIf(shelf.More is not null && !isPlaceholder);
        ToolTipService.SetToolTip(LeftArrow, strings.GetString(StringKeys.ScrollLeft));
        ToolTipService.SetToolTip(RightArrow, strings.GetString(StringKeys.ScrollRight));
        AutomationProperties.SetName(this, isPlaceholder ? "" : shelf.Title ?? shelf.Strapline ?? "");
    }

    private FrameworkElement MakeBody(Shelf shelf, IItemHost host)
    {
        switch (shelf.Kind())
        {
            case ShelfKind.ExploreTiles:
                return new ExploreTiles(shelf.Links(), host.Open, _options.IsPlaceholder);
            case ShelfKind.LinkGrid:
                return new LinkChipGrid(shelf.Links(), shelf.More is null ? null : 2, host.Open, _options.IsPlaceholder);
        }

        switch (shelf.Layout)
        {
            case ShelfLayout.Cards:
                return MakeCarousel(ItemsOf(shelf), "CardSize", ShowCard, ResizeCard);
            case ShelfLayout.Rows when !_options.IsPanel:
                bool isArtists = shelf.Items.Count > 0 && shelf.Items[0] is MusicItem.ArtistItem;
                List<object> columns = [.. shelf.Items.Chunk((int)AppResources.Get<double>("QuickPickRows")).Select(rows => new ItemColumn(rows))];
                return MakeCarousel(columns, isArtists ? "ArtistColumnMinWidth" : "RowColumnMinWidth", ShowColumn, ResizeColumn);
            case ShelfLayout.Grid:
                return MakeGrid(_items = [.. shelf.Items]);
            default:
                return MakeRepeater(_items = [.. shelf.Items], new StackLayout(), ShowRow);
        }
    }

    private Carousel MakeCarousel(
        List<object> items, string minimumKey, Func<object, ItemViewPool, UIElement> show, Action<UIElement, double> resize)
    {
        _carousel = new Carousel(items, AppResources.Get<double>(minimumKey), _options.PageMargin, show, resize);
        _carousel.Moved += OnCarouselMoved;
        return _carousel;
    }

    private ItemsRepeater MakeGrid(ObservableCollection<object> items)
    {
        double minimum = AppResources.Get<double>("CardSize");
        double spacing = AppResources.Get<double>("Space16");
        UniformGridLayout layout = new() { MinColumnSpacing = spacing, MinRowSpacing = AppResources.Get<double>("Space24") };
        double width = minimum;
        ItemsRepeater repeater = MakeRepeater([], layout, (item, pool) =>
        {
            UIElement card = ShowCard(item, pool);
            ResizeCard(card, width);
            return card;
        });
        repeater.SizeChanged += (_, e) =>
        {
            double fitted = Math.Floor(ShelfGeometry.Fit(e.NewSize.Width, minimum, spacing).ItemWidth);
            if (fitted == width && ReferenceEquals(repeater.ItemsSource, items))
            {
                return;
            }

            width = fitted;
            layout.MinItemWidth = width;
            // Two lines of subtitle, so that a longer one later in the grid has room.
            layout.MinItemHeight = width + Skeleton.CardTextHeight;
            for (int index = 0; index < items.Count; index++)
            {
                if (repeater.TryGetElement(index) is { } card)
                {
                    ResizeCard(card, width);
                }
            }

            repeater.ItemsSource = items;
        };
        repeater.HorizontalAlignment = HorizontalAlignment.Stretch;
        return repeater;
    }

    private UIElement ShowCard(object data, ItemViewPool pool)
    {
        if (_options.IsPlaceholder)
        {
            return Skeleton.Card();
        }

        MusicCard card = pool.Take<MusicCard>();
        card.Show((MusicItem)data, AppResources.Get<double>("CardSize"), _host!);
        return card;
    }

    private UIElement ShowColumn(object data, ItemViewPool pool)
    {
        ColumnView column = pool.Take<ColumnView>();
        column.Show((ItemColumn)data, ShowRow);
        return column;
    }

    private UIElement ShowRow(object data, ItemViewPool pool)
    {
        IItemHost host = _host!;
        switch (data)
        {
            case MusicItem.TrackItem { Value: var track }:
                TrackRowDensity density = track.Rank is not null ? TrackRowDensity.Numbered
                    : _shelf!.Layout == ShelfLayout.List ? TrackRowDensity.Detailed
                    : TrackRowDensity.Compact;
                if (_options.IsPlaceholder)
                {
                    return Skeleton.TrackRow(density);
                }

                TrackRow row = pool.Take<TrackRow>();
                row.Show(
                    track,
                    new TrackRowOptions(density, HiddenArtistId: _options.HiddenArtistId, StartsRadio: _shelf!.Layout == ShelfLayout.Rows),
                    host);
                return row;
            case MusicItem.ArtistItem { Value: { Rank: not null } artist }:
                ArtistRow artistRow = pool.Take<ArtistRow>();
                artistRow.Show(artist, isRanked: true, host);
                return artistRow;
            case MusicItem.EpisodeItem { Value: var episode } when _options.ShowsEpisodeRows:
                if (_options.IsPlaceholder)
                {
                    return Skeleton.EpisodeRow();
                }

                EpisodeRow episodeRow = pool.Take<EpisodeRow>();
                episodeRow.Show(episode, host);
                return episodeRow;
            default:
                return ShowCard(data, pool);
        }
    }

    private static void ResizeCard(UIElement view, double width)
    {
        if (view is MusicCard card)
        {
            card.Resize(width);
        }
        else
        {
            Skeleton.ResizeCard((FrameworkElement)view, width);
        }
    }

    private static void ResizeColumn(UIElement view, double width) => ((FrameworkElement)view).Width = width;

    private void OnCarouselMoved(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _carousel) || _carousel is not { } carousel)
        {
            return;
        }

        LeftArrow.Visibility = RightArrow.Visibility = VisibleIf(carousel.IsOverflowing && !_options.IsPlaceholder);
        LeftArrow.IsEnabled = carousel.CanScrollLeft;
        RightArrow.IsEnabled = carousel.CanScrollRight;
    }

    private void OnShowAllClick(object sender, RoutedEventArgs e)
    {
        if (_shelf?.More is { } more)
        {
            _host?.Open(more);
        }
    }

    private void OnLeftClick(object sender, RoutedEventArgs e) => _carousel?.Page(-1);

    private void OnRightClick(object sender, RoutedEventArgs e) => _carousel?.Page(1);
}
