using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;

namespace RutaWave.App.Shell;

/// <summary>
/// A centred title and message, with a button when there is something to do. Stands in for the pages of later rows
/// (macOS <c>PlaceholderScreen</c>) and for the account-only sections of a guest (macOS <c>LibraryGuestView</c>).
/// </summary>
internal sealed partial class MessagePage : RoutePage
{
    private readonly ScrollViewer _scroller;

    public MessagePage(string title, string message, string? buttonText = null, Action? onClick = null)
    {
        TextBlock heading = new()
        {
            Text = title,
            Style = AppResources.Style("ShelfTitleTextStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);

        StackPanel stack = new()
        {
            Spacing = AppResources.Get<double>(buttonText is null ? "Space8" : "Space12"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stack.Children.Add(heading);
        stack.Children.Add(new TextBlock
        {
            Text = message,
            Style = AppResources.Style("BodyTextStyle"),
            Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });
        if (buttonText is not null)
        {
            Button button = new()
            {
                Content = buttonText,
                Style = AppResources.Style("PillButtonStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            button.Click += (_, _) => onClick?.Invoke();
            stack.Children.Add(button);
        }

        _scroller = new ScrollViewer { Content = stack, VerticalContentAlignment = VerticalAlignment.Center };
        Content = _scroller;
    }

    public override void ApplyLayout(PageLayout layout)
    {
        double side = AppResources.Get<double>("Space24");
        _scroller.Padding = new Thickness(side, layout.TopClearance, side, layout.BottomClearance);
    }

    public override void ScrollToTop() => _ = _scroller.ChangeView(null, 0, null);
}
