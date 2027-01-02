using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace RutaWave.App.Components;

/// <summary>
/// What can be done with several selected rows. It shows from two rows and stays one double-click interval after that, so the rows
/// under it do not move between the clicks of a double click.
/// </summary>
internal sealed partial class SelectionBar : UserControl
{
    private static readonly UISettings UiSettings = new();

    private readonly IItemHost _host;
    private readonly TrackListControls _list;
    private readonly TextBlock _count;
    private readonly BarButton _next;
    private readonly BarButton _queue;
    private readonly BarButton _playlist;
    private readonly BarButton _remove;
    private readonly BarButton _clear;
    private readonly DispatcherTimer _hiding = new() { Interval = TimeSpan.FromMilliseconds(UiSettings.DoubleClickTime) };
    private bool _isFollowing;

    public SelectionBar(IItemHost host, TrackListControls list)
    {
        _host = host;
        _list = list;
        IsTabStop = false;
        Visibility = Visibility.Collapsed;
        VerticalAlignment = VerticalAlignment.Top;
        IStrings strings = host.Strings;
        _count = new TextBlock
        {
            Style = AppResources.Style("TitleTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };
        _next = new BarButton("IconNextGlyph", strings.GetString(StringKeys.PlayNextShort), strings.GetString(StringKeys.PlayNext), () => Enqueue(playNext: true));
        _queue = new BarButton(
            "IconBulletedListGlyph", strings.GetString(StringKeys.Queue), strings.GetString(StringKeys.AddToQueue), () => Enqueue(playNext: false));
        _playlist = new BarButton(
            "IconAddGlyph", strings.GetString(StringKeys.Playlist), strings.GetString(StringKeys.AddToPlaylistEllipsis), AddToPlaylist);
        _remove = new BarButton("IconRemoveGlyph", strings.GetString(StringKeys.Remove), strings.GetString(list.RemoveKey), list.Remove);
        _clear = new BarButton("IconCancelGlyph", strings.GetString(StringKeys.Clear), strings.GetString(StringKeys.Clear), list.Selection.Clear);

        Content = new Border
        {
            Margin = AppResources.Get<Thickness>("SelectionBarMargin"),
            Padding = AppResources.Get<Thickness>("SelectionBarPadding"),
            Height = AppResources.Get<double>("SelectionBarHeight"),
            CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusSelectionBar"),
            Background = AppResources.Get<Brush>("RowActionsBrush"),
            BorderBrush = AppResources.Get<Brush>("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Child = new BarRow(_count, [_next, _queue, _playlist, _remove, _clear]),
        };
        _hiding.Tick += (_, _) =>
        {
            _hiding.Stop();
            Visibility = Visibility.Collapsed;
        };
        // The selection of a page that is not shown changes only with its list, and the bar is read again on the way back.
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private TrackListSelection Selection => _list.Selection;

    public void Update()
    {
        int count = Selection.Count;
        if (count > 1)
        {
            _hiding.Stop();
            Visibility = Visibility.Visible;
        }
        else if (Visibility == Visibility.Visible && !_hiding.IsEnabled)
        {
            _hiding.Start();
        }

        // Without a selection the bar only keeps its place.
        Opacity = count > 0 ? 1 : 0;
        IsHitTestVisible = count > 0;
        IsEnabled = count > 0;
        if (Visibility == Visibility.Collapsed)
        {
            return;
        }

        bool canQueue = Selection.QueueableSongs.Count > 0;
        _count.Text = _host.Strings.Plural(StringKeys.CountSelected, count, count);
        _next.IsEnabled = _queue.IsEnabled = canQueue && _host.CanEditQueue;
        _playlist.IsEnabled = canQueue;
        _remove.Visibility = _list.OnRemove is null ? Visibility.Collapsed : Visibility.Visible;
        _remove.IsEnabled = _list.CanRemove();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_isFollowing)
        {
            _isFollowing = true;
            Selection.Changed += OnChanged;
            _host.Changed += OnChanged;
            Update();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // A page put back at once is unloaded after it was loaded again.
        if (_isFollowing && !IsLoaded)
        {
            _isFollowing = false;
            Selection.Changed -= OnChanged;
            _host.Changed -= OnChanged;
        }
    }

    private void OnChanged(object? sender, EventArgs e) => Update();

    private void Enqueue(bool playNext) => _host.Enqueue([.. Selection.QueueableSongs.Select(song => song.VideoId)], playNext);

    private void AddToPlaylist() => _host.AddToPlaylist(_playlist, [.. Selection.QueueableSongs.Select(song => song.VideoId)]);

    private sealed partial class BarButton : Button
    {
        private readonly TextBlock _title;

        public BarButton(string glyphKey, string title, string help, Action onClick)
        {
            _title = new TextBlock { Text = title, Style = AppResources.Style("ButtonTextStyle"), VerticalAlignment = VerticalAlignment.Center };
            StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space4") };
            content.Children.Add(new FontIcon { Glyph = AppResources.Get<string>(glyphKey), FontSize = AppResources.Get<double>("IconRowSize") });
            content.Children.Add(_title);
            Content = content;
            Style = AppResources.Style("IconButtonHighlightStyle");
            MinWidth = Height = AppResources.Get<double>("HitTargetMinSize");
            Padding = new Thickness(AppResources.Get<double>("Space4"), 0, AppResources.Get<double>("Space4"), 0);
            HorizontalContentAlignment = HorizontalAlignment.Center;
            // The focus stays on the row, and with it the keyboard of the list.
            AllowFocusOnInteraction = false;
            AutomationProperties.SetName(this, help);
            ToolTipService.SetToolTip(this, help);
            Click += (_, _) => onClick();
        }

        public bool ShowsTitle
        {
            set => _title.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>The count at the start and the buttons at the end, which lose their titles where these do not fit.</summary>
    private sealed partial class BarRow : Panel
    {
        private static readonly Size Unlimited = new(double.PositiveInfinity, double.PositiveInfinity);

        private readonly TextBlock _count;
        private readonly BarButton[] _buttons;
        private readonly double _gap = AppResources.Get<double>("Space12");

        public BarRow(TextBlock count, BarButton[] buttons)
        {
            _count = count;
            _buttons = buttons;
            Children.Add(count);
            foreach (BarButton button in buttons)
            {
                Children.Add(button);
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            _count.Measure(Unlimited);
            double count = _count.DesiredSize.Width;
            double buttons = MeasureButtons(showsTitles: true);
            if (count + buttons > availableSize.Width)
            {
                buttons = MeasureButtons(showsTitles: false);
                _count.Measure(new Size(Math.Max(availableSize.Width - buttons, 0), double.PositiveInfinity));
            }

            double width = _count.DesiredSize.Width + buttons;
            return new Size(
                double.IsInfinity(availableSize.Width) ? width : availableSize.Width,
                Math.Max(_count.DesiredSize.Height, _buttons.Max(button => button.DesiredSize.Height)));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = finalSize.Width;
            foreach (BarButton button in _buttons.Reverse())
            {
                Size size = button.DesiredSize;
                x -= size.Width;
                button.Arrange(new Rect(Math.Max(x, 0), (finalSize.Height - size.Height) / 2, size.Width, size.Height));
                x -= size.Width > 0 ? _gap : 0;
            }

            _count.Arrange(new Rect(
                0, (finalSize.Height - _count.DesiredSize.Height) / 2, Math.Min(_count.DesiredSize.Width, Math.Max(x, 0)), _count.DesiredSize.Height));
            return finalSize;
        }

        /// <summary>The width with the gap before each button.</summary>
        private double MeasureButtons(bool showsTitles)
        {
            double width = 0;
            foreach (BarButton button in _buttons)
            {
                button.ShowsTitle = showsTitles;
                button.Measure(Unlimited);
                width += button.DesiredSize.Width > 0 ? button.DesiredSize.Width + _gap : 0;
            }

            return width;
        }
    }
}
