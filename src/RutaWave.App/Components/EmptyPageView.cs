using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;

namespace RutaWave.App.Components;

/// <summary>A page that loaded and has nothing to show.</summary>
internal sealed partial class EmptyPageView : UserControl
{
    public EmptyPageView(string title, string? message = null)
    {
        IsTabStop = false;
        StackPanel stack = PageMessages.Stack();
        stack.Padding = AppResources.Get<Thickness>("EmptyPagePadding");
        stack.Children.Add(PageMessages.Text(title, "TitleTextStyle", "TextPrimaryBrush"));
        if (message is not null)
        {
            stack.Children.Add(PageMessages.Text(message, "BodyTextStyle", "TextSecondaryBrush"));
        }

        Content = stack;
    }
}
