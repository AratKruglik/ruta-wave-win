using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>The leading column of a numbered row: a track number or a chart position with its trend.</summary>
public sealed partial class RankLabel : UserControl
{
    public RankLabel() => InitializeComponent();

    internal void Show(int? number, ChartTrend? trend, IStrings strings)
    {
        NumberText.Text = number?.ToString(strings.Culture) ?? "";
        TrendBox.Visibility = VisibleIf(trend is not null);
        if (trend is not { } shown)
        {
            return;
        }

        TrendIcon.IconSource = AppResources.Get<IconSource>(shown switch
        {
            ChartTrend.Up => "IconCaretSolidUpSource",
            ChartTrend.Down => "IconCaretSolidDownSource",
            _ => "IconTrendNeutralSource",
        });
        TrendIcon.Foreground = AppResources.Get<Brush>(shown == ChartTrend.Up ? "TextPrimaryBrush" : "TextTertiaryBrush");
        ToolTipService.SetToolTip(TrendBox, ItemAccessibility.TrendLabel(shown, strings));
    }

    public void ShowPlaying(bool isPlaying, bool isPaused)
    {
        NumberText.Visibility = VisibleIf(!isPlaying);
        Glyph.Visibility = VisibleIf(isPlaying);
        Glyph.IsPaused = isPaused || !isPlaying;
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
}
