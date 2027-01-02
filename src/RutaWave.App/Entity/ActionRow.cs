using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Presentation.Entity;
using Windows.Foundation;

namespace RutaWave.App.Entity;

/// <summary>The actions of a page and a part at the end of the line, in the widest arrangement that fits (macOS <c>ViewThatFits</c>).</summary>
internal sealed partial class ActionRow : Panel
{
    private readonly FrameworkElement? _trailing;
    private readonly bool _wraps;
    private ActionRowFit _fit;

    /// <param name="buttons">From the left; an <see cref="ActionPill"/> may lose its title.</param>
    /// <param name="wraps">The trailing part may go under the buttons.</param>
    public ActionRow(IEnumerable<FrameworkElement> buttons, FrameworkElement? trailing, bool wraps)
    {
        foreach (FrameworkElement button in buttons)
        {
            Children.Add(button);
        }

        _trailing = trailing;
        _wraps = wraps;
        if (trailing is not null)
        {
            Children.Add(trailing);
        }
    }

    private static double Gap => AppResources.Get<double>("Space12");

    private List<UIElement> Buttons => [.. Children.Where(child => !ReferenceEquals(child, _trailing))];

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }

        List<UIElement> buttons = Buttons;
        double trailing = _trailing?.DesiredSize.Width ?? 0;
        _fit = ActionRowFit.Of(
            availableSize.Width,
            [.. buttons.Select(button => WidthOf(button, showsTitle: true))],
            [.. buttons.Select(button => WidthOf(button, showsTitle: false))],
            trailing,
            Gap,
            _wraps);
        foreach (ActionPill pill in buttons.OfType<ActionPill>())
        {
            pill.ShowsTitle = _fit.ShowsTitles;
            pill.Measure(new Size(WidthOf(pill, _fit.ShowsTitles), double.PositiveInfinity));
        }

        double width = buttons.Sum(button => WidthOf(button, _fit.ShowsTitles)) + (Gap * Math.Max(buttons.Count - 1, 0));
        double height = HeightOf(buttons);
        if (_trailing is not null)
        {
            double end = _trailing.DesiredSize.Height;
            (width, height) = _fit.IsOneLine
                ? (width + (3 * Gap) + trailing, Math.Max(height, end))
                : (Math.Max(width, trailing), height + Gap + end);
        }

        return new Size(Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        List<UIElement> buttons = Buttons;
        Size end = _trailing?.DesiredSize ?? default;
        double line = Math.Max(HeightOf(buttons), _fit.IsOneLine ? end.Height : 0);
        double x = 0;
        foreach (UIElement button in buttons)
        {
            double width = WidthOf(button, _fit.ShowsTitles);
            button.Arrange(new Rect(x, 0, width, line));
            x += width + Gap;
        }

        _trailing?.Arrange(_fit.IsOneLine
            ? new Rect(Math.Max(finalSize.Width - end.Width, 0), 0, end.Width, line)
            : new Rect(0, line + Gap, end.Width, end.Height));
        return finalSize;
    }

    private static double HeightOf(List<UIElement> buttons) => buttons.Count > 0 ? buttons.Max(button => button.DesiredSize.Height) : 0;

    private static double WidthOf(UIElement button, bool showsTitle) =>
        button is ActionPill pill ? showsTitle ? pill.TitledWidth : pill.CompactWidth : button.DesiredSize.Width;
}
