using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace RutaWave.Presentation.Tests;

public sealed partial class ThemeAcceptanceTests
{
    private static readonly XNamespace PresentationNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] SixteenColorTokens =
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
        "Scrim",
        "Shadow",
    ];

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

    // Story 1, AC 1: Dark RequestedTheme, merged Theme dictionaries, and #FF0033 accent overrides isolating Windows accent color.
    [Fact]
    public void Story1_AppMergesThemeDictionariesInDarkModeAndOverridesAccentToBrandRed()
    {
        string repoRoot = FindRepoRoot();
        string appXamlPath = Path.Combine(repoRoot, "src", "RutaWave.App", "App.xaml");
        XDocument appDoc = XDocument.Load(appXamlPath);
        XElement root = appDoc.Root!;

        Assert.Equal("Dark", (string?)root.Attribute("RequestedTheme"));

        List<string> mergedSources = root
            .Descendants(PresentationNs + "ResourceDictionary")
            .Attributes("Source")
            .Select(a => a.Value.Replace('\\', '/'))
            .ToList();

        string[] expectedDictionaries =
        [
            "Theme/Colors.xaml",
            "Theme/Typography.xaml",
            "Theme/Metrics.xaml",
            "Theme/Icons.xaml",
            "Theme/Buttons.xaml",
            "Theme/Lists.xaml",
            "Theme/TextBoxes.xaml",
        ];

        foreach (string expected in expectedDictionaries)
        {
            Assert.Contains(mergedSources, s => s.EndsWith(expected, StringComparison.OrdinalIgnoreCase));
        }

        string colorsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Colors.xaml");
        Assert.True(File.Exists(colorsPath), $"Expected {colorsPath} to exist.");

        XDocument colorsDoc = XDocument.Load(colorsPath);
        XElement defaultDict = GetThemeDictionary(colorsDoc, "Default");

        Dictionary<string, string> defaultColors = ExtractColorValues(defaultDict);
        Assert.True(defaultColors.TryGetValue("SystemAccentColor", out string? accentHex), "Default theme dictionary must override SystemAccentColor.");
        Assert.Equal("#FFFF0033", accentHex, ignoreCase: true);

        string[] accentRampKeys =
        [
            "SystemAccentColorLight1",
            "SystemAccentColorLight2",
            "SystemAccentColorLight3",
            "SystemAccentColorDark1",
            "SystemAccentColorDark2",
            "SystemAccentColorDark3",
        ];

        foreach (string key in accentRampKeys)
        {
            Assert.True(defaultColors.ContainsKey(key), $"Default theme dictionary must override {key} to isolate Windows accent color.");
        }

        HashSet<string> allResourceKeys = ExtractAllResourceKeys(defaultDict);
        string[] requiredAccentControlOverrides =
        [
            "AccentFillColorDefaultBrush",
            "ToggleSwitchFillOn",
            "SliderThumbBackground",
            "SliderTrackValueFill",
            "ProgressRingForegroundThemeBrush",
            "SelectorBarItemPillFill",
        ];

        foreach (string key in requiredAccentControlOverrides)
        {
            Assert.Contains(key, allResourceKeys);
        }
    }

    // Story 1, AC 2: Focus visual brushes use strokeFocus (#F1F1F1 in Default, system contrast in HighContrast).
    [Fact]
    public void Story1_ColorsOverridesFocusVisualsWithStrokeFocus()
    {
        string repoRoot = FindRepoRoot();
        string colorsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Colors.xaml");
        Assert.True(File.Exists(colorsPath), $"Expected {colorsPath} to exist.");

        XDocument colorsDoc = XDocument.Load(colorsPath);
        XElement defaultDict = GetThemeDictionary(colorsDoc, "Default");
        Dictionary<string, string> defaultColors = ExtractColorValues(defaultDict);

        Assert.True(defaultColors.TryGetValue("FocusStrokeColorOuter", out string? outerHex), "Default dictionary must override FocusStrokeColorOuter.");
        Assert.Equal("#FFF1F1F1", outerHex, ignoreCase: true);
        Assert.True(defaultColors.TryGetValue("FocusStrokeColorInner", out string? innerHex), "Default dictionary must override FocusStrokeColorInner.");
        Assert.Equal("#FF0F0F0F", innerHex, ignoreCase: true);

        HashSet<string> defaultKeys = ExtractAllResourceKeys(defaultDict);
        Assert.Contains("SystemControlFocusVisualPrimaryBrush", defaultKeys);
        Assert.Contains("SystemControlFocusVisualSecondaryBrush", defaultKeys);

        XElement highContrastDict = GetThemeDictionary(colorsDoc, "HighContrast");
        HashSet<string> hcKeys = ExtractAllResourceKeys(highContrastDict);
        Assert.True(
            hcKeys.Contains("SystemControlFocusVisualPrimaryBrush") || hcKeys.Contains("FocusStrokeColorOuter"),
            "HighContrast dictionary must define focus visual overrides.");
    }

    // Story 1, AC 3: No literal colour, font size, or animation duration exists outside Theme/ in non-debug app code.
    [Fact]
    public void Story1_AppCodeOutsideThemeContainsNoHardcodedColorFontSizeOrDurationLiterals()
    {
        string repoRoot = FindRepoRoot();
        string appDir = Path.Combine(repoRoot, "src", "RutaWave.App");
        string themeDir = Path.Combine(appDir, "Theme") + Path.DirectorySeparatorChar;

        List<string> violations = [];

        foreach (string file in Directory.EnumerateFiles(appDir, "*.*", SearchOption.AllDirectories))
        {
            if (!file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) &&
                !file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // The XAML compiler copies Theme/*.xaml into obj/.
            string topFolder = Path.GetRelativePath(appDir, file).Split(Path.DirectorySeparatorChar)[0];
            if (topFolder is "obj" or "bin" || file.StartsWith(themeDir, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string fileName = Path.GetFileName(file);
            if (fileName.Equals("PlayerDebugWindow.cs", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("ThemeGallery", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relative = Path.GetRelativePath(repoRoot, file);
            string content = File.ReadAllText(file);

            if (HardcodedFontSizeRegex().IsMatch(content))
            {
                violations.Add($"{relative}: hardcoded FontSize");
            }

            if (HardcodedHexColorRegex().IsMatch(content) || HardcodedFromArgbRegex().IsMatch(content))
            {
                violations.Add($"{relative}: hardcoded color literal");
            }

            if (HardcodedDurationRegex().IsMatch(content))
            {
                violations.Add($"{relative}: hardcoded animation duration");
            }
        }

        Assert.True(violations.Count == 0, $"Found hardcoded theme literals outside Theme/:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    // Story 2, AC 1: HighContrast dictionary uses Windows system contrast colors for readability across dark and light contrast themes.
    [Fact]
    public void Story2_HighContrastDictionaryUsesWindowsSystemContrastColors()
    {
        string repoRoot = FindRepoRoot();
        string colorsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Colors.xaml");
        Assert.True(File.Exists(colorsPath), $"Expected {colorsPath} to exist.");

        XDocument colorsDoc = XDocument.Load(colorsPath);
        XElement hcDict = GetThemeDictionary(colorsDoc, "HighContrast");
        string hcXml = hcDict.ToString();

        Assert.Contains("SystemColor", hcXml, StringComparison.Ordinal);

        string[] requiredTokens =
        [
            "ThemeBase",
            "SurfaceFill",
            "SurfaceRaised",
            "TextPrimary",
            "TextSecondary",
            "TextDisabled",
            "StrokeSubtle",
            "StrokeFocus",
        ];

        HashSet<string> hcKeys = ExtractAllResourceKeys(hcDict);
        foreach (string token in requiredTokens)
        {
            Assert.True(
                hcKeys.Any(k => k.StartsWith(token, StringComparison.OrdinalIgnoreCase)),
                $"HighContrast dictionary is missing resource for {token}.");
        }

        // Per Plan Proposal 1, HighContrast surfaces must not hardcode dark #313131 so light contrast themes (e.g., Desert) remain legible.
        Dictionary<string, string> hcColors = ExtractColorValues(hcDict);
        Assert.DoesNotContain(hcColors, kv => kv.Value.Equals("#FF313131", StringComparison.OrdinalIgnoreCase));
    }

    // Story 2, AC 2: Motion constants match 01 §3.4 and animations disable when Animation effects are off.
    [Fact]
    public void Story2_MotionDurationsMatchSpecAndDisableWhenAnimationsAreOff()
    {
        Type motionType = LoadPresentationType("RutaWave.Presentation.Theme.MotionTokens");

        Assert.Equal(0.12, ReadDoubleMember(motionType, null, "HoverSeconds"), 6);
        Assert.Equal(0.2, ReadDoubleMember(motionType, null, "PanelSeconds"), 6);
        Assert.Equal(0.5, ReadDoubleMember(motionType, null, "PageSeconds"), 6);
        Assert.Equal(0.8, ReadDoubleMember(motionType, null, "PageSettledSeconds"), 6);
        Assert.Equal(0.5, ReadDoubleMember(motionType, null, "PushSeconds"), 6);
        Assert.Equal(3.0, ReadDoubleMember(motionType, null, "ToastSeconds"), 6);
        Assert.Equal(6.0, ReadDoubleMember(motionType, null, "ToastActionSeconds"), 6);

        MethodInfo? resolve = motionType.GetMethod("ResolveDuration", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(resolve);

        object? disabledResult = resolve.Invoke(null, [0.12, false]);
        Assert.True(IsZeroOrNullDuration(disabledResult), $"Expected 0/Zero/null duration when animations are disabled, got '{disabledResult}'.");

        object? enabledResult = resolve.Invoke(null, [0.12, true]);
        Assert.True(MatchesSeconds(enabledResult, 0.12), $"Expected 0.12s duration when animations are enabled, got '{enabledResult}'.");

        string repoRoot = FindRepoRoot();
        string motionHelperPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "MotionHelper.cs");
        Assert.True(File.Exists(motionHelperPath), $"Expected {motionHelperPath} to exist.");
        string motionHelperText = File.ReadAllText(motionHelperPath);
        Assert.Contains("AnimationsEnabled", motionHelperText, StringComparison.Ordinal);
    }

    // Story 2, AC 3: TransparencyState checks Transparency effects, battery saver, remote session, and --opaque-glass override.
    [Fact]
    public void Story2_TransparencyStateDefinesAcrylicAndOpaqueFallbackContract()
    {
        string repoRoot = FindRepoRoot();
        string transparencyPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "TransparencyState.cs");
        Assert.True(File.Exists(transparencyPath), $"Expected {transparencyPath} to exist.");

        string content = File.ReadAllText(transparencyPath);
        Assert.Contains("IsAcrylicAllowed", content, StringComparison.Ordinal);
        Assert.Contains("IsOpaque", content, StringComparison.Ordinal);
        Assert.Contains("Changed", content, StringComparison.Ordinal);
        Assert.Contains("AdvancedEffectsEnabled", content, StringComparison.Ordinal);
        Assert.Contains("EnergySaverStatus", content, StringComparison.Ordinal);
        Assert.Contains("SM_REMOTESESSION", content, StringComparison.Ordinal);

        string nativeMethodsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "NativeMethods.txt");
        Assert.Contains("GetSystemMetrics", File.ReadAllText(nativeMethodsPath), StringComparison.Ordinal);

        string programPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Program.cs");
        Assert.Contains("--opaque-glass", File.ReadAllText(programPath), StringComparison.Ordinal);
    }

    // Story 3, AC 1: All restyled system button styles exist with hover (0.12s), press (0.7 / 0.97), and disabled (0.4) feedback.
    [Fact]
    public void Story3_ButtonsDefinesAllRestyledButtonStylesWithFeedbackTokens()
    {
        string repoRoot = FindRepoRoot();
        string buttonsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Buttons.xaml");
        string metricsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Metrics.xaml");
        string behaviorPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "ThemeBehavior.cs");

        Assert.True(File.Exists(buttonsPath), $"Expected {buttonsPath} to exist.");
        Assert.True(File.Exists(metricsPath), $"Expected {metricsPath} to exist.");
        Assert.True(File.Exists(behaviorPath), $"Expected {behaviorPath} to exist.");

        XDocument buttonsDoc = XDocument.Load(buttonsPath);
        Dictionary<string, XElement> stylesByKey = buttonsDoc.Descendants(PresentationNs + "Style")
            .Where(s => s.Attribute(XamlNs + "Key") is not null)
            .ToDictionary(s => s.Attribute(XamlNs + "Key")!.Value, s => s, StringComparer.Ordinal);

        string[] expectedStyles =
        [
            "PillButtonStyle",
            "ProminentPillButtonStyle",
            "IconButtonLiftStyle",
            "IconButtonCircleStyle",
            "IconButtonHighlightStyle",
            "IconButtonNoneStyle",
            "LinkButtonStyle",
            "BarIconButtonStyle",
            "BarIconToggleButtonStyle",
            "CircleIconButtonStyle",
            "CircleIconToggleButtonStyle",
            "ScrollArrowButtonStyle",
        ];

        foreach (string styleKey in expectedStyles)
        {
            Assert.True(stylesByKey.TryGetValue(styleKey, out XElement? style), $"Buttons.xaml is missing style '{styleKey}'.");
            string? targetType = style.Attribute("TargetType")?.Value;
            Assert.True(
                targetType is "Button" or "ToggleButton",
                $"Style '{styleKey}' must target system Button or ToggleButton, found '{targetType}'.");
        }

        string combined = File.ReadAllText(buttonsPath) + "\n" + File.ReadAllText(metricsPath) + "\n" + File.ReadAllText(behaviorPath);
        Assert.Contains("0.4", combined, StringComparison.Ordinal);
        Assert.Contains("0.7", combined, StringComparison.Ordinal);
        Assert.Contains("0.97", combined, StringComparison.Ordinal);
    }

    // Story 3, AC 2: LinkButton configures underline on hover and pointing hand cursor.
    [Fact]
    public void Story3_LinkButtonConfiguresUnderlineAndHandCursor()
    {
        string repoRoot = FindRepoRoot();
        string buttonsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Buttons.xaml");
        string cursorGridPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "CursorGrid.cs");
        string behaviorPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "ThemeBehavior.cs");

        Assert.True(File.Exists(buttonsPath), $"Expected {buttonsPath} to exist.");
        Assert.True(File.Exists(cursorGridPath), $"Expected {cursorGridPath} to exist.");
        Assert.True(File.Exists(behaviorPath), $"Expected {behaviorPath} to exist.");

        XDocument buttonsDoc = XDocument.Load(buttonsPath);
        XElement? linkStyle = buttonsDoc.Descendants(PresentationNs + "Style")
            .FirstOrDefault(s => string.Equals(s.Attribute(XamlNs + "Key")?.Value, "LinkButtonStyle", StringComparison.Ordinal));
        Assert.NotNull(linkStyle);

        string linkXml = linkStyle.ToString();
        Assert.Contains("Underline", linkXml, StringComparison.Ordinal);
        Assert.True(
            linkXml.Contains("Hand", StringComparison.OrdinalIgnoreCase) ||
            File.ReadAllText(behaviorPath).Contains("Hand", StringComparison.OrdinalIgnoreCase),
            "LinkButton must configure a pointing hand cursor on hover.");
    }

    // Story 3, AC 3: BarIconButton hit target >= 32 and contrast/active state; ScrollArrowButton hidden from accessibility tree.
    [Fact]
    public void Story3_BarIconAndScrollArrowButtonsEnforceHitTargetAndAccessibility()
    {
        string repoRoot = FindRepoRoot();
        string buttonsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Buttons.xaml");
        Assert.True(File.Exists(buttonsPath), $"Expected {buttonsPath} to exist.");

        XDocument buttonsDoc = XDocument.Load(buttonsPath);

        XElement? barButton = buttonsDoc.Descendants(PresentationNs + "Style")
            .FirstOrDefault(s => string.Equals(s.Attribute(XamlNs + "Key")?.Value, "BarIconButtonStyle", StringComparison.Ordinal));
        XElement? barToggle = buttonsDoc.Descendants(PresentationNs + "Style")
            .FirstOrDefault(s => string.Equals(s.Attribute(XamlNs + "Key")?.Value, "BarIconToggleButtonStyle", StringComparison.Ordinal));
        Assert.NotNull(barButton);
        Assert.NotNull(barToggle);

        string barXml = barButton.ToString() + barToggle.ToString();
        Assert.True(
            barXml.Contains("32", StringComparison.Ordinal) || barXml.Contains("HitTarget", StringComparison.OrdinalIgnoreCase),
            "BarIconButton must enforce minimum 32 hit target.");

        XElement? scrollArrow = buttonsDoc.Descendants(PresentationNs + "Style")
            .FirstOrDefault(s => string.Equals(s.Attribute(XamlNs + "Key")?.Value, "ScrollArrowButtonStyle", StringComparison.Ordinal));
        Assert.NotNull(scrollArrow);
        Assert.Contains("AccessibilityView", scrollArrow.ToString(), StringComparison.Ordinal);
        Assert.Contains("Raw", scrollArrow.ToString(), StringComparison.Ordinal);
    }

    // Story 3, AC 4: ListView item container styles remove reveal border, standard removes selection pill, sidebar retains indicator.
    [Fact]
    public void Story3_ListsDefinesStandardAndSidebarListViewItemStyles()
    {
        string repoRoot = FindRepoRoot();
        string listsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Lists.xaml");
        Assert.True(File.Exists(listsPath), $"Expected {listsPath} to exist.");

        XDocument listsDoc = XDocument.Load(listsPath);
        List<XElement> styles = listsDoc.Descendants(PresentationNs + "Style")
            .Where(s => string.Equals(s.Attribute("TargetType")?.Value, "ListViewItem", StringComparison.Ordinal))
            .ToList();

        XElement? standardStyle = styles.FirstOrDefault(s =>
            string.Equals(s.Attribute(XamlNs + "Key")?.Value, "RutaWaveListViewItemStyle", StringComparison.Ordinal));
        XElement? sidebarStyle = styles.FirstOrDefault(s =>
            string.Equals(s.Attribute(XamlNs + "Key")?.Value, "SidebarListViewItemStyle", StringComparison.Ordinal));
        XElement? implicitStyle = styles.FirstOrDefault(s => s.Attribute(XamlNs + "Key") is null);

        Assert.NotNull(standardStyle);
        Assert.NotNull(sidebarStyle);
        Assert.NotNull(implicitStyle);

        string standardXml = standardStyle.ToString();
        Assert.Contains("SelectionIndicatorVisualEnabled", standardXml, StringComparison.Ordinal);
        Assert.Contains("False", standardXml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SurfaceFill", standardXml, StringComparison.Ordinal);
        Assert.Contains("SurfaceRaised", standardXml, StringComparison.Ordinal);

        string sidebarXml = sidebarStyle.ToString();
        Assert.Contains("SelectionIndicatorVisualEnabled", sidebarXml, StringComparison.Ordinal);
        Assert.Contains("True", sidebarXml, StringComparison.OrdinalIgnoreCase);
    }

    // Story 4, AC 1: Icons.xaml exposes a named resource per row of 01 §4.4 with PUA glyphs and drawn geometries for gaps.
    [Fact]
    public void Story4_IconsCoversAllPortingMapRowsWithPuaGlyphsAndDrawnGeometries()
    {
        string repoRoot = FindRepoRoot();
        string portingMapPath = Path.Combine(repoRoot, "docs", "01-porting-map.md");
        int portingMapIconRows = CountPortingMapIconRows(portingMapPath);
        Assert.True(portingMapIconRows >= 45, $"Expected at least 45 rows in 01 §4.4, found {portingMapIconRows}.");

        string iconsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Icons.xaml");
        Assert.True(File.Exists(iconsPath), $"Expected {iconsPath} to exist.");

        XDocument iconsDoc = XDocument.Load(iconsPath);
        List<XElement> keyedResources = iconsDoc.Root!
            .Elements()
            .Where(e => e.Attribute(XamlNs + "Key") is not null)
            .ToList();

        Assert.True(
            keyedResources.Count >= portingMapIconRows,
            $"Icons.xaml defines {keyedResources.Count} keyed resources, expected at least {portingMapIconRows} to cover 01 §4.4.");

        // Every x:String is a path or a glyph, and a glyph must use a Segoe Fluent Icons PUA code point (U+E700..U+F8FF).
        foreach (XElement glyphEl in keyedResources.Where(e => e.Name == XamlNs + "String"))
        {
            string value = glyphEl.Value.Trim();
            Assert.True(value.Length >= 1, $"Empty glyph string for '{glyphEl.Attribute(XamlNs + "Key")?.Value}'.");
            if (glyphEl.Attribute(XamlNs + "Key")!.Value.EndsWith("PathData", StringComparison.Ordinal))
            {
                // A drawn icon, not a glyph.
                Assert.StartsWith("M ", value, StringComparison.Ordinal);
                continue;
            }

            int codePoint = char.ConvertToUtf32(value, 0);
            Assert.InRange(codePoint, 0xE700, 0xF8FF);
        }

        string iconsXml = iconsDoc.ToString();
        Assert.Contains("Geometry", iconsXml, StringComparison.Ordinal);
        Assert.Contains("PlayNext", iconsXml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AddToQueue", iconsXml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Bookmark", iconsXml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NowPlaying", iconsXml, StringComparison.OrdinalIgnoreCase);
    }

    // Story 4, AC 2 & Req 7: Typography tokens (Segoe UI Variable, body 14, tabular digits) and #if DEBUG ThemeGallery + --theme-gallery.
    [Fact]
    public void Story4_TypographyDefinesSegoeUiVariableAndDebugThemeGalleryExists()
    {
        string repoRoot = FindRepoRoot();
        string typographyPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Typography.xaml");
        Assert.True(File.Exists(typographyPath), $"Expected {typographyPath} to exist.");

        XDocument typographyDoc = XDocument.Load(typographyPath);
        string typographyXml = typographyDoc.ToString();
        Assert.Contains("Segoe UI Variable", typographyXml, StringComparison.Ordinal);

        string[] expectedTextStyles =
        [
            "DisplayTextStyle",
            "ShelfTitleTextStyle",
            "ShelfStraplineTextStyle",
            "BodyTextStyle",
            "TitleTextStyle",
            "ButtonTextStyle",
            "TabTextStyle",
            "NavTextStyle",
            "CaptionTextStyle",
            "LyricsTextStyle",
            "LyricsCurrentTextStyle",
            "ExplicitBadgeTextStyle",
            "TimeCaptionTextStyle",
            "RankBodyTextStyle",
        ];

        HashSet<string> styleKeys = typographyDoc.Descendants(PresentationNs + "Style")
            .Attributes(XamlNs + "Key")
            .Select(a => a.Value)
            .ToHashSet(StringComparer.Ordinal);

        foreach (string styleKey in expectedTextStyles)
        {
            Assert.Contains(styleKey, styleKeys);
        }

        Assert.Contains("Tabular", typographyXml, StringComparison.Ordinal);

        string galleryPageXaml = Path.Combine(repoRoot, "src", "RutaWave.App", "ThemeGalleryPage.xaml");
        string galleryPageCs = Path.Combine(repoRoot, "src", "RutaWave.App", "ThemeGalleryPage.xaml.cs");
        string galleryWindowCs = Path.Combine(repoRoot, "src", "RutaWave.App", "ThemeGalleryWindow.cs");
        Assert.True(File.Exists(galleryPageXaml), $"Expected {galleryPageXaml} to exist.");
        Assert.True(File.Exists(galleryPageCs), $"Expected {galleryPageCs} to exist.");
        Assert.True(File.Exists(galleryWindowCs), $"Expected {galleryWindowCs} to exist.");

        Assert.Contains("#if DEBUG", File.ReadAllText(galleryWindowCs), StringComparison.Ordinal);

        string programCs = File.ReadAllText(Path.Combine(repoRoot, "src", "RutaWave.App", "Program.cs"));
        Assert.Contains("--theme-gallery", programCs, StringComparison.Ordinal);
        Assert.Contains("#if DEBUG", programCs, StringComparison.Ordinal);

        string mainWindowCs = File.ReadAllText(Path.Combine(repoRoot, "src", "RutaWave.App", "MainWindow.xaml.cs"));
        Assert.Contains("ThemeGalleryWindow", mainWindowCs, StringComparison.Ordinal);
    }

    // Story 5, AC 1: Default palette hex/alpha values match 01 §4.1 and Colors.xaml Default dictionary.
    [Fact]
    public void Story5_ThemePaletteDefaultValuesMatchSpecAndColorsXaml()
    {
        (Type paletteType, object? defaultSet, _) = LoadThemePaletteSets();

        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "ThemeBase"), 0x31 / 255.0, 0x31 / 255.0, 0x31 / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "SurfaceFill"), 1.0, 1.0, 1.0, 0.10);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "SurfaceRaised"), 1.0, 1.0, 1.0, 0.12);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "SurfaceField"), 1.0, 1.0, 1.0, 0.15);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "SurfaceInverse"), 0xF1 / 255.0, 0xF1 / 255.0, 0xF1 / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "TextPrimary"), 0xF1 / 255.0, 0xF1 / 255.0, 0xF1 / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "TextSecondary"), 1.0, 1.0, 1.0, 0.70);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "TextTertiary"), 0xAA / 255.0, 0xAA / 255.0, 0xAA / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "TextOnInverse"), 0x0F / 255.0, 0x0F / 255.0, 0x0F / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "TextDisabled"), 0x71 / 255.0, 0x71 / 255.0, 0x71 / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "AccentProgress"), 1.0, 0.0, 0x33 / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "AccentLink"), 0x3E / 255.0, 0xA6 / 255.0, 1.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "StrokeSubtle"), 1.0, 1.0, 1.0, 0.20);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "StrokeFocus"), 0xF1 / 255.0, 0xF1 / 255.0, 0xF1 / 255.0, 1.0);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "Scrim"), 0.0, 0.0, 0.0, 0.60);
        AssertColorMatches(ReadTokenColor(paletteType, defaultSet, "Default", "Shadow"), 0.0, 0.0, 0.0, 0.25);

        string repoRoot = FindRepoRoot();
        string colorsPath = Path.Combine(repoRoot, "src", "RutaWave.App", "Theme", "Colors.xaml");
        Assert.True(File.Exists(colorsPath), $"Expected {colorsPath} to exist.");

        XDocument colorsDoc = XDocument.Load(colorsPath);
        XElement defaultDict = GetThemeDictionary(colorsDoc, "Default");
        Dictionary<string, string> xamlColors = ExtractColorValues(defaultDict);

        foreach (string token in SixteenColorTokens)
        {
            string? hex = FindTokenHex(xamlColors, token);
            Assert.False(string.IsNullOrEmpty(hex), $"Colors.xaml Default dictionary is missing color for '{token}'.");
            (double R, double G, double B, double A) xamlRgba = ParseHexColor(hex);
            (double R, double G, double B, double A) paletteRgba = ReadTokenColor(paletteType, defaultSet, "Default", token);
            AssertColorMatches(xamlRgba, paletteRgba.R, paletteRgba.G, paletteRgba.B, paletteRgba.A, tolerance: 0.005);
        }
    }

    // Story 5, AC 2 & AC 3: Contrast tokens exist for all Contrast-column entries and Contrast surfaces are more opaque.
    [Fact]
    public void Story5_ThemePaletteContrastVariantsExistAndSurfacesAreMoreOpaque()
    {
        (Type paletteType, object? defaultSet, object? contrastSet) = LoadThemePaletteSets();

        foreach (string token in ContrastRequiredTokens)
        {
            _ = ReadTokenColor(paletteType, defaultSet, "Default", token);
            _ = ReadTokenColor(paletteType, contrastSet, "Contrast", token);
        }

        foreach (string surface in new[] { "SurfaceFill", "SurfaceRaised", "SurfaceField" })
        {
            double defaultAlpha = ReadTokenColor(paletteType, defaultSet, "Default", surface).A;
            double contrastAlpha = ReadTokenColor(paletteType, contrastSet, "Contrast", surface).A;
            Assert.True(contrastAlpha > defaultAlpha, $"{surface} contrast alpha ({contrastAlpha}) must exceed default ({defaultAlpha}).");
        }
    }

    // Story 5, AC 4: Contrast TextPrimary, StrokeFocus, AccentLink are brighter; Contrast TextTertiary & TextDisabled have higher min contrast.
    [Fact]
    public void Story5_ThemePaletteContrastTextAndFocusAreBrighterAndStronger()
    {
        (Type paletteType, object? defaultSet, object? contrastSet) = LoadThemePaletteSets();
        Type colorMathType = LoadPresentationType("RutaWave.Presentation.Theme.ThemeColorMath");

        foreach (string token in new[] { "TextPrimary", "StrokeFocus", "AccentLink" })
        {
            (double R, double G, double B, double _) normal = ReadTokenColor(paletteType, defaultSet, "Default", token);
            (double R, double G, double B, double _) high = ReadTokenColor(paletteType, contrastSet, "Contrast", token);
            Assert.True(high.R + high.G + high.B > normal.R + normal.G + normal.B, $"{token} contrast variant must be brighter than default.");
        }

        foreach (string token in new[] { "TextTertiary", "TextDisabled" })
        {
            double defaultMin = MinimumContrastAcrossExtremes(colorMathType, ReadTokenColor(paletteType, defaultSet, "Default", token));
            double contrastMin = MinimumContrastAcrossExtremes(colorMathType, ReadTokenColor(paletteType, contrastSet, "Contrast", token));
            Assert.True(contrastMin > defaultMin, $"{token} contrast minimum ({contrastMin:F2}) must exceed default ({defaultMin:F2}).");
        }
    }

    // Story 5, AC 5: TextSecondary keeps >= 4.5:1 (default) and >= 7:1 (contrast) across all clamped artwork extremes.
    [Fact]
    public void Story5_ThemePaletteSecondaryTextMeetsWcagContrastAcrossAllExtremes()
    {
        (Type paletteType, object? defaultSet, object? contrastSet) = LoadThemePaletteSets();
        Type colorMathType = LoadPresentationType("RutaWave.Presentation.Theme.ThemeColorMath");

        double defaultMin = MinimumContrastAcrossExtremes(colorMathType, ReadTokenColor(paletteType, defaultSet, "Default", "TextSecondary"));
        double contrastMin = MinimumContrastAcrossExtremes(colorMathType, ReadTokenColor(paletteType, contrastSet, "Contrast", "TextSecondary"));

        Assert.True(defaultMin >= 4.5, $"Default TextSecondary minimum contrast was {defaultMin:F2}, expected >= 4.5.");
        Assert.True(contrastMin >= 7.0, $"Contrast TextSecondary minimum contrast was {contrastMin:F2}, expected >= 7.0.");
    }

    // Story 5, AC 6: TextPrimary achieves >= 4.5:1 on both SurfaceFill and SurfaceRaised across all extremes (default and contrast).
    [Fact]
    public void Story5_ThemePalettePrimaryTextMeetsFourPointFiveOnHoverAndSelectedSurfaces()
    {
        (Type paletteType, object? defaultSet, object? contrastSet) = LoadThemePaletteSets();
        Type colorMathType = LoadPresentationType("RutaWave.Presentation.Theme.ThemeColorMath");

        foreach ((string mode, object? set) in new[] { ("Default", defaultSet), ("Contrast", contrastSet) })
        {
            (double R, double G, double B, double A) textPrimary = ReadTokenColor(paletteType, set, mode, "TextPrimary");
            foreach (string fillToken in new[] { "SurfaceFill", "SurfaceRaised" })
            {
                (double R, double G, double B, double A) fill = ReadTokenColor(paletteType, set, mode, fillToken);
                double min = MinimumContrastAcrossExtremes(colorMathType, textPrimary, fill);
                Assert.True(min >= 4.5, $"{mode} TextPrimary on {fillToken} minimum contrast was {min:F2}, expected >= 4.5.");
            }
        }
    }

    // Story 5, AC 7: Contrast StrokeSubtle achieves >= 3:1 across all clamped artwork extremes.
    [Fact]
    public void Story5_ThemePaletteContrastStrokeSubtleReachesThreeToOne()
    {
        (Type paletteType, _, object? contrastSet) = LoadThemePaletteSets();
        Type colorMathType = LoadPresentationType("RutaWave.Presentation.Theme.ThemeColorMath");

        double min = MinimumContrastAcrossExtremes(colorMathType, ReadTokenColor(paletteType, contrastSet, "Contrast", "StrokeSubtle"));
        Assert.True(min >= 3.0, $"Contrast StrokeSubtle minimum contrast was {min:F2}, expected >= 3.0.");
    }

    // Story 5 (ThemeColorMath contract): clamping saturation/brightness, preserving hue, lighter range, and HSB<->RGB round-trip.
    [Fact]
    public void Story5_ThemeColorMathClampsExtremesAndRoundTripsHsbRgb()
    {
        Type colorMathType = LoadPresentationType("RutaWave.Presentation.Theme.ThemeColorMath");
        Type rgbType = LoadPresentationType("RutaWave.Presentation.Theme.RgbColor");
        LoadPresentationType("RutaWave.Presentation.Theme.HsbColor");

        double maxSat = ReadDoubleMember(colorMathType, null, "MaxSaturation");
        double minBright = ReadDoubleMember(colorMathType, null, "MinBrightness");
        double maxBright = ReadDoubleMember(colorMathType, null, "MaxBrightness");
        double headerLift = ReadDoubleMember(colorMathType, null, "HeaderLift");

        Assert.Equal(0.45, maxSat, 6);
        Assert.Equal(0.18, minBright, 6);
        Assert.Equal(0.28, maxBright, 6);
        Assert.Equal(0.15, headerLift, 6);

        MethodInfo toHsb = colorMathType.GetMethod("ToHsb", BindingFlags.Public | BindingFlags.Static)!;
        MethodInfo toRgb = colorMathType.GetMethod("ToRgb", BindingFlags.Public | BindingFlags.Static)!;
        MethodInfo baseFromAverage = colorMathType.GetMethod("BaseFromAverage", BindingFlags.Public | BindingFlags.Static)!;
        MethodInfo lighter = colorMathType.GetMethod("Lighter", BindingFlags.Public | BindingFlags.Static)!;

        object sampleRgb = CreateRgb(rgbType, 0.3, 0.6, 0.2, 1.0);
        object hsb = toHsb.Invoke(null, [sampleRgb])!;
        object roundTripped = toRgb.Invoke(null, [hsb])!;

        Assert.Equal(0.3, ReadDoubleMember(rgbType, roundTripped, "R"), 9);
        Assert.Equal(0.6, ReadDoubleMember(rgbType, roundTripped, "G"), 9);
        Assert.Equal(0.2, ReadDoubleMember(rgbType, roundTripped, "B"), 9);

        object extremeRgb = CreateRgb(rgbType, 0.9, 0.2, 0.3, 1.0);
        object clampedHsb = InvokeBaseFromAverage(baseFromAverage, extremeRgb, 0.9, 0.2, 0.3);
        double clampedS = ReadDoubleMember(clampedHsb.GetType(), clampedHsb, "S");
        double clampedB = ReadDoubleMember(clampedHsb.GetType(), clampedHsb, "B");
        Assert.InRange(clampedS, 0.0, maxSat);
        Assert.InRange(clampedB, minBright, maxBright);

        object liftedHsb = lighter.Invoke(null, [clampedHsb, headerLift])!;
        double liftedB = ReadDoubleMember(liftedHsb.GetType(), liftedHsb, "B");
        Assert.InRange(liftedB, 0.0, 1.0);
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

    private static Type LoadPresentationType(string fullName)
    {
        Assembly assembly = Assembly.Load("RutaWave.Presentation");
        Type? type = assembly.GetType(fullName);
        Assert.NotNull(type);
        return type;
    }

    private static (Type PaletteType, object? DefaultSet, object? ContrastSet) LoadThemePaletteSets()
    {
        Type paletteType = LoadPresentationType("RutaWave.Presentation.Theme.ThemePalette");
        object? defaultSet = paletteType.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        object? contrastSet = paletteType.GetProperty("Contrast", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        return (paletteType, defaultSet, contrastSet);
    }

    private static (double R, double G, double B, double A) ReadTokenColor(
        Type paletteType,
        object? tokenSet,
        string variantName,
        string tokenName)
    {
        object? value = null;
        if (tokenSet is not null)
        {
            Type setType = tokenSet.GetType();
            value = setType.GetProperty(tokenName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(tokenSet)
                ?? setType.GetField(tokenName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(tokenSet);
        }
        else
        {
            Type? nested = paletteType.GetNestedType(variantName);
            value = nested?.GetProperty(tokenName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                ?? nested?.GetField(tokenName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        }

        Assert.NotNull(value);
        Type valueType = value.GetType();
        if (valueType == typeof(string))
        {
            return ParseHexColor((string)value);
        }

        if (valueType == typeof(uint))
        {
            uint argb = (uint)value;
            return (
                ((argb >> 16) & 0xFF) / 255.0,
                ((argb >> 8) & 0xFF) / 255.0,
                (argb & 0xFF) / 255.0,
                ((argb >> 24) & 0xFF) / 255.0);
        }

        return (
            ReadDoubleMember(valueType, value, "R"),
            ReadDoubleMember(valueType, value, "G"),
            ReadDoubleMember(valueType, value, "B"),
            ReadDoubleMember(valueType, value, "A"));
    }

    private static double ReadDoubleMember(Type type, object? instance, string name)
    {
        PropertyInfo? prop = type.GetProperty(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
        if (prop is not null)
        {
            return Convert.ToDouble(prop.GetValue(instance), CultureInfo.InvariantCulture);
        }

        FieldInfo? field = type.GetField(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
        Assert.NotNull(field);
        return Convert.ToDouble(field.GetValue(instance), CultureInfo.InvariantCulture);
    }

    private static object CreateRgb(Type rgbType, double r, double g, double b, double a)
    {
        ConstructorInfo? fourArg = rgbType.GetConstructor([typeof(double), typeof(double), typeof(double), typeof(double)]);
        if (fourArg is not null)
        {
            return fourArg.Invoke([r, g, b, a]);
        }

        ConstructorInfo? threeArg = rgbType.GetConstructor([typeof(double), typeof(double), typeof(double)]);
        Assert.NotNull(threeArg);
        return threeArg.Invoke([r, g, b]);
    }

    private static object CreateHsb(Type hsbType, double h, double s, double b)
    {
        ConstructorInfo? ctor = hsbType.GetConstructor([typeof(double), typeof(double), typeof(double)]);
        Assert.NotNull(ctor);
        return ctor.Invoke([h, s, b]);
    }

    private static object InvokeBaseFromAverage(MethodInfo baseFromAverage, object rgb, double r, double g, double b)
    {
        ParameterInfo[] parameters = baseFromAverage.GetParameters();
        if (parameters.Length == 1)
        {
            return baseFromAverage.Invoke(null, [rgb])!;
        }

        return baseFromAverage.Invoke(null, [r, g, b])!;
    }

    private static double MinimumContrastAcrossExtremes(
        Type colorMathType,
        (double R, double G, double B, double A) foreground,
        (double R, double G, double B, double A)? underFill = null)
    {
        Type rgbType = LoadPresentationType("RutaWave.Presentation.Theme.RgbColor");
        Type hsbType = LoadPresentationType("RutaWave.Presentation.Theme.HsbColor");

        double maxSat = ReadDoubleMember(colorMathType, null, "MaxSaturation");
        double minBright = ReadDoubleMember(colorMathType, null, "MinBrightness");
        double maxBright = ReadDoubleMember(colorMathType, null, "MaxBrightness");

        MethodInfo toRgb = colorMathType.GetMethod("ToRgb", BindingFlags.Public | BindingFlags.Static)!;
        MethodInfo contrast = colorMathType.GetMethod("Contrast", BindingFlags.Public | BindingFlags.Static)!;

        double minContrast = double.MaxValue;

        for (int step = 0; step < 36; step++)
        {
            double hue = step / 36.0;
            object[] extremes =
            [
                CreateHsb(hsbType, hue, maxSat, maxBright),
                CreateHsb(hsbType, hue, maxSat, minBright),
                CreateHsb(hsbType, hue, 0.0, maxBright),
            ];

            foreach (object hsb in extremes)
            {
                object baseRgbObj = toRgb.Invoke(null, [hsb])!;
                double bgR = ReadDoubleMember(rgbType, baseRgbObj, "R");
                double bgG = ReadDoubleMember(rgbType, baseRgbObj, "G");
                double bgB = ReadDoubleMember(rgbType, baseRgbObj, "B");

                if (underFill is { } fill)
                {
                    bgR = fill.A * fill.R + (1.0 - fill.A) * bgR;
                    bgG = fill.A * fill.G + (1.0 - fill.A) * bgG;
                    bgB = fill.A * fill.B + (1.0 - fill.A) * bgB;
                }

                double fgR = foreground.A * foreground.R + (1.0 - foreground.A) * bgR;
                double fgG = foreground.A * foreground.G + (1.0 - foreground.A) * bgG;
                double fgB = foreground.A * foreground.B + (1.0 - foreground.A) * bgB;

                object bgArg = CreateRgb(rgbType, bgR, bgG, bgB, 1.0);
                object fgArg = CreateRgb(rgbType, fgR, fgG, fgB, 1.0);

                double ratio = Convert.ToDouble(contrast.Invoke(null, [fgArg, bgArg]), CultureInfo.InvariantCulture);
                if (ratio < minContrast)
                {
                    minContrast = ratio;
                }
            }
        }

        return minContrast;
    }

    private static XElement GetThemeDictionary(XDocument doc, string key)
    {
        XElement? dict = doc.Descendants(PresentationNs + "ResourceDictionary")
            .FirstOrDefault(d => string.Equals(d.Attribute(XamlNs + "Key")?.Value, key, StringComparison.Ordinal));
        Assert.NotNull(dict);
        return dict;
    }

    private static Dictionary<string, string> ExtractColorValues(XElement dictionary)
    {
        Dictionary<string, string> colors = new(StringComparer.OrdinalIgnoreCase);

        foreach (XElement el in dictionary.Elements())
        {
            string? key = el.Attribute(XamlNs + "Key")?.Value;
            if (string.IsNullOrEmpty(key))
            {
                continue;
            }

            if (el.Name == PresentationNs + "Color")
            {
                colors[key] = el.Value.Trim();
            }
            else if (el.Name == PresentationNs + "SolidColorBrush")
            {
                string? colorAttr = el.Attribute("Color")?.Value;
                if (!string.IsNullOrEmpty(colorAttr) && colorAttr.StartsWith('#'))
                {
                    colors[key] = colorAttr.Trim();
                }
            }
        }

        return colors;
    }

    private static HashSet<string> ExtractAllResourceKeys(XElement dictionary)
    {
        return dictionary.Elements()
            .Select(e => e.Attribute(XamlNs + "Key")?.Value)
            .Where(k => !string.IsNullOrEmpty(k))
            .Select(k => k!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string? FindTokenHex(Dictionary<string, string> xamlColors, string token)
    {
        string[] candidates = [token, $"{token}Color", $"{token}Brush"];
        foreach (string candidate in candidates)
        {
            if (xamlColors.TryGetValue(candidate, out string? hex) && hex.StartsWith('#'))
            {
                return hex;
            }
        }

        return null;
    }

    private static (double R, double G, double B, double A) ParseHexColor(string hex)
    {
        string raw = hex.Trim().TrimStart('#');
        if (raw.Length == 6)
        {
            raw = "FF" + raw;
        }

        Assert.Equal(8, raw.Length);
        byte a = byte.Parse(raw[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte r = byte.Parse(raw[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte g = byte.Parse(raw[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte b = byte.Parse(raw[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (r / 255.0, g / 255.0, b / 255.0, a / 255.0);
    }

    private static void AssertColorMatches(
        (double R, double G, double B, double A) actual,
        double expectedR,
        double expectedG,
        double expectedB,
        double expectedA,
        double tolerance = 0.001)
    {
        Assert.InRange(actual.R, expectedR - tolerance, expectedR + tolerance);
        Assert.InRange(actual.G, expectedG - tolerance, expectedG + tolerance);
        Assert.InRange(actual.B, expectedB - tolerance, expectedB + tolerance);
        Assert.InRange(actual.A, expectedA - tolerance, expectedA + tolerance);
    }

    private static bool IsZeroOrNullDuration(object? value) => value switch
    {
        null => true,
        double d => Math.Abs(d) < 1e-9,
        TimeSpan ts => ts == TimeSpan.Zero,
        _ => false,
    };

    private static bool MatchesSeconds(object? value, double expectedSeconds) => value switch
    {
        double d => Math.Abs(d - expectedSeconds) < 1e-9,
        TimeSpan ts => Math.Abs(ts.TotalSeconds - expectedSeconds) < 1e-9,
        _ => false,
    };

    private static int CountPortingMapIconRows(string portingMapPath)
    {
        string[] lines = File.ReadAllLines(portingMapPath);
        bool inIconsSection = false;
        bool pastHeader = false;
        int count = 0;

        foreach (string line in lines)
        {
            if (line.StartsWith("### 4.4.", StringComparison.Ordinal))
            {
                inIconsSection = true;
                continue;
            }

            if (inIconsSection && line.StartsWith("### ", StringComparison.Ordinal))
            {
                break;
            }

            if (!inIconsSection || !line.StartsWith('|'))
            {
                continue;
            }

            if (line.Contains("---", StringComparison.Ordinal))
            {
                pastHeader = true;
                continue;
            }

            if (pastHeader)
            {
                count++;
            }
        }

        return count;
    }

    [GeneratedRegex(@"FontSize\s*=\s*""?\d+", RegexOptions.CultureInvariant)]
    private static partial Regex HardcodedFontSizeRegex();

    [GeneratedRegex(@"#[0-9A-Fa-f]{6,8}\b", RegexOptions.CultureInvariant)]
    private static partial Regex HardcodedHexColorRegex();

    [GeneratedRegex(@"Color\.FromArgb\(", RegexOptions.CultureInvariant)]
    private static partial Regex HardcodedFromArgbRegex();

    [GeneratedRegex(@"Duration\s*=\s*""\d+:\d+:", RegexOptions.CultureInvariant)]
    private static partial Regex HardcodedDurationRegex();
}
