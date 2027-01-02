using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>
/// One horizontal line of items sized so that whole ones fit the width. It rests with an item at the leading edge
/// and runs into the page margins. Only the items near the visible part exist.
/// </summary>
internal sealed partial class Carousel : UserControl
{
    private readonly double _spacing = AppResources.Get<double>("Space16");
    private readonly double _minimum;
    private readonly List<object> _items;
    private readonly Action<UIElement, double> _resize;
    private readonly ItemsRepeater _repeater;
    private readonly ScrollViewer _scroller;
    private int _visibleCount = 1;

    /// <param name="minimum">The smallest width of an item.</param>
    /// <param name="resize">Called with an item and its width when the width of the line changes.</param>
    public Carousel(
        List<object> items, double minimum, double pageMargin, Func<object, ItemViewPool, UIElement> show, Action<UIElement, double> resize)
    {
        _items = items;
        _minimum = minimum;
        _resize = resize;
        IsTabStop = false;
        _repeater = new ItemsRepeater
        {
            Layout = new StackLayout { Orientation = Orientation.Horizontal, Spacing = _spacing },
            ItemTemplate = new ItemViewFactory((item, pool) =>
            {
                UIElement view = show(item, pool);
                resize(view, ItemWidth);
                return view;
            }),
            VerticalAlignment = VerticalAlignment.Top,
            TabFocusNavigation = KeyboardNavigationMode.Local,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
        };
        // An item with a longer text must not move the page when it scrolls in.
        _repeater.SizeChanged += (_, e) => MinHeight = Math.Max(MinHeight, e.NewSize.Height);
        Grid surface = new() { Background = AppResources.Get<Brush>("TransparentBrush") };
        surface.Children.Add(_repeater);
        surface.PointerWheelChanged += (_, e) => WheelPassThrough.Apply(_scroller!, e);
        _scroller = new ScrollViewer
        {
            Content = surface,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            ZoomMode = ZoomMode.Disabled,
            IsTabStop = false,
        };
        _scroller.ViewChanged += OnViewChanged;
        SetPageMargin(pageMargin);
        Content = _scroller;
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    /// <summary>The position or the number of visible items changed.</summary>
    public event EventHandler? Moved;

    public bool IsOverflowing => _items.Count > _visibleCount;

    public bool CanScrollLeft => _scroller.HorizontalOffset > 1;

    public bool CanScrollRight => _scroller.HorizontalOffset < _scroller.ScrollableWidth - 1;

    private double ItemWidth { get; set; }

    private double Step => ItemWidth + _spacing;

    public void SetPageMargin(double margin)
    {
        _repeater.Margin = new Thickness(margin, 0, margin, 0);
        _scroller.Margin = new Thickness(-margin, 0, -margin, 0);
    }

    /// <param name="direction">-1 for left, 1 for right.</param>
    /// <summary>The view of an item, made when it is not near the visible part.</summary>
    public UIElement? ViewAt(int index) => _repeater.ItemsSource is null ? null : _repeater.GetOrCreateElement(index);

    public void Page(int direction) =>
        Scroll(ShelfGeometry.PageOffset(_scroller.HorizontalOffset, direction, _visibleCount, Step, _scroller.ScrollableWidth));

    private void Fit(double width)
    {
        if (width <= 0)
        {
            return;
        }

        int first = ItemWidth > 0 ? (int)Math.Round(_scroller.HorizontalOffset / Step) : 0;
        (_visibleCount, double fitted) = ShelfGeometry.Fit(width, _minimum, _spacing);
        // Layout rounds each item to whole pixels, and the sum must not run past the page.
        ItemWidth = Math.Floor(fitted);
        if (_repeater.ItemsSource is null)
        {
            _repeater.ItemsSource = _items;
        }
        else
        {
            MinHeight = 0;
            for (int index = 0; index < _items.Count; index++)
            {
                if (_repeater.TryGetElement(index) is { } view)
                {
                    _resize(view, ItemWidth);
                }
            }

            _repeater.UpdateLayout();
            _ = _scroller.ChangeView(first * Step, null, null, disableAnimation: true);
        }

        Moved?.Invoke(this, EventArgs.Empty);
    }

    private void Scroll(double offset) => _scroller.ChangeView(offset, null, null, !MotionHelper.AreAnimationsEnabled);

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        Moved?.Invoke(this, EventArgs.Empty);
        if (e.IsIntermediate || ItemWidth <= 0)
        {
            return;
        }

        double rest = ShelfGeometry.SnapOffset(_scroller.HorizontalOffset, Step, _scroller.ScrollableWidth);
        if (Math.Abs(rest - _scroller.HorizontalOffset) > 1)
        {
            Scroll(rest);
        }
    }
}
