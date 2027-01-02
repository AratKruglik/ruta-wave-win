using RutaWave.AppSettings;
using RutaWave.Presentation.Shell;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

/// <summary>Positions and areas are physical pixels, saved sizes effective ones.</summary>
public sealed class WindowPlacementTests
{
    private static readonly WindowFrame Primary = new(0, 0, 1920, 1040);

    [Fact]
    public void AVisibleWindowComesBackWhereItWas() =>
        Assert.Equal(
            new WindowFrame(100, 50, 1000, 700),
            WindowLayout.RestoredFrame(new WindowPlacement(100, 50, 1000, 700, false), 1, Primary));

    [Fact]
    public void TheSizeFollowsTheScaleOfTheMonitor() =>
        Assert.Equal(
            new WindowFrame(2000, 50, 1500, 1050),
            WindowLayout.RestoredFrame(new WindowPlacement(2000, 50, 1000, 700, false), 1.5, new WindowFrame(1920, 0, 3840, 2100)));

    [Fact]
    public void AWindowSmallerThanTheMinimumGrows() =>
        Assert.Equal(
            new WindowFrame(100, 50, 720, 600),
            WindowLayout.RestoredFrame(new WindowPlacement(100, 50, 300, 200, false), 1, Primary));

    [Fact]
    public void AWindowFromADisconnectedMonitorMovesInside() =>
        Assert.Equal(
            new WindowFrame(920 + 8, 340 + 8, 1000, 700),
            WindowLayout.RestoredFrame(new WindowPlacement(3000, 2000, 1000, 700, false), 1, Primary));

    [Fact]
    public void AWindowLargerThanTheMonitorShrinksToIt() =>
        Assert.Equal(
            new WindowFrame(-8, 0, 1936, 1048),
            WindowLayout.RestoredFrame(new WindowPlacement(-500, -500, 3000, 2000, false), 1, Primary));

    /// <summary>A snapped window's frame reaches past the monitor by its invisible resize borders.</summary>
    [Fact]
    public void ASnappedWindowIsNotPushedAwayFromTheEdge() =>
        Assert.Equal(
            new WindowFrame(-7, 0, 974, 1047),
            WindowLayout.RestoredFrame(new WindowPlacement(-7, 0, 974, 1047, false), 1, Primary));

    [Fact]
    public void AMonitorBelowTheMinimumShowsTheTopLeftCorner() =>
        Assert.Equal(
            new WindowFrame(-8, 0, 720, 600),
            WindowLayout.RestoredFrame(new WindowPlacement(100, 50, 1000, 700, false), 1, new WindowFrame(0, 0, 640, 480)));
}
