using RutaWave.Presentation.Theme;
using Xunit;

namespace RutaWave.Presentation.Tests;

/// <summary>
/// Pure colour-math tests ported from macOS <c>AppTests/ArtworkThemeTests.swift</c>.
/// </summary>
public class ThemeColorTests
{
    private static readonly RgbColor[] Inputs =
    [
        new(1, 0, 0),
        new(0, 1, 0),
        new(0, 0, 1),
        new(1, 1, 0),
        new(0, 0, 0),
        new(1, 1, 1),
        new(0.5, 0.5, 0.5),
        new(0.05, 0.02, 0.1),
        new(0.9, 0.95, 1),
    ];

    [Fact]
    public void ClampKeepsSaturationAndBrightnessInRange()
    {
        foreach (RgbColor input in Inputs)
        {
            HsbColor clamped = ThemeColorMath.BaseFromAverage(input);
            Assert.InRange(clamped.S, 0.0, ThemeColorMath.MaxSaturation);
            Assert.InRange(clamped.B, ThemeColorMath.MinBrightness, ThemeColorMath.MaxBrightness);
        }
    }

    [Fact]
    public void ClampKeepsTheHue()
    {
        RgbColor sample = new(0.9, 0.2, 0.3);
        HsbColor original = ThemeColorMath.ToHsb(sample);
        HsbColor clamped = ThemeColorMath.BaseFromAverage(sample);
        Assert.InRange(Math.Abs(clamped.H - original.H), 0.0, 1e-9);
    }

    [Fact]
    public void SecondaryTextKeepsReadableContrastOnEveryClampedExtreme()
    {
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
                RgbColor text = ThemeColorMath.CompositeOver(ThemePalette.Default.TextSecondary, background);
                Assert.True(ThemeColorMath.Contrast(text, background) >= 4.5);
            }
        }
    }

    [Fact]
    public void LighterStaysInRange()
    {
        foreach (RgbColor input in Inputs)
        {
            HsbColor lighter = ThemeColorMath.Lighter(ThemeColorMath.BaseFromAverage(input), ThemeColorMath.HeaderLift);
            Assert.InRange(lighter.B, 0.0, 1.0);
        }

        Assert.Equal(1.0, ThemeColorMath.Lighter(new HsbColor(0, 0, 0.95), 0.5).B, 9);
    }

    [Fact]
    public void RgbRoundTripsThroughHsb()
    {
        RgbColor color = new(0.3, 0.6, 0.2);
        RgbColor back = ThemeColorMath.ToRgb(ThemeColorMath.ToHsb(color));
        Assert.Equal(color.R, back.R, 9);
        Assert.Equal(color.G, back.G, 9);
        Assert.Equal(color.B, back.B, 9);
    }
}
