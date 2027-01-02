using RutaWave.Presentation.Entity;
using Xunit;

namespace RutaWave.Presentation.Tests.Entity;

/// <summary>The macOS app leaves this to <c>ViewThatFits</c>, so there is nothing to port.</summary>
public sealed class ActionRowFitTests
{
    // Titled buttons: 64 + 100 + 140 and two gaps of 12 = 328; icons alone: 64 + 48 + 48 + 24 = 184. The filter adds 200 and its gaps, 36.
    [Theory]
    [InlineData(600, true, true)]
    [InlineData(564, true, true)]
    [InlineData(563, true, false)]
    [InlineData(328, true, false)]
    [InlineData(327, false, false)]
    [InlineData(100, false, false)]
    public void TheFirstArrangementThatFitsIsShown(double available, bool showsTitles, bool isOneLine) => Assert.Equal(
        new ActionRowFit(showsTitles, isOneLine),
        ActionRowFit.Of(available, [64, 100, 140], [64, 48, 48], trailing: 200, gap: 12, wraps: true));

    [Fact]
    public void IconsGoBesideTheFilterWhenTheTitledRowIsTooWide() => Assert.Equal(
        new ActionRowFit(ShowsTitles: false, IsOneLine: true),
        ActionRowFit.Of(480, [64, 200, 240], [64, 48, 48], trailing: 200, gap: 12, wraps: true));

    [Theory]
    [InlineData(564, true)]
    [InlineData(563, false)]
    [InlineData(10, false)]
    public void ARowThatDoesNotWrapOnlyDropsItsTitles(double available, bool showsTitles) => Assert.Equal(
        new ActionRowFit(showsTitles, IsOneLine: true),
        ActionRowFit.Of(available, [64, 100, 140], [64, 48, 48], trailing: 200, gap: 12, wraps: false));

    [Fact]
    public void WithoutATrailingPartTheButtonsNeedNoGapAfterThem() => Assert.Equal(
        new ActionRowFit(ShowsTitles: true, IsOneLine: true),
        ActionRowFit.Of(328, [64, 100, 140], [64, 48, 48], trailing: 0, gap: 12, wraps: true));
}
