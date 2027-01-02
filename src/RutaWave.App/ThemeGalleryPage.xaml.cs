#if DEBUG
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using Windows.UI.ViewManagement;

namespace RutaWave.App;

/// <summary>Debug-only page displaying all theme tokens, styles, controls, and icons.</summary>
public sealed partial class ThemeGalleryPage : Page
{
    private static readonly string[] ColorTokenNames =
    [
        "ThemeBaseBrush",
        "SurfaceFillBrush",
        "SurfaceRaisedBrush",
        "SurfaceFieldBrush",
        "SurfaceInverseBrush",
        "TextPrimaryBrush",
        "TextSecondaryBrush",
        "TextTertiaryBrush",
        "TextOnInverseBrush",
        "TextDisabledBrush",
        "AccentProgressBrush",
        "AccentLinkBrush",
        "StrokeSubtleBrush",
        "StrokeFocusBrush",
        "ScrimBrush",
        "ShadowBrush",
    ];

    public ThemeGalleryPage()
    {
        InitializeComponent();
        UpdateSystemStatus();
        PopulateColorTokens();
        PopulateIcons();
    }

    private void OnRefreshStatusClick(object sender, RoutedEventArgs e)
    {
        UpdateSystemStatus();
    }

    private void UpdateSystemStatus()
    {
        AccessibilitySettings accessibility = new();
        SystemStateText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"AnimationsEnabled: {MotionHelper.AreAnimationsEnabled} | AcrylicAllowed: {TransparencyState.IsAcrylicAllowed} | HighContrast: {accessibility.HighContrast} ({accessibility.HighContrastScheme})");
    }

    private void PopulateColorTokens()
    {
        foreach (string key in ColorTokenNames)
        {
            Brush? brush = Application.Current.Resources[key] as Brush;
            StackPanel row = new()
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
            };
            row.Children.Add(new Border
            {
                Width = 48,
                Height = 24,
                Background = brush,
                BorderBrush = Application.Current.Resources["StrokeSubtleBrush"] as Brush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
            });
            row.Children.Add(new TextBlock
            {
                Text = key,
                Style = Application.Current.Resources["BodyTextStyle"] as Style,
                VerticalAlignment = VerticalAlignment.Center,
            });
            ColorTokensPanel.Children.Add(row);
        }
    }

    private void PopulateIcons()
    {
        foreach (KeyValuePair<object, object> entry in EnumerateAllThemeResources())
        {
            if (entry.Key is not string key || !key.StartsWith("Icon", StringComparison.Ordinal))
            {
                continue;
            }

            StackPanel row = new()
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
            };

            if (key.EndsWith("PathData", StringComparison.Ordinal))
            {
                PathIcon icon = AppResources.PathIcon(key);
                icon.Width = icon.Height = 24;
                row.Children.Add(icon);
                row.Children.Add(new TextBlock
                {
                    Text = $"{key} (drawn vector)",
                    Style = Application.Current.Resources["BodyTextStyle"] as Style,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            else if (entry.Value is string glyph)
            {
                int codePoint = char.ConvertToUtf32(glyph, 0);
                row.Children.Add(new FontIcon
                {
                    Glyph = glyph,
                    FontSize = 16,
                    Width = 24,
                    Height = 24,
                });
                row.Children.Add(new TextBlock
                {
                    Text = string.Create(CultureInfo.InvariantCulture, $"{key} (U+{codePoint:X4})"),
                    Style = Application.Current.Resources["BodyTextStyle"] as Style,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            else if (entry.Value is IconSource source)
            {
                IconElement element = source.CreateIconElement();
                element.Width = 24;
                element.Height = 24;
                row.Children.Add(element);
                row.Children.Add(new TextBlock
                {
                    Text = $"{key} (drawn vector)",
                    Style = Application.Current.Resources["BodyTextStyle"] as Style,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            else
            {
                continue;
            }

            IconsPanel.Children.Add(row);
        }
    }

    private static IEnumerable<KeyValuePair<object, object>> EnumerateAllThemeResources()
    {
        foreach (ResourceDictionary dict in Application.Current.Resources.MergedDictionaries)
        {
            foreach (KeyValuePair<object, object> entry in dict)
            {
                yield return entry;
            }
        }
    }
}
#endif
