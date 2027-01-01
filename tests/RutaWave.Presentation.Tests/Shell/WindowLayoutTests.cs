using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Theme;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

/// <summary>
/// The macOS cases with Y growing down, as Windows screens do. The cases for the width <c>NSSplitView</c> adds to
/// a narrow window are not ported: a WinUI <c>SplitView</c> never resizes its window.
/// </summary>
public sealed class WindowLayoutTests
{
    private const double MinWidth = Metrics.MinWindowWidth;
    private const double MinHeight = Metrics.MinWindowHeight;
    private static readonly WindowFrame Screen = new(0, 0, 1920, 1080);

    private static WindowFrame? Corrected(WindowFrame frame, WindowFrame? visible) =>
        WindowLayout.CorrectedFrame(frame, MinWidth, MinHeight, visible);

    [Theory]
    [InlineData(960, true)]
    [InlineData(1099, true)]
    [InlineData(1100, false)]
    [InlineData(1280, false)]
    public void NarrowBelowThreshold(double width, bool narrow) => Assert.Equal(narrow, WindowLayout.IsNarrow(width));

    [Fact]
    public void OverrideWinsBothWays()
    {
        Assert.True(WindowLayout.IsSidebarVisible(1000, sidebarOverride: true, collapsedPreference: true));
        Assert.False(WindowLayout.IsSidebarVisible(1400, sidebarOverride: false, collapsedPreference: false));
    }

    [Fact]
    public void NarrowWithoutOverrideHidesSidebar() =>
        Assert.False(WindowLayout.IsSidebarVisible(1000, sidebarOverride: null, collapsedPreference: false));

    [Fact]
    public void WideFollowsPreference()
    {
        Assert.True(WindowLayout.IsSidebarVisible(1400, sidebarOverride: null, collapsedPreference: false));
        Assert.False(WindowLayout.IsSidebarVisible(1400, sidebarOverride: null, collapsedPreference: true));
    }

    [Theory]
    [InlineData(1200, 1000, true)]
    [InlineData(1000, 1050, false)]
    [InlineData(1100, 1099, true)]
    [InlineData(1099, 1100, true)]
    public void ThresholdCrossing(double from, double to, bool crosses) =>
        Assert.Equal(crosses, WindowLayout.CrossesCollapseThreshold(from, to));

    [Fact]
    public void ValidFrameIsNotCorrected()
    {
        WindowFrame frame = new(100, 100, 960, 600);
        Assert.Null(Corrected(frame, Screen));
        Assert.Null(Corrected(frame, null));
    }

    [Fact]
    public void NarrowFrameGrowsKeepingOrigin() =>
        Assert.Equal(new WindowFrame(100, 100, MinWidth, 700), Corrected(new(100, 100, 600, 700), Screen));

    [Fact]
    public void GrowthShiftsLeftToStayVisible() =>
        Assert.Equal(new WindowFrame(1920 - MinWidth, 100, MinWidth, 700), Corrected(new(1500, 100, 500, 700), Screen));

    [Fact]
    public void ShortFrameGrowsKeepingTopEdge() =>
        Assert.Equal(new WindowFrame(100, 180, 1000, 600), Corrected(new(100, 180, 1000, 400), Screen));

    [Fact]
    public void FrameExactlyAtMinimumIsNotCorrected() => Assert.Null(Corrected(new(0, 0, MinWidth, MinHeight), Screen));

    [Fact]
    public void FullscreenAndOversizedFramesAreNotCorrected()
    {
        Assert.Null(Corrected(Screen, Screen));
        Assert.Null(Corrected(new(-200, -100, 2500, 1500), Screen));
    }

    [Fact]
    public void GrowthBelowVisibleBottomShiftsUp() =>
        Assert.Equal(new WindowFrame(100, 480, 1000, 600), Corrected(new(100, 680, 1000, 400), Screen));

    [Fact]
    public void GrowthWithoutVisibleAreaKeepsTopLeft() =>
        Assert.Equal(new WindowFrame(-50, 300, MinWidth, 600), Corrected(new(-50, 300, 500, 300), null));

    [Fact]
    public void OffscreenLeftFrameIsPulledIn() =>
        Assert.Equal(Screen.X, Corrected(new(-300, 100, 600, 700), Screen)!.Value.X);

    /// <summary>Windows only: a second monitor can lie at negative coordinates, and the work area excludes the taskbar.</summary>
    [Fact]
    public void GrowthStaysInsideAMonitorAtNegativeCoordinates() =>
        Assert.Equal(
            new WindowFrame(-MinWidth, 440, MinWidth, 600),
            Corrected(new(-400, 900, 300, 200), new WindowFrame(-1920, 0, 1920, 1040)));

    [Fact]
    public void BoundaryWidthsAtMinimumAndThreshold()
    {
        Assert.False(WindowLayout.IsNarrow(Metrics.SidebarAutoCollapseWidth));
        Assert.True(WindowLayout.IsNarrow(Metrics.MinWindowWidth));
        Assert.False(WindowLayout.IsSidebarVisible(Metrics.MinWindowWidth, sidebarOverride: null, collapsedPreference: false));
        Assert.True(WindowLayout.IsSidebarVisible(Metrics.SidebarAutoCollapseWidth, sidebarOverride: null, collapsedPreference: false));
    }

    [Fact]
    public void TooSmallScreenIsLeftAlone() => Assert.Null(Corrected(new(0, 0, 800, 500), new WindowFrame(0, 0, 700, 500)));

    [Theory]
    [InlineData(480, 0)]
    [InlineData(639, 0)]
    [InlineData(640, 640)]
    [InlineData(1099.5, 640)]
    [InlineData(1100, 1100)]
    [InlineData(1600, 1100)]
    public void PagesHearOnlyTheLayoutSteps(double width, double step) => Assert.Equal(step, WindowLayout.PageWidthStep(width));

    [Fact]
    public void MetricsMatchTheXamlDictionary()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        Dictionary<string, double> xaml = XDocument.Load(MetricsXaml()).Descendants(x + "Double")
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => double.Parse(e.Value, CultureInfo.InvariantCulture));
        Assert.Equal(Metrics.SidebarAutoCollapseWidth, xaml["SidebarAutoCollapseWidth"]);
        Assert.Equal(Metrics.MinWindowWidth, xaml["MinWindowWidth"]);
        Assert.Equal(Metrics.MinWindowHeight, xaml["MinWindowHeight"]);
        Assert.Equal(Metrics.DefaultWindowWidth, xaml["DefaultWindowWidth"]);
        Assert.Equal(Metrics.DefaultWindowHeight, xaml["DefaultWindowHeight"]);
        Assert.Equal(Metrics.WidePageWidth, xaml["WidePageWidth"]);
        Assert.Equal(Metrics.HeaderRowWidth, xaml["HeaderRowWidth"]);
    }

    private static string MetricsXaml([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "..", "src", "RutaWave.App", "Theme", "Metrics.xaml"));
}
