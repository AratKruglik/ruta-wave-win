using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;

namespace RutaWave.App.Components;

/// <summary>The centred texts that the page states share.</summary>
internal static class PageMessages
{
    public static StackPanel Stack(string spacingKey = "Space8") => new()
    {
        Spacing = AppResources.Get<double>(spacingKey),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static TextBlock Text(string text, string styleKey, string brushKey, AutomationHeadingLevel level = AutomationHeadingLevel.None)
    {
        TextBlock block = new()
        {
            Text = text,
            Style = AppResources.Style(styleKey),
            Foreground = AppResources.Get<Brush>(brushKey),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(block, level);
        return block;
    }
}
