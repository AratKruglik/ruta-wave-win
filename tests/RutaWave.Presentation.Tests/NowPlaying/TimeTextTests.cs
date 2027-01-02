using System.Globalization;
using RutaWave.Presentation.NowPlaying;
using Xunit;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>Port of <c>formatsTime</c> and <c>extrapolatesBetweenTicks</c> of the macOS <c>PlaybackRulesTests</c>.</summary>
public sealed class TimeTextTests
{
    private static readonly CultureInfo Posix = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(7, "0:07")]
    [InlineData(227, "3:47")]
    [InlineData(3723, "1:02:03")]
    [InlineData(-5, "0:00")]
    [InlineData(0, "0:00")]
    [InlineData(59, "0:59")]
    [InlineData(60, "1:00")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3661, "1:01:01")]
    [InlineData(double.NaN, "0:00")]
    [InlineData(double.PositiveInfinity, "0:00")]
    public void FormatsTime(double seconds, string expected) => Assert.Equal(expected, TimeText.FormatTime(seconds, Posix));

    [Fact]
    public void FormatsRemainingTimeAndHugeValues()
    {
        Assert.Equal(TimeText.FormatTime(999_999_999, Posix), TimeText.FormatTime(1e300, Posix));
        Assert.Equal("-3:40", TimeText.FormatRemaining(7, 227, Posix));
        Assert.Equal("-0:00", TimeText.FormatRemaining(300, 227, Posix));
    }

    [Fact]
    public void ExtrapolatesBetweenTicks()
    {
        DateTimeOffset anchor = DateTimeOffset.FromUnixTimeSeconds(100);
        Assert.Equal(10, TimeText.ExtrapolatedElapsed(10, anchor, anchor.AddSeconds(0.25), isRunning: false));
        Assert.Equal(10.25, TimeText.ExtrapolatedElapsed(10, anchor, anchor.AddSeconds(0.25), isRunning: true));
        Assert.Equal(10.5, TimeText.ExtrapolatedElapsed(10, anchor, anchor.AddSeconds(3), isRunning: true));
        Assert.Equal(10, TimeText.ExtrapolatedElapsed(10, anchor, anchor.AddSeconds(-1), isRunning: true));
    }
}
