using System.Globalization;

namespace RutaWave.Presentation.Theme;

/// <summary>An sRGB color with channel components in [0, 1].</summary>
public readonly record struct RgbColor(double R, double G, double B, double A = 1.0)
{
    public static RgbColor FromBytes(byte r, byte g, byte b, byte a = 255) =>
        new(r / 255.0, g / 255.0, b / 255.0, a / 255.0);

    public static RgbColor FromBytesAlpha(byte r, byte g, byte b, double alpha) =>
        new(r / 255.0, g / 255.0, b / 255.0, alpha);

    public static RgbColor FromArgb(uint argb) =>
        FromBytes(
            (byte)((argb >> 16) & 0xFF),
            (byte)((argb >> 8) & 0xFF),
            (byte)(argb & 0xFF),
            (byte)((argb >> 24) & 0xFF));

    public static RgbColor FromHex(string hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hex);
        ReadOnlySpan<char> span = hex.AsSpan().Trim();
        if (span.StartsWith("#", StringComparison.Ordinal))
        {
            span = span[1..];
        }

        if (span.Length == 6)
        {
            byte r6 = byte.Parse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte g6 = byte.Parse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte b6 = byte.Parse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return FromBytes(r6, g6, b6);
        }

        if (span.Length == 8)
        {
            byte a8 = byte.Parse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte r8 = byte.Parse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte g8 = byte.Parse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte b8 = byte.Parse(span[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return FromBytes(r8, g8, b8, a8);
        }

        throw new FormatException($"Expected #RRGGBB or #AARRGGBB hex color, got '{hex}'.");
    }

    public uint ToArgb()
    {
        uint a = ToByte(A);
        uint r = ToByte(R);
        uint g = ToByte(G);
        uint b = ToByte(B);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    public string ToHex() => string.Create(CultureInfo.InvariantCulture, $"#{ToArgb():X8}");

    public RgbColor WithAlpha(double alpha) => new(R, G, B, alpha);

    private static uint ToByte(double component) =>
        (uint)Math.Clamp(Math.Round(component * 255.0), 0.0, 255.0);
}

/// <summary>An HSB (hue, saturation, brightness) color with components in [0, 1].</summary>
public readonly record struct HsbColor(double H, double S, double B);
