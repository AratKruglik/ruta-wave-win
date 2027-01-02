using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.Components;

/// <summary>A quiet message in a panel of the player page, such as "No lyrics for this song".</summary>
internal sealed partial class PanelMessage : UserControl
{
    public PanelMessage(string text, string? message = null)
    {
        IsTabStop = false;
        StackPanel stack = PageMessages.Stack();
        stack.Children.Add(PageMessages.Text(text, "TitleTextStyle", "TextSecondaryBrush"));
        if (message is not null)
        {
            stack.Children.Add(PageMessages.Text(message, "BodyTextStyle", "TextTertiaryBrush"));
        }

        Content = stack;
    }
}
