using RutaWave.AppSettings;
using RutaWave.Presentation.Theme;

namespace RutaWave.Presentation.Shell;

public static class WindowLayout
{
    private const double ResizeBorder = 8;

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

    /// <summary>
    /// The frame to open the window with: the saved size at <paramref name="scale"/>, at least the minimum, at most
    /// <paramref name="area"/>, and moved inside it. In physical pixels.
    /// </summary>
    /// <param name="placement">What was saved.</param>
    /// <param name="scale">Physical pixels per effective pixel on the monitor of <paramref name="area"/>.</param>
    /// <param name="area">The monitor's work area in physical pixels.</param>
    public static WindowFrame RestoredFrame(WindowPlacement placement, double scale, WindowFrame area)
    {
        // A window frame includes invisible resize borders on every side but the top, so a snapped window reaches past the monitor.
        double border = ResizeBorder * scale;
        double left = area.X - border;
        double right = area.X + area.Width + border;
        double bottom = area.Y + area.Height + border;
        double width = Math.Max(Math.Min(placement.Width * scale, right - left), Metrics.MinWindowWidth * scale);
        double height = Math.Max(Math.Min(placement.Height * scale, bottom - area.Y), Metrics.MinWindowHeight * scale);
        return new WindowFrame(
            Math.Max(Math.Min(placement.X, right - width), left),
            Math.Max(Math.Min(placement.Y, bottom - height), area.Y),
            width,
            height);
    }

    /// <summary>Pages only compare their width with these, so telling them every pixel would rebuild each row on every frame of a resize.</summary>
    public static double PageWidthStep(double width) => width switch
    {
        >= Metrics.WidePageWidth => Metrics.WidePageWidth,
        >= Metrics.HeaderRowWidth => Metrics.HeaderRowWidth,
        _ => 0,
    };
}
