using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using Windows.Foundation;

namespace RutaWave.App.Library;

/// <summary>The title, the filter and the buttons in one line; where they do not fit, the filter goes under the others.</summary>
internal sealed partial class LibraryHeader : Panel
{
    private readonly FrameworkElement _title;
    private readonly FrameworkElement _filter;
    private readonly FrameworkElement _buttons;
    private bool _isOneLine = true;

    public LibraryHeader(FrameworkElement title, FrameworkElement filter, FrameworkElement buttons)
    {
        _title = title;
        _filter = filter;
        _buttons = buttons;
        Children.Add(title);
        Children.Add(filter);
        Children.Add(buttons);
    }

    private static double Gap => AppResources.Get<double>("Space12");

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }

        Size title = _title.DesiredSize;
        Size filter = _filter.DesiredSize;
        Size buttons = _buttons.DesiredSize;
        double line = title.Width + (2 * Gap) + AppResources.Get<double>("Space16") + buttons.Width;
        _isOneLine = line + Gap + filter.Width <= availableSize.Width;
        double top = Math.Max(title.Height, buttons.Height);
        double width = double.IsInfinity(availableSize.Width) ? line + Gap + filter.Width : availableSize.Width;
        return new Size(width, _isOneLine ? Math.Max(top, filter.Height) : top + Gap + filter.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Size filter = _filter.DesiredSize;
        Size buttons = _buttons.DesiredSize;
        double top = Math.Max(_title.DesiredSize.Height, buttons.Height);
        double line = _isOneLine ? Math.Max(top, filter.Height) : top;
        double end = Math.Max(finalSize.Width - buttons.Width, 0);
        _title.Arrange(new Rect(0, 0, Math.Max(Math.Min(_title.DesiredSize.Width, end - Gap), 0), line));
        _buttons.Arrange(new Rect(end, 0, buttons.Width, line));
        _filter.Arrange(_isOneLine
            ? new Rect(Math.Max(end - Gap - filter.Width, 0), 0, filter.Width, line)
            : new Rect(0, line + Gap, filter.Width, filter.Height));
        return finalSize;
    }
}
