using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace RutaWave.App.Components;

/// <summary>One line of elements; what does not fit is trimmed, where a <see cref="StackPanel"/> would cut it off.</summary>
public partial class InlinePanel : Panel
{
    public double Spacing { get; set; }

    /// <summary>The last element, such as a badge after a title, keeps its width and the ones before it give way.</summary>
    public bool KeepsLast { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        double left = Math.Max(availableSize.Width - (Spacing * Math.Max(ShownCount() - 1, 0)), 0);
        double height = 0;
        UIElement? last = KeepsLast && Children.Count > 1 ? Children[^1] : null;
        if (last is not null)
        {
            MeasureChild(last);
        }

        foreach (UIElement child in Children)
        {
            if (!ReferenceEquals(child, last))
            {
                MeasureChild(child);
            }
        }

        return new Size(Children.Sum(child => child.DesiredSize.Width) + (Spacing * Math.Max(ShownCount() - 1, 0)), height);

        void MeasureChild(UIElement child)
        {
            child.Measure(new Size(left, availableSize.Height));
            left = Math.Max(left - child.DesiredSize.Width, 0);
            height = Math.Max(height, child.DesiredSize.Height);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        foreach (UIElement child in Children)
        {
            Size size = child.DesiredSize;
            child.Arrange(new Rect(x, (finalSize.Height - size.Height) / 2, size.Width, size.Height));
            x += child.Visibility == Visibility.Visible ? size.Width + Spacing : 0;
        }

        return finalSize;
    }

    private int ShownCount() => Children.Count(child => child.Visibility == Visibility.Visible);
}
