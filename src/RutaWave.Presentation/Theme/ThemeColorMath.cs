namespace RutaWave.Presentation.Theme;

/// <summary>
/// Pure sRGB/HSB and WCAG contrast math ported 1:1 from macOS <c>ThemeColor.swift</c>.
/// Shared by contrast tests and the runtime artwork theme.
/// </summary>
public static class ThemeColorMath
{
    public const uint NeutralArgb = 0xFF313131u;
    public const string NeutralHex = "#FF313131";
    public const double HeaderLift = 0.15;
    public const double MaxSaturation = 0.45;
    public const double MinBrightness = 0.18;
    public const double MaxBrightness = 0.28;

    public static readonly HsbColor Neutral = new(0.0, 0.0, 0x31 / 255.0);

    /// <summary>Keeps the artwork's hue and pulls saturation and brightness into the contrast-safe range.</summary>
    public static HsbColor BaseFromAverage(RgbColor average)
    {
        HsbColor value = ToHsb(average);
        return new HsbColor(
            value.H,
            Math.Min(value.S, MaxSaturation),
            Math.Clamp(value.B, MinBrightness, MaxBrightness));
    }

    public static HsbColor Lighter(HsbColor color, double fraction) =>
        new(color.H, color.S, Math.Min(color.B * (1.0 + fraction), 1.0));

    public static HsbColor ToHsb(RgbColor rgb)
    {
        double r = Math.Clamp(rgb.R, 0.0, 1.0);
        double g = Math.Clamp(rgb.G, 0.0, 1.0);
        double b = Math.Clamp(rgb.B, 0.0, 1.0);

        double high = Math.Max(r, Math.Max(g, b));
        double low = Math.Min(r, Math.Min(g, b));
        double delta = high - low;

        double hue = 0.0;
        if (delta > 0.0)
        {
            if (high == r)
            {
                hue = ((g - b) / delta) % 6.0;
            }
            else if (high == g)
            {
                hue = (b - r) / delta + 2.0;
            }
            else
            {
                hue = (r - g) / delta + 4.0;
            }

            hue /= 6.0;
            if (hue < 0.0)
            {
                hue += 1.0;
            }
        }

        double saturation = high == 0.0 ? 0.0 : delta / high;
        return new HsbColor(hue, saturation, high);
    }

    public static RgbColor ToRgb(HsbColor color)
    {
        double h = color.H * 6.0;
        double chroma = color.B * color.S;
        double x = chroma * (1.0 - Math.Abs(h % 2.0 - 1.0));
        double m = color.B - chroma;

        (double r, double g, double b) = ((int)h % 6) switch
        {
            0 => (chroma, x, 0.0),
            1 => (x, chroma, 0.0),
            2 => (0.0, chroma, x),
            3 => (0.0, x, chroma),
            4 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };

        return new RgbColor(r + m, g + m, b + m);
    }

    public static double RelativeLuminance(RgbColor rgb)
    {
        static double Linear(double channel) =>
            channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);

        return 0.2126 * Linear(rgb.R) + 0.7152 * Linear(rgb.G) + 0.0722 * Linear(rgb.B);
    }

    public static double Contrast(RgbColor first, RgbColor second)
    {
        double l1 = RelativeLuminance(first);
        double l2 = RelativeLuminance(second);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    public static RgbColor CompositeOver(RgbColor foreground, RgbColor background)
    {
        double outAlpha = foreground.A + background.A * (1.0 - foreground.A);
        if (outAlpha <= 0.0)
        {
            return new RgbColor(0.0, 0.0, 0.0, 0.0);
        }

        double invFg = 1.0 - foreground.A;
        double r = (foreground.R * foreground.A + background.R * background.A * invFg) / outAlpha;
        double g = (foreground.G * foreground.A + background.G * background.A * invFg) / outAlpha;
        double b = (foreground.B * foreground.A + background.B * background.A * invFg) / outAlpha;
        return new RgbColor(r, g, b, outAlpha);
    }
}
