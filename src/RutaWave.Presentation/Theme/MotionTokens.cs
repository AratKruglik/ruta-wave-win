namespace RutaWave.Presentation.Theme;

/// <summary>
/// Motion duration constants and Windows typography scale constants from <c>docs/01-porting-map.md</c> §3.4 and §4.2.
/// </summary>
public static class MotionTokens
{
    public const double HoverSeconds = 0.12;
    public const double PanelSeconds = 0.2;
    public const double PageSeconds = 0.5;
    public const double PageSettledSeconds = 0.8;
    public const double PushSeconds = 0.5;
    public const double ToastSeconds = 3.0;
    public const double ToastActionSeconds = 6.0;
    /// <summary>One way of a bar in the "playing" mark.</summary>
    public const double PlayingBarSeconds = 0.4;

    public const double DisplayFontSize = 40.0;
    public const double ShelfTitleFontSize = 24.0;
    public const double ShelfStraplineFontSize = 12.0;
    public const double BodyFontSize = 14.0;
    public const double TitleFontSize = 14.0;
    public const double ButtonFontSize = 14.0;
    public const double TabFontSize = 14.0;
    public const double NavFontSize = 15.0;
    public const double CaptionFontSize = 12.0;
    public const double LyricsFontSize = 18.0;
    public const double LyricsCurrentFontSize = 20.0;
    public const double LyricsLineHeight = 26.0;
    public const double LyricsCurrentLineHeight = 28.0;
    public const double ExplicitBadgeFontSize = 10.0;

    public static TimeSpan ResolveDuration(double seconds, bool animationsEnabled) =>
        animationsEnabled ? TimeSpan.FromSeconds(seconds) : TimeSpan.Zero;
}
