namespace RutaWave.Presentation.NowPlaying;

/// <summary>The player bar's own rules, apart from drawing.</summary>
public static class PlayerBarRules
{
    /// <summary>Seconds one arrow key or Narrator step on the progress line moves.</summary>
    public const double SkipSeconds = 10;

    /// <summary>One notch of a mouse wheel.</summary>
    private const int WheelNotch = 120;

    public static VolumeLevel LevelOf(double volume) => volume switch
    {
        <= 0 => VolumeLevel.Silent,
        < 0.34 => VolumeLevel.Low,
        < 0.67 => VolumeLevel.Medium,
        _ => VolumeLevel.High,
    };

    /// <summary>Whole volume steps in <paramref name="delta"/>; what is left of it stays in <paramref name="pending"/>, as precise touchpads send parts of a notch.</summary>
    public static int WheelSteps(int delta, ref int pending)
    {
        // Turning back starts over, or the first notch the other way would be eaten.
        pending = Math.Sign(delta) == -Math.Sign(pending) ? delta : pending + delta;
        int steps = pending / WheelNotch;
        pending -= steps * WheelNotch;
        return steps;
    }

    /// <summary>Where <paramref name="x"/> lies on a line of <paramref name="width"/>, 0…1.</summary>
    public static double Fraction(double x, double width) => Math.Clamp(x / Math.Max(width, 1), 0, 1);

    public static double PlayedFraction(double elapsed, double duration) =>
        duration > 0 && double.IsFinite(elapsed) ? Math.Clamp(elapsed / duration, 0, 1) : 0;
}
