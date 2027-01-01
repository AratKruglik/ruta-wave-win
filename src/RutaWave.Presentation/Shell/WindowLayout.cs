using RutaWave.Presentation.Theme;

namespace RutaWave.Presentation.Shell;

public static class WindowLayout
{
    public static bool IsNarrow(double width) => width < Metrics.SidebarAutoCollapseWidth;

    /// <param name="sidebarOverride">The user's toggle below the threshold, for this session only.</param>
    public static bool IsSidebarVisible(double width, bool? sidebarOverride, bool collapsedPreference) =>
        sidebarOverride ?? (!IsNarrow(width) && !collapsedPreference);

    public static bool CrossesCollapseThreshold(double from, double to) => IsNarrow(from) != IsNarrow(to);

    /// <summary>
    /// <see langword="null"/> when <paramref name="frame"/> already meets the minimum size; otherwise grown to it,
    /// keeping the top-left corner and staying inside <paramref name="visible"/>. All values share one unit.
    /// A <paramref name="visible"/> area smaller than the minimum corrects nothing.
    /// </summary>
    public static WindowFrame? CorrectedFrame(WindowFrame frame, double minWidth, double minHeight, WindowFrame? visible)
    {
        if (frame.Width >= minWidth && frame.Height >= minHeight)
        {
            return null;
        }

        WindowFrame corrected = frame with { Width = Math.Max(frame.Width, minWidth), Height = Math.Max(frame.Height, minHeight) };
        if (visible is not { } area)
        {
            return corrected;
        }

        if (area.Width < minWidth || area.Height < minHeight)
        {
            return null;
        }

        return corrected with
        {
            X = Math.Min(Math.Max(corrected.X, area.X), area.X + area.Width - corrected.Width),
            Y = Math.Min(Math.Max(corrected.Y, area.Y), area.Y + area.Height - corrected.Height),
        };
    }

    /// <summary>Pages only compare their width with these, so telling them every pixel would rebuild each row on every frame of a resize.</summary>
    public static double PageWidthStep(double width) => width switch
    {
        >= Metrics.WidePageWidth => Metrics.WidePageWidth,
        >= Metrics.HeaderRowWidth => Metrics.HeaderRowWidth,
        _ => 0,
    };
}
