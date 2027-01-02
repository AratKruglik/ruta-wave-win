namespace RutaWave.Presentation.Components;

/// <summary>How many whole items fit a width, and where a carousel may rest.</summary>
public static class ShelfGeometry
{
    public static (int Count, double ItemWidth) Fit(double width, double minimum, double spacing)
    {
        if (width <= 0)
        {
            return (1, minimum);
        }

        int count = Math.Max(1, (int)((width + spacing) / (minimum + spacing)));
        return (count, Math.Max(minimum, (width - (spacing * (count - 1))) / count));
    }

    /// <summary>The nearest offset with an item at the leading edge, or the end.</summary>
    /// <param name="step">The width of an item and the gap after it.</param>
    /// <param name="maximum">The largest offset there is.</param>
    public static double SnapOffset(double offset, double step, double maximum)
    {
        double nearest = Math.Min(Math.Round(offset / step) * step, maximum);
        return maximum - offset < Math.Abs(nearest - offset) ? maximum : nearest;
    }

    /// <summary>The offset after an arrow: a page of <paramref name="count"/> whole items left (-1) or right (1).</summary>
    public static double PageOffset(double offset, int direction, int count, double step, double maximum) =>
        Math.Clamp((Math.Round(offset / step) + (direction * count)) * step, 0, maximum);
}
