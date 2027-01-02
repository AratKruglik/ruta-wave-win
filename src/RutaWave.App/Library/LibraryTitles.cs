using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;

namespace RutaWave.App.Library;

/// <summary>The texts that Library and History share.</summary>
internal static class LibraryTitles
{
    public static TextBlock Page(string title)
    {
        TextBlock block = new()
        {
            Text = title,
            Style = AppResources.Style("ShelfTitleTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        AutomationProperties.SetHeadingLevel(block, AutomationHeadingLevel.Level1);
        return block;
    }

    /// <summary>What an empty section will list one day.</summary>
    public static TextBlock Hint(string text) => new()
    {
        Text = text,
        Style = AppResources.Style("BodyTextStyle"),
        Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
        Padding = AppResources.Get<Thickness>("InlineErrorPadding"),
        TextWrapping = TextWrapping.Wrap,
    };
}
