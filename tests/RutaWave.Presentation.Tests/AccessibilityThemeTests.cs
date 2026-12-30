using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using RutaWave.Presentation.Theme;
using Xunit;

namespace RutaWave.Presentation.Tests;

/// <summary>
/// Ported from macOS <c>AppTests/AccessibilityThemeTests.swift</c> with Windows typography (body 14)
/// and eased motion adaptations per ADR 0007, plus XAML-to-C# parity checks on <c>Colors.xaml</c>.
/// </summary>
public class AccessibilityThemeTests
{
    private static readonly XNamespace PresentationNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] ContrastRequiredTokens =
    [
        "ThemeBase",
        "SurfaceFill",
        "SurfaceRaised",
        "SurfaceField",
        "SurfaceInverse",
        "TextPrimary",
        "TextSecondary",
        "TextTertiary",
        "TextOnInverse",
        "TextDisabled",
        "AccentProgress",
        "AccentLink",
        "StrokeSubtle",
        "StrokeFocus",
    ];

    public static TheoryData<string> BrighterContrastTokens =>
    [
        "TextPrimary",
        "StrokeFocus",
        "AccentLink",
    ];

    public static TheoryData<string, bool> HoverAndSelectedRowCombinations =>
        new()
        {
            { "SurfaceFill", false },
            { "SurfaceFill", true },
            { "SurfaceRaised", false },
            { "SurfaceRaised", true },
        };

    public static TheoryData<string> GreyTextTokens =>
    [
        "TextTertiary",
        "TextDisabled",
    ];

    public static TheoryData<string, double> WindowsTextSizes =>
        new()
        {
            { "Caption", 12.0 },
            { "Body", 14.0 },
            { "Nav", 15.0 },
        };

    [Fact]
    public void DefaultValuesAreUnchanged()
    {
        ThemeColorSet d = ThemePalette.Default;

        Assert.Equal(0.70, d.TextSecondary.A, 6);
        Assert.Equal(0.20, d.StrokeSubtle.A, 6);
        Assert.Equal(0.10, d.SurfaceFill.A, 6);
        Assert.Equal(0.12, d.SurfaceRaised.A, 6);
        Assert.Equal(0.15, d.SurfaceField.A, 6);
        Assert.Equal(1.0, d.AccentProgress.R, 6);
        Assert.Equal(0.0, d.AccentProgress.G, 6);
        Assert.Equal(0x33 / 255.0, d.AccentProgress.B, 6);
        Assert.InRange(d.TextTertiary.R, 0xAA / 255.0 - 0.001, 0xAA / 255.0 + 0.001);
        Assert.InRange(d.TextDisabled.R, 0x71 / 255.0 - 0.001, 0x71 / 255.0 + 0.001);

        AssertGrey(d.ThemeBase, 0x31);
        AssertGrey(d.SurfaceInverse, 0xF1);
        AssertGrey(d.TextPrimary, 0xF1);
        AssertGrey(d.TextOnInverse, 0x0F);
        AssertGrey(d.StrokeFocus, 0xF1);

        Assert.InRange(d.AccentLink.R, 0x3E / 255.0 - 0.001, 0x3E / 255.0 + 0.001);
        Assert.InRange(d.AccentLink.G, 0xA6 / 255.0 - 0.001, 0xA6 / 255.0 + 0.001);
        Assert.InRange(d.AccentLink.B, 1.0 - 0.001, 1.0 + 0.001);
    }

    [Theory]
    [MemberData(nameof(BrighterContrastTokens))]
    public void HighContrastVariantDiffersFromDefault(string token)
    {
        RgbColor high = GetToken(ThemePalette.Contrast, token);
        RgbColor normal = GetToken(ThemePalette.Default, token);
        Assert.True(high.R + high.G + high.B > normal.R + normal.G + normal.B);
    }

    [Theory]
    [MemberData(nameof(HoverAndSelectedRowCombinations))]
    public void PlayingMarkKeepsFourPointFiveOnHoveredAndSelectedRows(string fillToken, bool highContrast)
    {
        ThemeColorSet set = highContrast ? ThemePalette.Contrast : ThemePalette.Default;
        double min = MinimumContrast(set.TextPrimary, GetToken(set, fillToken));
        Assert.True(min >= 4.5, $"Minimum contrast was {min:F2}.");
    }

    [Fact]
    public void DefaultSecondaryTextKeepsFourPointFive()
    {
        double min = MinimumContrast(ThemePalette.Default.TextSecondary);
        Assert.True(min >= 4.5, $"Minimum contrast was {min:F2}.");
    }

    [Fact]
    public void HighContrastSecondaryTextReachesSevenToOne()
    {
        double min = MinimumContrast(ThemePalette.Contrast.TextSecondary);
        Assert.True(min >= 7.0, $"Minimum contrast was {min:F2}.");
    }

    [Fact]
    public void HighContrastStrokeReachesThreeToOne()
    {
        double min = MinimumContrast(ThemePalette.Contrast.StrokeSubtle);
        Assert.True(min >= 3.0, $"Minimum contrast was {min:F2}.");
    }

    [Theory]
    [MemberData(nameof(GreyTextTokens))]
    public void HighContrastGreyTextIsStrongerThanDefault(string token)
    {
        double high = MinimumContrast(GetToken(ThemePalette.Contrast, token));
        double normal = MinimumContrast(GetToken(ThemePalette.Default, token));
        Assert.True(high > normal);
    }

    [Theory]
    [MemberData(nameof(WindowsTextSizes))]
    public void MappedTextStylesKeepTheirWindowsSize(string token, double expectedSize)
    {
        double actual = token switch
        {
            "Caption" => MotionTokens.CaptionFontSize,
            "Body" => MotionTokens.BodyFontSize,
            "Nav" => MotionTokens.NavFontSize,
            _ => throw new ArgumentOutOfRangeException(nameof(token)),
        };

        Assert.Equal(expectedSize, actual, 2);
    }

    [Fact]
    public void ReduceMotionDisablesAnimation()
    {
        Assert.Equal(TimeSpan.Zero, MotionTokens.ResolveDuration(MotionTokens.HoverSeconds, animationsEnabled: false));
        Assert.Equal(TimeSpan.Zero, MotionTokens.ResolveDuration(MotionTokens.PageSeconds, animationsEnabled: false));
        Assert.Equal(TimeSpan.FromSeconds(MotionTokens.HoverSeconds), MotionTokens.ResolveDuration(MotionTokens.HoverSeconds, animationsEnabled: true));
        Assert.Equal(TimeSpan.FromSeconds(MotionTokens.PageSeconds), MotionTokens.ResolveDuration(MotionTokens.PageSeconds, animationsEnabled: true));
    }

    [Fact]
    public void EveryReferencedAssetHasAHighContrastVariant()
    {
        foreach (string token in ContrastRequiredTokens)
        {
            _ = GetToken(ThemePalette.Default, token);
            _ = GetToken(ThemePalette.Contrast, token);
        }
    }

    [Fact]
    public void HighContrastSurfacesAreMoreOpaqueThanDefault()
    {
        foreach (string name in new[] { "SurfaceFill", "SurfaceRaised", "SurfaceField" })
        {
            Assert.True(GetToken(ThemePalette.Contrast, name).A > GetToken(ThemePalette.Default, name).A);
        }
    }

    [Fact]
    public void MotionDurationsKeepTheirValues()
    {
        Assert.Equal(0.12, MotionTokens.HoverSeconds, 6);
        Assert.Equal(0.2, MotionTokens.PanelSeconds, 6);
        Assert.Equal(0.5, MotionTokens.PageSeconds, 6);
        Assert.Equal(0.8, MotionTokens.PageSettledSeconds, 6);
        Assert.Equal(0.5, MotionTokens.PushSeconds, 6);
        Assert.Equal(3.0, MotionTokens.ToastSeconds, 6);
        Assert.Equal(6.0, MotionTokens.ToastActionSeconds, 6);
    }

    [Fact]
    public void ColorsXamlDefaultMatchesThemePalette()
    {
        string colorsPath = Path.Combine(FindRepoRoot(), "src", "RutaWave.App", "Theme", "Colors.xaml");
        XDocument doc = XDocument.Load(colorsPath);
        XElement defaultDict = doc.Descendants(PresentationNs + "ResourceDictionary")
            .First(d => string.Equals(d.Attribute(XamlNs + "Key")?.Value, "Default", StringComparison.Ordinal));

        Dictionary<string, RgbColor> xamlColors = new(StringComparer.Ordinal);
        foreach (XElement colorEl in defaultDict.Elements(PresentationNs + "Color"))
        {
            string? key = colorEl.Attribute(XamlNs + "Key")?.Value;
            if (!string.IsNullOrEmpty(key))
            {
                xamlColors[key] = RgbColor.FromHex(colorEl.Value);
            }
        }

        foreach (string token in ContrastRequiredTokens.Concat(["Scrim", "Shadow"]))
        {
            Assert.True(xamlColors.TryGetValue($"{token}Color", out RgbColor xamlColor), $"Missing {token}Color in Colors.xaml.");
            RgbColor expected = GetToken(ThemePalette.Default, token);
            Assert.InRange(xamlColor.R, expected.R - 0.005, expected.R + 0.005);
            Assert.InRange(xamlColor.G, expected.G - 0.005, expected.G + 0.005);
            Assert.InRange(xamlColor.B, expected.B - 0.005, expected.B + 0.005);
            Assert.InRange(xamlColor.A, expected.A - 0.005, expected.A + 0.005);
        }
    }

    private static double MinimumContrast(RgbColor foreground, RgbColor? fill = null)
    {
        double min = double.MaxValue;
        for (int step = 0; step < 36; step++)
        {
            double hue = step / 36.0;
            HsbColor[] extremes =
            [
                new(hue, ThemeColorMath.MaxSaturation, ThemeColorMath.MaxBrightness),
                new(hue, ThemeColorMath.MaxSaturation, ThemeColorMath.MinBrightness),
                new(hue, 0.0, ThemeColorMath.MaxBrightness),
            ];

            foreach (HsbColor baseHsb in extremes)
            {
                RgbColor background = ThemeColorMath.ToRgb(baseHsb);
                if (fill is { } fillColor)
                {
                    background = ThemeColorMath.CompositeOver(fillColor, background);
                }

                RgbColor compositedText = ThemeColorMath.CompositeOver(foreground, background);
                double ratio = ThemeColorMath.Contrast(compositedText, background);
                if (ratio < min)
                {
                    min = ratio;
                }
            }
        }

        return min;
    }

    private static RgbColor GetToken(ThemeColorSet set, string name) => name switch
    {
        "ThemeBase" => set.ThemeBase,
        "SurfaceFill" => set.SurfaceFill,
        "SurfaceRaised" => set.SurfaceRaised,
        "SurfaceField" => set.SurfaceField,
        "SurfaceInverse" => set.SurfaceInverse,
        "TextPrimary" => set.TextPrimary,
        "TextSecondary" => set.TextSecondary,
        "TextTertiary" => set.TextTertiary,
        "TextOnInverse" => set.TextOnInverse,
        "TextDisabled" => set.TextDisabled,
        "AccentProgress" => set.AccentProgress,
        "AccentLink" => set.AccentLink,
        "StrokeSubtle" => set.StrokeSubtle,
        "StrokeFocus" => set.StrokeFocus,
        "Scrim" => set.Scrim,
        "Shadow" => set.Shadow,
        _ => throw new ArgumentOutOfRangeException(nameof(name), $"Unknown token '{name}'."),
    };

    private static void AssertGrey(RgbColor color, byte component)
    {
        double expected = component / 255.0;
        Assert.InRange(color.R, expected - 0.001, expected + 0.001);
        Assert.InRange(color.G, expected - 0.001, expected + 0.001);
        Assert.InRange(color.B, expected - 0.001, expected + 0.001);
    }

    private static string FindRepoRoot([CallerFilePath] string callerPath = "")
    {
        DirectoryInfo? dir = new FileInfo(callerPath).Directory;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "RutaWave.Neutral.slnf")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
