using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RutaWave.Presentation.Theme;
using Xunit;

namespace RutaWave.Presentation.Tests;

/// <summary>
/// Additional unit and XAML-integrity coverage for <see cref="RgbColor"/>, <see cref="ThemeColorMath"/>,
/// <see cref="ThemePalette"/>, <see cref="MotionTokens"/>, and WinUI theme dictionary consistency.
/// </summary>
public sealed partial class ThemeMathAndTokensTests
{
    private static readonly XNamespace PresentationNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly HashSet<string> WinUiSystemStaticResources = new(StringComparer.Ordinal)
    {
        "SymbolThemeFontFamily",
    };

    [Fact]
    public void RgbColor_ParsesAndFormatsHexAndArgbRoundTrip()
    {
        RgbColor fromSix = RgbColor.FromHex("#313131");
        Assert.Equal(0xFF313131u, fromSix.ToArgb());
        Assert.Equal("#FF313131", fromSix.ToHex());

        RgbColor withoutHashAndPadded = RgbColor.FromHex("  1affffff  ");
        Assert.Equal(0x1AFFFFFFu, withoutHashAndPadded.ToArgb());
        Assert.Equal("#1AFFFFFF", withoutHashAndPadded.ToHex());

        RgbColor fromArgb = RgbColor.FromArgb(0x803EA6FFu);
        Assert.Equal(0x80 / 255.0, fromArgb.A, 6);
        Assert.Equal(0x3E / 255.0, fromArgb.R, 6);
        Assert.Equal(0xA6 / 255.0, fromArgb.G, 6);
        Assert.Equal(1.0, fromArgb.B, 6);

        RgbColor withAlpha = fromSix.WithAlpha(0.5);
        Assert.Equal(0.5, withAlpha.A, 6);
        Assert.Equal(fromSix.R, withAlpha.R, 6);

        RgbColor clamped = new(-0.5, 1.5, 0.5, 2.0);
        Assert.Equal(0xFF00FF80u, clamped.ToArgb());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RgbColor_FromHexRejectsEmptyOrWhitespace(string input)
    {
        Assert.Throws<ArgumentException>(() => RgbColor.FromHex(input));
    }

    [Fact]
    public void RgbColor_FromHexRejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => RgbColor.FromHex(null!));
    }

    [Theory]
    [InlineData("#123")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#123456789")]
    [InlineData("#ZZZZZZ")]
    [InlineData("#FFGGGGGG")]
    public void RgbColor_FromHexRejectsMalformedHex(string input)
    {
        Assert.Throws<FormatException>(() => RgbColor.FromHex(input));
    }

    [Fact]
    public void ThemeColorMath_NeutralConstantsMatch()
    {
        Assert.Equal(0xFF313131u, ThemeColorMath.NeutralArgb);
        Assert.Equal("#FF313131", ThemeColorMath.NeutralHex);

        RgbColor neutralRgb = RgbColor.FromArgb(ThemeColorMath.NeutralArgb);
        HsbColor fromRgb = ThemeColorMath.ToHsb(neutralRgb);
        Assert.Equal(fromRgb.H, ThemeColorMath.Neutral.H, 9);
        Assert.Equal(fromRgb.S, ThemeColorMath.Neutral.S, 9);
        Assert.Equal(fromRgb.B, ThemeColorMath.Neutral.B, 9);
    }

    [Theory]
    [InlineData(0.0, 0.0, 0.0, 0.0, 0.0, 0.0)]
    [InlineData(1.0, 1.0, 1.0, 0.0, 0.0, 1.0)]
    [InlineData(1.0, 0.5, 0.0, 1.0 / 12.0, 1.0, 1.0)]
    [InlineData(0.0, 1.0, 0.5, 2.5 / 6.0, 1.0, 1.0)]
    [InlineData(0.0, 0.5, 1.0, 3.5 / 6.0, 1.0, 1.0)]
    [InlineData(1.0, 0.0, 0.5, 5.5 / 6.0, 1.0, 1.0)]
    public void ThemeColorMath_ToHsbAndToRgbHandleAllHueSectorsAndGreys(
        double r,
        double g,
        double b,
        double expectedH,
        double expectedS,
        double expectedB)
    {
        HsbColor hsb = ThemeColorMath.ToHsb(new RgbColor(r, g, b));
        Assert.Equal(expectedH, hsb.H, 9);
        Assert.Equal(expectedS, hsb.S, 9);
        Assert.Equal(expectedB, hsb.B, 9);

        RgbColor back = ThemeColorMath.ToRgb(hsb);
        Assert.Equal(r, back.R, 9);
        Assert.Equal(g, back.G, 9);
        Assert.Equal(b, back.B, 9);
    }

    [Fact]
    public void ThemeColorMath_ToHsbClampsOutOfRangeChannelsAndToRgbWrapsHueOne()
    {
        HsbColor clamped = ThemeColorMath.ToHsb(new RgbColor(1.5, -0.2, 0.0));
        Assert.Equal(0.0, clamped.H, 9);
        Assert.Equal(1.0, clamped.S, 9);
        Assert.Equal(1.0, clamped.B, 9);

        RgbColor atOne = ThemeColorMath.ToRgb(new HsbColor(1.0, 1.0, 1.0));
        Assert.Equal(1.0, atOne.R, 9);
        Assert.Equal(0.0, atOne.G, 9);
        Assert.Equal(0.0, atOne.B, 9);
    }

    [Fact]
    public void ThemeColorMath_LuminanceContrastAndCompositeOverCoverAllBranches()
    {
        RgbColor black = new(0.0, 0.0, 0.0);
        RgbColor white = new(1.0, 1.0, 1.0);

        Assert.Equal(0.0, ThemeColorMath.RelativeLuminance(black), 9);
        Assert.Equal(1.0, ThemeColorMath.RelativeLuminance(white), 9);
        Assert.Equal(21.0, ThemeColorMath.Contrast(white, black), 6);
        Assert.Equal(21.0, ThemeColorMath.Contrast(black, white), 6);
        Assert.Equal(1.0, ThemeColorMath.Contrast(black, black), 6);

        // Linear segment below 0.03928 threshold
        double lowLum = ThemeColorMath.RelativeLuminance(new RgbColor(0.03, 0.03, 0.03));
        Assert.Equal(0.03 / 12.92, lowLum, 9);

        // Both fully transparent -> transparent black without division by zero
        RgbColor transparentResult = ThemeColorMath.CompositeOver(new RgbColor(1, 0, 0, 0), new RgbColor(0, 1, 0, 0));
        Assert.Equal(new RgbColor(0, 0, 0, 0), transparentResult);

        // Semi-transparent foreground over semi-transparent background
        RgbColor semiResult = ThemeColorMath.CompositeOver(new RgbColor(1, 0, 0, 0.5), new RgbColor(0, 0, 1, 0.5));
        Assert.Equal(0.75, semiResult.A, 9);
        Assert.Equal(2.0 / 3.0, semiResult.R, 9);
        Assert.Equal(0.0, semiResult.G, 9);
        Assert.Equal(1.0 / 3.0, semiResult.B, 9);

        // Zero-alpha foreground over opaque background preserves background
        RgbColor zeroFg = ThemeColorMath.CompositeOver(new RgbColor(1, 0, 0, 0), new RgbColor(0.2, 0.4, 0.6, 1.0));
        Assert.Equal(0.2, zeroFg.R, 9);
        Assert.Equal(0.4, zeroFg.G, 9);
        Assert.Equal(0.6, zeroFg.B, 9);
        Assert.Equal(1.0, zeroFg.A, 9);
    }

    [Fact]
    public void ThemePalette_BrandConstantsMatchSpec()
    {
        Assert.Equal("#FFE8253F", ThemePalette.BrandRed.ToHex());
        Assert.Equal("#FFE8253F", ThemePalette.AppIconGradientStart.ToHex());
        Assert.Equal("#FF9E0E24", ThemePalette.AppIconGradientEnd.ToHex());
    }

    [Fact]
    public void MotionTokens_TypographyAndDurationConstantsMatchXamlDictionaries()
    {
        string repoRoot = FindRepoRoot();
        XDocument typographyDoc = XDocument.Load(Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Typography.xaml"));
        XDocument metricsDoc = XDocument.Load(Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Metrics.xaml"));

        Dictionary<string, double> typoDoubles = ExtractDoubles(typographyDoc);
        Assert.Equal(MotionTokens.DisplayFontSize, typoDoubles["FontSizeDisplay"], 6);
        Assert.Equal(MotionTokens.ShelfTitleFontSize, typoDoubles["FontSizeShelfTitle"], 6);
        Assert.Equal(MotionTokens.ShelfStraplineFontSize, typoDoubles["FontSizeShelfStrapline"], 6);
        Assert.Equal(MotionTokens.BodyFontSize, typoDoubles["FontSizeBody"], 6);
        Assert.Equal(MotionTokens.TitleFontSize, typoDoubles["FontSizeTitle"], 6);
        Assert.Equal(MotionTokens.ButtonFontSize, typoDoubles["FontSizeButton"], 6);
        Assert.Equal(MotionTokens.TabFontSize, typoDoubles["FontSizeTab"], 6);
        Assert.Equal(MotionTokens.NavFontSize, typoDoubles["FontSizeNav"], 6);
        Assert.Equal(MotionTokens.CaptionFontSize, typoDoubles["FontSizeCaption"], 6);
        Assert.Equal(MotionTokens.LyricsFontSize, typoDoubles["FontSizeLyrics"], 6);
        Assert.Equal(MotionTokens.LyricsCurrentFontSize, typoDoubles["FontSizeLyricsCurrent"], 6);
        Assert.Equal(MotionTokens.LyricsLineHeight, typoDoubles["LineHeightLyrics"], 6);
        Assert.Equal(MotionTokens.LyricsCurrentLineHeight, typoDoubles["LineHeightLyricsCurrent"], 6);
        Assert.Equal(MotionTokens.ExplicitBadgeFontSize, typoDoubles["FontSizeExplicitBadge"], 6);

        Dictionary<string, double> metricDoubles = ExtractDoubles(metricsDoc);
        Assert.Equal(MotionTokens.HoverSeconds, metricDoubles["MotionHoverSeconds"], 6);
        Assert.Equal(MotionTokens.PanelSeconds, metricDoubles["MotionPanelSeconds"], 6);
        Assert.Equal(MotionTokens.PageSeconds, metricDoubles["MotionPageSeconds"], 6);
        Assert.Equal(MotionTokens.PageSettledSeconds, metricDoubles["MotionPageSettledSeconds"], 6);
        Assert.Equal(MotionTokens.PushSeconds, metricDoubles["MotionPushSeconds"], 6);
        Assert.Equal(MotionTokens.ToastSeconds, metricDoubles["MotionToastSeconds"], 6);
        Assert.Equal(MotionTokens.ToastActionSeconds, metricDoubles["MotionToastActionSeconds"], 6);
    }

    [Fact]
    public void AppThemeDictionaries_MergeInDependencyOrderAndResolveAllStaticAndThemeReferences()
    {
        string repoRoot = FindRepoRoot();
        string appDir = Path.Combine(repoRoot, "src", "RutaWave.App");
        XDocument appDoc = XDocument.Load(Path.Combine(appDir, "App.xaml"));

        List<string> mergedOrder = appDoc.Root!
            .Descendants(PresentationNs + "ResourceDictionary")
            .Attributes("Source")
            .Select(a => a.Value.Replace('\\', '/'))
            .ToList();

        Assert.Equal(
            [
                "Theme/Colors.xaml",
                "Theme/Typography.xaml",
                "Theme/Metrics.xaml",
                "Theme/Icons.xaml",
                "Theme/Buttons.xaml",
                "Theme/Lists.xaml",
                "Theme/TextBoxes.xaml",
            ],
            mergedOrder);

        HashSet<string> definedStaticKeys = new(WinUiSystemStaticResources, StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> themeDictKeys = new(StringComparer.Ordinal);

        foreach (string relPath in mergedOrder)
        {
            XDocument doc = XDocument.Load(Path.Combine(appDir, relPath));

            // Check StaticResource references resolve from keys defined earlier or in the same dictionary
            HashSet<string> localKeys = CollectDictionaryKeys(doc);
            HashSet<string> availableNow = new(definedStaticKeys, StringComparer.Ordinal);
            availableNow.UnionWith(localKeys);

            foreach (string staticRef in FindMarkupRefs(doc.ToString(), "StaticResource"))
            {
                Assert.True(
                    availableNow.Contains(staticRef),
                    $"{relPath} references {{StaticResource {staticRef}}} which is not defined in prior or current Theme dictionaries.");
            }

            definedStaticKeys.UnionWith(localKeys);

            if (relPath.Equals("Theme/Colors.xaml", StringComparison.Ordinal))
            {
                foreach (XElement dict in doc.Descendants(PresentationNs + "ResourceDictionary")
                    .Where(d => d.Attribute(XamlNs + "Key") is not null))
                {
                    string dictKey = dict.Attribute(XamlNs + "Key")!.Value;
                    themeDictKeys[dictKey] = dict.Elements()
                        .Select(e => e.Attribute(XamlNs + "Key")?.Value)
                        .Where(k => !string.IsNullOrEmpty(k))
                        .Select(k => k!)
                        .ToHashSet(StringComparer.Ordinal);
                }
            }
        }

        Assert.True(themeDictKeys.ContainsKey("Default"));
        Assert.True(themeDictKeys.ContainsKey("HighContrast"));

        // Every custom theme brush referenced via ThemeResource in Theme/*.xaml, MainWindow.xaml, and ThemeGalleryPage.xaml
        // must exist in both Default and HighContrast dictionaries.
        string[] xamlConsumers =
        [
            "Theme/Typography.xaml",
            "Theme/Buttons.xaml",
            "Theme/Lists.xaml",
            "Theme/TextBoxes.xaml",
            "MainWindow.xaml",
            "ThemeGalleryPage.xaml",
        ];

        foreach (string relPath in xamlConsumers)
        {
            string xml = File.ReadAllText(Path.Combine(appDir, relPath));
            foreach (string staticRef in FindMarkupRefs(xml, "StaticResource"))
            {
                Assert.True(
                    definedStaticKeys.Contains(staticRef),
                    $"{relPath} references {{StaticResource {staticRef}}} which is not defined in Theme dictionaries.");
            }

            foreach (string themeRef in FindMarkupRefs(xml, "ThemeResource"))
            {
                if (themeRef.StartsWith("ListViewItem", StringComparison.Ordinal) ||
                    themeRef.StartsWith("System", StringComparison.Ordinal))
                {
                    continue;
                }

                Assert.True(
                    themeDictKeys["Default"].Contains(themeRef),
                    $"{relPath} references {{ThemeResource {themeRef}}} which is missing from Colors.xaml Default.");
                Assert.True(
                    themeDictKeys["HighContrast"].Contains(themeRef),
                    $"{relPath} references {{ThemeResource {themeRef}}} which is missing from Colors.xaml HighContrast.");
            }
        }

        // Verify C# Application.Current.Resources["..."] lookups in SignInDialog.cs resolve to defined keys
        string signInText = File.ReadAllText(Path.Combine(appDir, "Auth", "SignInDialog.cs"));
        foreach (Match match in AppResourcesLookupRegex().Matches(signInText))
        {
            string key = match.Groups[1].Value;
            Assert.True(
                definedStaticKeys.Contains(key) || themeDictKeys["Default"].Contains(key),
                $"SignInDialog.cs looks up missing resource '{key}'.");
        }
    }

    [Theory]
    [InlineData("SurfaceRaisedBrush", "{StaticResource SurfaceRaisedColor}", "{ThemeResource SystemColorButtonFaceColor}")]
    [InlineData("ButtonOutlineBrush", "#00000000", "{ThemeResource SystemColorButtonTextColor}")]
    [InlineData("BarActiveFillBrush", "{StaticResource SurfaceFillColor}", "#00000000")]
    [InlineData("BarActiveRingBrush", "#00000000", "{ThemeResource SystemColorWindowTextColor}")]
    [InlineData("ButtonOutlineThickness", "0", "1")]
    [InlineData("ListSelectionIndicatorEnabled", "False", "True")]
    public void ColorsXaml_ContrastThemesKeepButtonsActiveStateAndSelectionVisible(
        string key,
        string expectedDefault,
        string expectedHighContrast)
    {
        XDocument doc = XDocument.Load(Path.Combine(FindRepoRoot(), "src", "RutaWave.App", "Theme", "Colors.xaml"));

        Assert.Equal(expectedDefault, ValueIn("Default"));
        Assert.Equal(expectedHighContrast, ValueIn("HighContrast"));

        string ValueIn(string theme)
        {
            XElement resource = doc.Descendants(PresentationNs + "ResourceDictionary")
                .Single(d => d.Attribute(XamlNs + "Key")?.Value == theme)
                .Elements()
                .Single(e => e.Attribute(XamlNs + "Key")?.Value == key);
            return resource.Attribute("Color")?.Value ?? resource.Value;
        }
    }

    private static Dictionary<string, double> ExtractDoubles(XDocument doc)
    {
        Dictionary<string, double> result = new(StringComparer.Ordinal);
        foreach (XElement el in doc.Root!.Elements(XamlNs + "Double"))
        {
            string? key = el.Attribute(XamlNs + "Key")?.Value;
            if (!string.IsNullOrEmpty(key))
            {
                result[key] = double.Parse(el.Value, CultureInfo.InvariantCulture);
            }
        }

        return result;
    }

    private static HashSet<string> CollectDictionaryKeys(XDocument doc)
    {
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (XElement el in doc.Root!.Descendants())
        {
            if (el.Parent?.Name == PresentationNs + "ResourceDictionary.ThemeDictionaries")
            {
                continue;
            }

            string? key = el.Attribute(XamlNs + "Key")?.Value;
            if (!string.IsNullOrEmpty(key))
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    private static IEnumerable<string> FindMarkupRefs(string xml, string extension)
    {
        Regex regex = new($@"\{{{extension}\s+([A-Za-z0-9_]+)\}}", RegexOptions.CultureInvariant);
        foreach (Match match in regex.Matches(xml))
        {
            yield return match.Groups[1].Value;
        }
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

        throw new DirectoryNotFoundException("Could not locate repository root containing RutaWave.Neutral.slnf.");
    }

    [GeneratedRegex(@"Application\.Current\.Resources\[""([A-Za-z0-9_]+)""\]", RegexOptions.CultureInvariant)]
    private static partial Regex AppResourcesLookupRegex();
}
