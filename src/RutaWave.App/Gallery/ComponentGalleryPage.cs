#if DEBUG
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Gallery;

/// <summary>Debug-only: every shared component in every state. Its own texts are not localised.</summary>
internal sealed partial class ComponentGalleryPage : UserControl
{
    private const double PageMargin = 32;

    private static readonly string[] Sections = ["Rows", "Cards", "Shelves", "States", "Skeletons", "2000 rows", "home", "explore", "charts", "artist"];

    private readonly IStrings _strings;
    private readonly GalleryHost _host;
    private readonly TextBlock _log;
    private readonly ScrollViewer _scroller;

    public ComponentGalleryPage(IStrings strings)
    {
        _strings = strings;
        _log = new TextBlock { Style = AppResources.Style("CaptionTextStyle"), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(_log, "GalleryLog");
        _host = new GalleryHost(strings, text => _log.Text = text);

        StackPanel bar = new() { Orientation = Orientation.Horizontal, Spacing = 4, Padding = new Thickness(PageMargin, 8, PageMargin, 8) };
        foreach (string section in Sections)
        {
            Button button = new() { Content = section, Style = AppResources.Style("PillButtonStyle") };
            button.Click += async (_, _) => await ShowAsync(section);
            bar.Children.Add(button);
        }

        CheckBox paused = new() { Content = "Paused", MinWidth = 0 };
        paused.Click += (_, _) => _host.SetPaused(paused.IsChecked == true);
        bar.Children.Add(paused);
        bar.Children.Add(_log);

        _scroller = new ScrollViewer { HorizontalScrollMode = ScrollMode.Disabled };
        Grid.SetRow(_scroller, 1);
        Grid root = new()
        {
            Background = AppResources.Get<Brush>("ThemeBaseBrush"),
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() },
        };
        root.Children.Add(bar);
        root.Children.Add(_scroller);
        Content = root;
        Loaded += (_, _) => Application.Current.UnhandledException += OnUnhandledException;
        Unloaded += (_, _) => Application.Current.UnhandledException -= OnUnhandledException;
        _ = ShowAsync(Sections[0]);
    }

    private static TextBlock Heading(string text) => new()
    {
        Text = text,
        Style = AppResources.Style("ShelfStraplineTextStyle"),
        Foreground = AppResources.Get<Brush>("TextTertiaryBrush"),
    };

    private async Task ShowAsync(string section)
    {
        try
        {
            await BuildAsync(section);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowError(ex);
        }
    }

    /// <summary>A broken component must not take the other sections down.</summary>
    private void ShowError(Exception ex)
    {
        TextBox error = new() { AcceptsReturn = true, IsReadOnly = true, Text = ex.ToString(), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(error, "GalleryError");
        _scroller.Content = error;
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        ShowError(e.Exception);
    }

    private async Task BuildAsync(string section)
    {
        StackPanel page = new() { Spacing = 24, Padding = new Thickness(PageMargin, 16, PageMargin, 48) };
        switch (section)
        {
            case "Rows":
                AddRows(page);
                break;
            case "Cards":
                AddCards(page);
                break;
            case "Shelves":
                AddShelves(page, GalleryFixtures.Shelves);
                break;
            case "States":
                AddStates(page);
                break;
            case "Skeletons":
                AddSkeletons(page);
                break;
            case "2000 rows":
                page.Children.Add(MakeLongList());
                break;
            default:
                AddShelves(page, await GalleryFixtures.PageAsync(section));
                break;
        }

        _scroller.Content = page;
        _ = _scroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void AddRows(StackPanel page)
    {
        SelectionScope scope = new();
        List<Track> songs = [.. GalleryFixtures.Songs.Select(song => song with { Rank = null })];
        _host.SetCurrent(new MusicItem.TrackItem(songs[1]));
        _host.SetPending(new MusicItem.TrackItem(songs[2]));
        _host.SetRating(songs[3], Rating.Like);
        songs[5] = songs[5] with { IsAvailable = false };
        songs[6] = songs[6] with { Title = GalleryFixtures.LongName + " " + GalleryFixtures.LongName };

        Add("Compact: plain, current, starting, liked, selected, unavailable, long", TrackRowDensity.Compact, songs);
        Add("Detailed", TrackRowDensity.Detailed, songs);
        Add("Numbered, a chart", TrackRowDensity.Numbered, [.. GalleryFixtures.Songs.Take(4)]);

        page.Children.Add(Heading("Numbered, an album without covers"));
        StackPanel album = new();
        for (int index = 0; index < 4; index++)
        {
            TrackRow row = new();
            row.Show(songs[index], new TrackRowOptions(TrackRowDensity.Numbered, index + 1, ShowsArtwork: false, HiddenArtistId: "UCpreview"), _host);
            album.Children.Add(row);
        }

        page.Children.Add(album);
        page.Children.Add(Heading("Artists, ranked artists"));
        StackPanel artists = new();
        foreach (Artist artist in GalleryFixtures.Artists.Concat(GalleryFixtures.RankedArtists.Take(4)))
        {
            ArtistRow row = new();
            row.Show(artist, artist.Rank is not null, _host);
            artists.Children.Add(row);
        }

        page.Children.Add(artists);
        page.Children.Add(Heading("Episodes: new, started, played, unavailable, with a linked show"));
        StackPanel episodes = new();
        foreach (Episode episode in GalleryFixtures.Episodes)
        {
            EpisodeRow row = new();
            row.Show(episode, _host);
            episodes.Children.Add(row);
        }

        page.Children.Add(episodes);

        void Add(string title, TrackRowDensity density, List<Track> tracks)
        {
            page.Children.Add(Heading(title));
            StackPanel rows = new();
            Dictionary<string, TrackRow> byKey = [];
            TrackListControls controls = new(_host, scope, byKey.GetValueOrDefault);
            controls.Selection.Show(tracks);
            controls.Listen(rows, isPage: false);
            foreach ((string key, Track track) in controls.Selection.Keys.Zip(tracks))
            {
                TrackRow row = byKey[key] = new TrackRow();
                row.Show(track, new TrackRowOptions(density, List: controls.Selection, Key: key), _host);
                rows.Children.Add(row);
            }

            controls.Selection.Toggle(controls.Selection.Keys[^3]);
            page.Children.Add(controls.Bar);
            page.Children.Add(rows);
        }
    }

    private void AddCards(StackPanel page)
    {
        _host.SetCurrent(GalleryFixtures.CardItems[0]);
        page.Children.Add(Heading("Album (playing), mix, artist, video with a 16:9 cover, liked music, long texts"));
        StackPanel cards = new() { Orientation = Orientation.Horizontal, Spacing = 16 };
        List<MusicItem> items =
        [
            .. GalleryFixtures.CardItems.Take(3),
            new MusicItem.TrackItem(GalleryFixtures.MakeSong(3) with { Subtitle = "Video • 12M views" }),
            new MusicItem.PlaylistItem(new Playlist(BrowseTarget.LikedMusic.BrowseId, "Liked music", "Auto playlist")),
            new MusicItem.PlaylistItem(new Playlist("RDCLAK2", GalleryFixtures.LongName, "Playlist • " + GalleryFixtures.LongName)),
        ];
        foreach (MusicItem item in items)
        {
            MusicCard card = new() { VerticalAlignment = VerticalAlignment.Top };
            card.Show(item, AppResources.Get<double>("CardSize"), _host);
            cards.Children.Add(card);
        }

        page.Children.Add(cards);
        page.Children.Add(Heading("Chips, filter field"));
        ChipRow chips = new();
        ShowChips(chips, GalleryFixtures.Chips);
        page.Children.Add(chips);
        ChipRow narrow = new() { Width = 480, HorizontalAlignment = HorizontalAlignment.Left };
        ShowChips(narrow, GalleryFixtures.Chips);
        page.Children.Add(narrow);

        StackPanel fields = new() { Orientation = Orientation.Horizontal, Spacing = 16 };
        foreach ((string text, bool isLoading) in new[] { ("", false), ("radio", false), ("radio", true) })
        {
            FilterField field = new() { Text = text, IsLoading = isLoading };
            field.ApplyStrings(_strings);
            fields.Children.Add(field);
        }

        page.Children.Add(fields);
    }

    private void ShowChips(ChipRow row, List<Chip> chips) => row.Show(chips, _strings, selected =>
    {
        _log.Text = $"Chip: {selected.Title}";
        ShowChips(row, [.. chips.Select(chip => chip with { IsSelected = chip.Title == selected.Title })]);
    });

    private void AddShelves(StackPanel page, IReadOnlyList<Shelf> shelves, bool isPlaceholder = false)
    {
        page.Spacing = 48;
        SelectionScope scope = new();
        foreach (Shelf shelf in shelves)
        {
            ShelfView view = new();
            view.Show(shelf, _host, new ShelfOptions(PageMargin, IsPlaceholder: isPlaceholder, Scope: scope));
            page.Children.Add(view);
        }
    }

    private void AddStates(StackPanel page)
    {
        void Retry() => _log.Text = "Retry";
        string title = _strings.GetString(StringKeys.CouldntLoadNewReleases);
        page.Children.Add(Heading("LoadErrorView, online and offline"));
        page.Children.Add(new LoadErrorView(title, _strings, isOnline: true, Retry));
        page.Children.Add(new LoadErrorView(title, _strings, isOnline: false, Retry));
        page.Children.Add(Heading("InlineErrorRow"));
        page.Children.Add(new InlineErrorRow(_strings, Retry));
        page.Children.Add(Heading("EmptyPageView"));
        page.Children.Add(new EmptyPageView(
            _strings.GetString(StringKeys.NoNewReleasesRightNow),
            _strings.GetString(StringKeys.NewReleasesChartsAndMoodsWillShowUpHereTryAgainLater)));
        page.Children.Add(Heading("PanelMessage"));
        page.Children.Add(new PanelMessage(
            _strings.GetString(StringKeys.NoNewReleasesRightNow),
            _strings.GetString(StringKeys.NewReleasesChartsAndMoodsWillShowUpHereTryAgainLater)));
    }

    private void AddSkeletons(StackPanel page)
    {
        AddShelves(
            page,
            [
                GalleryFixtures.Shelves[0],
                Placeholders.Shelf(ShelfLayout.Rows, 8),
                Placeholders.Shelf(ShelfLayout.Cards),
                GalleryFixtures.Shelves[3],
                Placeholders.Shelf(ShelfLayout.List, 3),
                Placeholders.Shelf(ShelfLayout.List, 3, ranked: true),
                Placeholders.Shelf(ShelfLayout.Grid),
            ],
            isPlaceholder: true);
        StackPanel rows = new();
        rows.Children.Add(Skeleton.ArtistRow());
        rows.Children.Add(Skeleton.ArtistRow(isRanked: true));
        rows.Children.Add(Skeleton.EpisodeRow());
        rows.Children.Add(Skeleton.Card(isArtist: true));
        page.Children.Add(rows);
    }

    private ItemsRepeater MakeLongList()
    {
        List<object> songs = [.. Enumerable.Range(1, 2000).Select(GalleryFixtures.MakeSong)];
        int made = 0;
        return new ItemsRepeater
        {
            ItemsSource = songs,
            Layout = new StackLayout(),
            TabFocusNavigation = KeyboardNavigationMode.Local,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
            ItemTemplate = new ItemViewFactory((data, pool) =>
            {
                TrackRow row = pool.Take<TrackRow>();
                if (!row.IsLoaded)
                {
                    made++;
                    _log.Text = string.Create(CultureInfo.InvariantCulture, $"{made} rows made");
                }

                row.Show((Track)data, new TrackRowOptions(TrackRowDensity.Detailed), _host);
                return row;
            }),
        };
    }
}
#endif
