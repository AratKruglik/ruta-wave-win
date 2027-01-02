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
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;

namespace RutaWave.App.Library;

/// <summary>The played songs by day (macOS <c>HistoryScreen</c>). Selection and the rest of the row menu are row 4.11.</summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI page; leaving the window releases the field.")]
internal sealed partial class HistoryPage : RoutePage
{
    private const int SkeletonRows = 8;

    private readonly HistoryViewModel _model;
    private readonly PageContext _context;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Task _pushEnd = Task.Delay(MotionHelper.PushDuration);
    private readonly ScrollViewer _scroller;
    private readonly ItemsRepeater _repeater;
    private readonly RepeaterItems _rows;
    private StackPanel? _page;
    private HistoryState? _shown;
    private CancellationTokenSource? _load;
    private PageLayout _layout;
    private bool _isFollowing;

    public HistoryPage(HistoryViewModel model, PageContext context)
    {
        _model = model;
        _context = context;
        _repeater = new ItemsRepeater
        {
            Layout = new StackLayout { Spacing = AppResources.Get<double>("Space8") },
            ItemTemplate = new ItemViewFactory(ShowRow),
            TabFocusNavigation = KeyboardNavigationMode.Local,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
        };
        _rows = new RepeaterItems(_repeater);
        _scroller = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Content = _scroller;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private IStrings Strings => _context.Items.Strings;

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
        _context.Navigation.SetReveal(_owner, ScrollToCurrent, new Route.History());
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
        _context.Navigation.ClearReveal(_owner);
        StopLoad();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(HistoryViewModel.State):
                Show(_model.State);
                break;
            case nameof(HistoryViewModel.LoadKey):
                StartLoad();
                break;
        }
    }

    /// <summary>Every visit asks again: songs were played since.</summary>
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

    // ---- The playing row ----

    /// <summary>The newest entry wins: the queue position says nothing about the order here.</summary>
    private bool ScrollToCurrent()
    {
        VideoId? wanted = _context.NowPlaying.TrackToReveal;
        int index = _isFollowing && _shown is HistoryState.Loaded
            ? Enumerable.Range(0, _rows.Count).FirstOrDefault(i => _rows[i] is HistoryEntry { Song.VideoId: var id } && id == wanted, -1)
            : -1;
        if (index < 0)
        {
            return false;
        }

        // The headings between the rows have the height of their text, so the row itself has to exist to tell its place.
        UIElement row = _repeater.GetOrCreateElement(index);
        row.UpdateLayout();
        row.StartBringIntoView(new BringIntoViewOptions
        {
            VerticalAlignmentRatio = 0.5,
            AnimationDesired = MotionHelper.AreAnimationsEnabled,
        });
        return true;
    }

    // ---- States ----

    private void Show(HistoryState state)
    {
        if (ReferenceEquals(_shown, state))
        {
            return;
        }

        bool wasLoaded = _shown is HistoryState.Loaded;
        _shown = state;
        switch (state)
        {
            case HistoryState.Loaded { Days: var days }:
                _rows.Show(RowsOf(days));
                if (!wasLoaded)
                {
                    ShowPage(_repeater);
                }

                break;
            case HistoryState.Loading:
                ShowPage(MakeSkeleton(), isScrolling: false);
                break;
            case HistoryState.Empty:
                ShowPage(LibraryTitles.Hint(Strings.GetString(StringKeys.SongsYouPlayAppearHere)));
                break;
            case HistoryState.Failed:
                _page?.Children.Clear();
                _page = null;
                SetContent(
                    new LoadErrorView(Strings.GetString(StringKeys.CouldntLoadHistory), Strings, isOnline: true, _model.Retry),
                    VerticalAlignment.Center,
                    isScrolling: true);
                break;
        }
    }

    private static List<object> RowsOf(EquatableList<HistoryDay> days)
    {
        List<object> rows = [];
        foreach (HistoryDay day in days)
        {
            rows.Add(new DayHeading(day.Title, IsFirst: rows.Count == 0));
            rows.AddRange(day.Entries);
        }

        return rows;
    }

    private void ShowPage(FrameworkElement body, bool isScrolling = true)
    {
        // Asking the list for its parent is no use: a page already out of the window is not reported.
        _page?.Children.Clear();
        _page = new StackPanel { Spacing = AppResources.Get<double>("Space24") };
        _page.Children.Add(LibraryTitles.Page(Strings.GetString(StringKeys.History)));
        _page.Children.Add(body);
        SetContent(_page, VerticalAlignment.Top, isScrolling);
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
        Thickness padding = new(margin, _layout.TopClearance + margin, margin, _layout.BottomClearance + margin);
        if (_page is not null)
        {
            _page.Padding = padding;
        }
        else if (_scroller.Content is FrameworkElement message)
        {
            message.Margin = padding;
        }
    }

    private static StackPanel MakeSkeleton()
    {
        StackPanel day = new() { Spacing = AppResources.Get<double>("Space8") };
        day.Children.Add(Skeleton.Line(110));
        for (int i = 0; i < SkeletonRows; i++)
        {
            day.Children.Add(Skeleton.TrackRow(TrackRowDensity.Detailed));
        }

        return day;
    }

    // ---- Rows ----

    private UIElement ShowRow(object data, ItemViewPool pool)
    {
        if (data is DayHeading heading)
        {
            return ShowHeading(heading, pool.Take<TextBlock>());
        }

        HistoryEntry entry = (HistoryEntry)data;
        TrackRow row = pool.Take<TrackRow>();
        row.Show(
            entry.Song,
            new TrackRowOptions(
                TrackRowDensity.Detailed,
                PlaysOnDoubleClick: true,
                ShowMenu: entry.FeedbackToken is null ? null : anchor => ShowMenu(anchor, entry)),
            _context.Items);
        return row;
    }

    private static TextBlock ShowHeading(DayHeading heading, TextBlock block)
    {
        double gap = AppResources.Get<double>("Space16");
        block.Text = heading.Title;
        block.Style = AppResources.Style("TitleTextStyle");
        block.Foreground = AppResources.Get<Brush>("TextSecondaryBrush");
        // With the spacing of the list this makes 24 between two days.
        block.Padding = new Thickness(0, heading.IsFirst ? 0 : gap, 0, 0);
        AutomationProperties.SetHeadingLevel(block, AutomationHeadingLevel.Level2);
        return block;
    }

    private void ShowMenu(FrameworkElement anchor, HistoryEntry entry)
    {
        MenuFlyout menu = new();
        menu.AddItem(Strings.GetString(StringKeys.RemoveFromHistory), () => _model.Remove([entry]));
        menu.ShowAt(anchor);
    }

    private sealed record DayHeading(string Title, bool IsFirst);
}
