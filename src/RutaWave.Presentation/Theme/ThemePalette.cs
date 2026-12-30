namespace RutaWave.Presentation.Theme;

/// <summary>
/// Single source of truth for the 16 design color tokens (default dark and macOS Increase Contrast equivalents)
/// from <c>docs/01-porting-map.md</c> §4.1 and macOS <c>Colors.xcassets</c>.
/// </summary>
public static class ThemePalette
{
    public static readonly RgbColor BrandRed = RgbColor.FromHex("#FFE8253F");
    public static readonly RgbColor AppIconGradientStart = RgbColor.FromHex("#FFE8253F");
    public static readonly RgbColor AppIconGradientEnd = RgbColor.FromHex("#FF9E0E24");

    public static ThemeColorSet Default { get; } = new(
        ThemeBase: RgbColor.FromBytes(0x31, 0x31, 0x31),
        SurfaceFill: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.10),
        SurfaceRaised: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.12),
        SurfaceField: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.15),
        SurfaceInverse: RgbColor.FromBytes(0xF1, 0xF1, 0xF1),
        TextPrimary: RgbColor.FromBytes(0xF1, 0xF1, 0xF1),
        TextSecondary: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.70),
        TextTertiary: RgbColor.FromBytes(0xAA, 0xAA, 0xAA),
        TextOnInverse: RgbColor.FromBytes(0x0F, 0x0F, 0x0F),
        TextDisabled: RgbColor.FromBytes(0x71, 0x71, 0x71),
        AccentProgress: RgbColor.FromBytes(0xFF, 0x00, 0x33),
        AccentLink: RgbColor.FromBytes(0x3E, 0xA6, 0xFF),
        StrokeSubtle: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.20),
        StrokeFocus: RgbColor.FromBytes(0xF1, 0xF1, 0xF1),
        Scrim: RgbColor.FromBytesAlpha(0x00, 0x00, 0x00, 0.60),
        Shadow: RgbColor.FromBytesAlpha(0x00, 0x00, 0x00, 0.25));

    public static ThemeColorSet Contrast { get; } = new(
        ThemeBase: RgbColor.FromBytes(0x31, 0x31, 0x31),
        SurfaceFill: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.16),
        SurfaceRaised: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.18),
        SurfaceField: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.22),
        SurfaceInverse: RgbColor.FromBytes(0xFF, 0xFF, 0xFF),
        TextPrimary: RgbColor.FromBytes(0xFF, 0xFF, 0xFF),
        TextSecondary: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.88),
        TextTertiary: RgbColor.FromBytes(0xCC, 0xCC, 0xCC),
        TextOnInverse: RgbColor.FromBytes(0x00, 0x00, 0x00),
        TextDisabled: RgbColor.FromBytes(0x99, 0x99, 0x99),
        AccentProgress: RgbColor.FromBytes(0xFF, 0x00, 0x33),
        AccentLink: RgbColor.FromBytes(0x8A, 0xC8, 0xFF),
        StrokeSubtle: RgbColor.FromBytesAlpha(0xFF, 0xFF, 0xFF, 0.45),
        StrokeFocus: RgbColor.FromBytes(0xFF, 0xFF, 0xFF),
        Scrim: RgbColor.FromBytesAlpha(0x00, 0x00, 0x00, 0.60),
        Shadow: RgbColor.FromBytesAlpha(0x00, 0x00, 0x00, 0.25));
}

public sealed record ThemeColorSet(
    RgbColor ThemeBase,
    RgbColor SurfaceFill,
    RgbColor SurfaceRaised,
    RgbColor SurfaceField,
    RgbColor SurfaceInverse,
    RgbColor TextPrimary,
    RgbColor TextSecondary,
    RgbColor TextTertiary,
    RgbColor TextOnInverse,
    RgbColor TextDisabled,
    RgbColor AccentProgress,
    RgbColor AccentLink,
    RgbColor StrokeSubtle,
    RgbColor StrokeFocus,
    RgbColor Scrim,
    RgbColor Shadow);
