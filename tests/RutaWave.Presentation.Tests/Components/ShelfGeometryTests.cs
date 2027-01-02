using RutaWave.Presentation.Components;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

/// <summary>Ported from macOS <c>AppTests/ShelfGeometryTests.swift</c>.</summary>
public sealed class ShelfGeometryTests
{
    [Theory]
    [InlineData(992, 280, 3, 320)]
    [InlineData(992, 440, 2, 488)]
    [InlineData(300, 440, 1, 440)]
    [InlineData(0, 440, 1, 440)]
    [InlineData(992, 180, 5, 185.6)]
    [InlineData(992, 320, 3, 320)]
    public void Fit(double width, double minimum, int count, double itemWidth)
    {
        (int actualCount, double actualWidth) = ShelfGeometry.Fit(width, minimum, 16);
        Assert.Equal(count, actualCount);
        Assert.Equal(itemWidth, actualWidth, 9);
    }

    /// <summary>Windows only: SwiftUI snaps by itself.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(90, 0)]
    [InlineData(110, 196)]
    [InlineData(300, 392)]
    [InlineData(795, 800)]
    public void TheCarouselSettlesOnAnItemOrAtItsEnd(double offset, double expected) =>
        Assert.Equal(expected, ShelfGeometry.SnapOffset(offset, step: 196, maximum: 800));

    /// <summary>Windows only: the page moves by whole items and stops at the ends.</summary>
    [Theory]
    [InlineData(0, 1, 588)]
    [InlineData(588, 1, 800)]
    [InlineData(800, -1, 196)]
    [InlineData(196, -1, 0)]
    public void AnArrowMovesByAPageOfItems(double offset, int direction, double expected) =>
        Assert.Equal(expected, ShelfGeometry.PageOffset(offset, direction, count: 3, step: 196, maximum: 800));
}
