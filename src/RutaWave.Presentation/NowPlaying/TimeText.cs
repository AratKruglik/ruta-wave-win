using System.Globalization;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>Port of the macOS app's <c>PlaybackRules</c> time formatting. The culture is the Windows regional format unless given.</summary>
public static class TimeText
{
    /// <summary>Longest stretch the clock runs past the last tick, so a stalled player cannot drag the lyrics ahead.</summary>
    public const double MaxExtrapolation = 0.5;

    private const double MaxSeconds = 999_999_999;

    public static string FormatDuration(double seconds, CultureInfo? culture = null)
    {
        long total = double.IsFinite(seconds) ? (long)Math.Clamp(seconds, 0, MaxSeconds) : 0;
        string separator = (culture ?? CultureInfo.CurrentCulture).DateTimeFormat.TimeSeparator;
        long hours = total / 3600;
        long minutes = total / 60 % 60;
        string tail = (total % 60).ToString("00", CultureInfo.InvariantCulture);
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}{separator}{minutes:00}{separator}{tail}")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes}{separator}{tail}");
    }

    public static string FormatTime(double seconds, CultureInfo? culture = null) => FormatDuration(seconds, culture);

    public static string FormatRemaining(double elapsed, double duration, CultureInfo? culture = null) =>
        "-" + FormatTime(Math.Max(duration - elapsed, 0), culture);

    public static double ExtrapolatedElapsed(double elapsed, DateTimeOffset since, DateTimeOffset now, bool isRunning) =>
        isRunning ? elapsed + Math.Clamp((now - since).TotalSeconds, 0, MaxExtrapolation) : elapsed;
}
