using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using Windows.Foundation;

namespace RutaWave.App.PlayerPage;

/// <summary>Wraps its children left to right; a word wider than the row wraps inside itself (macOS <c>WordFlow</c>).</summary>
internal sealed partial class WordFlow : Panel
{
    private readonly List<Rect> _frames = [];

    protected override Size MeasureOverride(Size availableSize)
    {
        double gap = AppResources.Get<double>("Space4");
        double x = 0;
        double y = 0;
        double rowHeight = 0;
        double width = 0;
        _frames.Clear();
        foreach (UIElement child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (x > 0 && x + child.DesiredSize.Width > availableSize.Width)
            {
                x = 0;
                y += rowHeight;
                rowHeight = 0;
            }

            if (child.DesiredSize.Width > availableSize.Width)
            {
                child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            }

            Size size = child.DesiredSize;
            _frames.Add(new Rect(x, y, size.Width, size.Height));
            width = Math.Max(width, x + size.Width);
            x += size.Width + gap;
            rowHeight = Math.Max(rowHeight, size.Height);
        }

        return new Size(width, y + rowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int i = 0; i < _frames.Count; i++)
        {
            Children[i].Arrange(_frames[i]);
        }

        return finalSize;
    }
}
