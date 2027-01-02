using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using RutaWave.App.Components;
using RutaWave.App.Shell;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Browse;

/// <summary>Home, Explore and every other page of shelves (macOS <c>BrowseScreen</c>, <c>ChartsScreen</c>).</summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI page; leaving the window releases the field.")]
internal sealed partial class ShelvesPage : RoutePage
{
    private readonly BrowseViewModel _model;
    private readonly IItemHost _host;
    private readonly Task? _pushEnd;
    private readonly ScrollViewer _scroller;
    private readonly Rectangle _gradient;
    private readonly StackPanel _page;
    private readonly StackPanel _header;
    private readonly Border _footer;
    private readonly List<ShelfView> _shelves = [];
    private BrowseState? _shown;
    private BrowseContent? _shownContent;
    private ComboBox? _country;
    private CancellationTokenSource? _load;
    private PageLayout _layout;
    private bool _isFollowing;

    /// <param name="isPushed">The page slides in, and shows nothing new until it has stopped.</param>
    public ShelvesPage(BrowseViewModel model, IItemHost host, bool isPushed)
    {
        _model = model;
        _host = host;
        _pushEnd = isPushed ? Task.Delay(MotionHelper.PushDuration) : null;
        _gradient = new Rectangle
        {
            Height = AppResources.Get<double>("HeaderGradientHeight"),
            VerticalAlignment = VerticalAlignment.Top,
            Fill = AppResources.Get<Brush>("HeaderGradientBrush"),
            IsHitTestVisible = false,
        };
        _header = new StackPanel { Spacing = AppResources.Get<double>("Space16") };
        _footer = new Border { MinHeight = 1 };
        _page = MakeStack();
        _scroller = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _scroller.ViewChanged += (_, _) => LoadMoreNearTheEnd();
        _scroller.SizeChanged += (_, _) => LoadMoreNearTheEnd();
        _page.SizeChanged += (_, _) => LoadMoreNearTheEnd();
        Content = _scroller;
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
        foreach (ShelfView shelf in _shelves)
        {
            shelf.SetPageMargin(PageMargin);
        }

        ApplyPadding();
    }

    public override void ScrollToTop() => _ = _scroller.ChangeView(null, 0, null, !MotionHelper.AreAnimationsEnabled);

    private static StackPanel MakeStack() => new() { Spacing = AppResources.Get<double>("Space48") };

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
            case nameof(BrowseViewModel.State):
                Show(_model.State);
                break;
            case nameof(BrowseViewModel.LoadKey):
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
        if (_isFollowing && _shownContent is not null && _scroller.ViewportHeight > 0
            && _scroller.ScrollableHeight - _scroller.VerticalOffset <= _scroller.ViewportHeight)
        {
            _model.LoadMore();
        }
    }

    // ---- States ----

    private void Show(BrowseState state)
    {
        if (ReferenceEquals(_shown, state))
        {
            return;
        }

        _shown = state;
        switch (state)
        {
            case BrowseState.Loaded { Content: var content }:
                ShowContent(content);
                break;
            case BrowseState.Loading:
                ShowInstead(MakeSkeleton(BrowseSkeleton.Of(_model.Source)), VerticalAlignment.Top, isScrolling: false);
                break;
            case BrowseState.Empty:
                (string title, string message) = _model.Source.EmptyKeys();
                ShowInstead(new EmptyPageView(Strings.GetString(title), Strings.GetString(message)), VerticalAlignment.Center);
                break;
            case BrowseState.Failed:
                ShowInstead(
                    new LoadErrorView(Strings.GetString(_model.Source.ErrorTitleKey()), Strings, isOnline: true, _model.Retry),
                    VerticalAlignment.Center);
                break;
        }
    }

    private void ShowInstead(FrameworkElement view, VerticalAlignment alignment, bool isScrolling = true)
    {
        _shownContent = null;
        _shelves.Clear();
        _page.Children.Clear();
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
        // The content reaches under the title bar and the player bar. The padding is inside it, so that the gradient starts at the window's top.
        Thickness padding = new(PageMargin, _layout.TopClearance + PageMargin, PageMargin, _layout.BottomClearance + PageMargin);
        switch (_scroller.Content)
        {
            case Grid:
                _page.Padding = padding;
                break;
            case StackPanel skeleton:
                skeleton.Padding = padding;
                break;
            case FrameworkElement message:
                message.Margin = padding;
                break;
        }
    }

    private StackPanel MakeSkeleton(BrowseSkeleton skeleton)
    {
        StackPanel page = MakeStack();
        StackPanel header = new() { Spacing = AppResources.Get<double>("Space16") };
        if (skeleton.HasTitle)
        {
            header.Children.Add(Skeleton.PageTitle());
        }

        if (skeleton.HasCountry)
        {
            header.Children.Add(Skeleton.Pill());
        }

        if (skeleton.HasChips)
        {
            header.Children.Add(Skeleton.Chips(6));
        }

        if (header.Children.Count > 0)
        {
            page.Children.Add(header);
        }

        foreach (Shelf shelf in skeleton.Shelves)
        {
            page.Children.Add(MakeShelf(shelf, isPlaceholder: true));
        }

        return page;
    }

    // ---- Content ----

    private void ShowContent(BrowseContent content)
    {
        BrowseContent? old = _shownContent;
        _shownContent = content;
        if (old is null)
        {
            _page.Children.Clear();
            _page.Children.Add(_header);
            _page.Children.Add(_footer);
        }

        if (old is null || old.Title != content.Title || old.Chips != content.Chips || old.Countries != content.Countries)
        {
            ShowHeader(content);
        }

        SelectCountry(content);
        ShowShelves(content, old);
        ShowFooter(content.Paging);
        if (old is null)
        {
            _gradient.Visibility = _model.Source is BrowseSource.Home { ChipParams: not null } ? Visibility.Visible : Visibility.Collapsed;
            (_gradient.Parent as Panel)?.Children.Clear();
            Grid body = new();
            body.Children.Add(_gradient);
            body.Children.Add(_page);
            SetContent(body, VerticalAlignment.Top, isScrolling: true);
        }
    }

    private void ShowHeader(BrowseContent content)
    {
        _header.Children.Clear();
        _country = null;
        if (content.Title is { } title)
        {
            TextBlock heading = new() { Text = title, Style = AppResources.Style("DisplayTextStyle"), TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
            _header.Children.Add(heading);
        }

        if (content.Countries.Count > 0)
        {
            _country = new ComboBox();
            AutomationProperties.SetName(_country, Strings.GetString(StringKeys.Country));
            foreach (ChartCountry country in content.Countries)
            {
                _country.Items.Add(country.Name);
            }

            _country.SelectionChanged += OnCountryChanged;
            StackPanel picker = new() { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space8") };
            picker.Children.Add(new TextBlock
            {
                Text = Strings.GetString(StringKeys.Country),
                Style = AppResources.Style("ButtonTextStyle"),
                VerticalAlignment = VerticalAlignment.Center,
            });
            picker.Children.Add(_country);
            _header.Children.Add(picker);
        }

        if (content.Chips.Count > 0)
        {
            ChipRow chips = new();
            chips.Show(content.Chips, Strings, _model.SelectChip);
            _header.Children.Add(chips);
        }

        _header.Visibility = _header.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectCountry(BrowseContent content)
    {
        if (_country is not null)
        {
            _country.SelectedIndex = content.Countries.ToList().FindIndex(country => country.Code == content.SelectedCountry);
        }
    }

    private void OnCountryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_country is { SelectedIndex: >= 0 and var index } && _shownContent is { } content
            && content.Countries[index].Code is var code && code != content.SelectedCountry)
        {
            _model.SelectCountry(code);
        }
    }

    /// <summary>The next part of a page goes after the shelves already there, which keep their place and position.</summary>
    private void ShowShelves(BrowseContent content, BrowseContent? old)
    {
        int kept = old is not null && old.Shelves.Count <= content.Shelves.Count
            && content.Shelves.Take(old.Shelves.Count).SequenceEqual(old.Shelves) ? _shelves.Count : 0;
        if (kept == 0)
        {
            foreach (ShelfView shelf in _shelves)
            {
                _page.Children.Remove(shelf);
            }

            _shelves.Clear();
        }

        foreach (Shelf shelf in content.Shelves.Skip(kept))
        {
            ShelfView view = MakeShelf(shelf, isPlaceholder: false);
            _shelves.Add(view);
            _page.Children.Insert(_page.Children.Count - 1, view);
        }
    }

    private ShelfView MakeShelf(Shelf shelf, bool isPlaceholder)
    {
        ShelfView view = new();
        view.Show(shelf, _host, new ShelfOptions(PageMargin, IsPlaceholder: isPlaceholder));
        return view;
    }

    private void ShowFooter(BrowsePaging paging)
    {
        _footer.Visibility = paging == BrowsePaging.Done ? Visibility.Collapsed : Visibility.Visible;
        _footer.Child = paging switch
        {
            BrowsePaging.Loading => new ProgressRing
            {
                Width = AppResources.Get<double>("Space16"),
                Height = AppResources.Get<double>("Space16"),
                HorizontalAlignment = HorizontalAlignment.Center,
            },
            BrowsePaging.Failed => new InlineErrorRow(Strings, _model.RetryMore),
            _ => null,
        };
    }
}
