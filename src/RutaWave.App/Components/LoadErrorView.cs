using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>A page that could not load: what failed, why, and a button to try again.</summary>
internal sealed partial class LoadErrorView : UserControl
{
    private readonly IStrings _strings;
    private readonly TextBlock _reason;

    public LoadErrorView(string title, IStrings strings, bool isOnline, Action onRetry)
    {
        _strings = strings;
        IsTabStop = false;
        _reason = PageMessages.Text("", "BodyTextStyle", "TextSecondaryBrush");
        Button retry = new()
        {
            Content = strings.GetString(StringKeys.Retry),
            Style = AppResources.Style("ProminentPillButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        retry.Click += (_, _) => onRetry();

        StackPanel stack = PageMessages.Stack("Space12");
        stack.Children.Add(PageMessages.Text(title, "TitleTextStyle", "TextPrimaryBrush", AutomationHeadingLevel.Level1));
        stack.Children.Add(_reason);
        stack.Children.Add(retry);
        Content = stack;
        IsOnline = isOnline;
    }

    /// <summary>The reason follows the network while the message is shown.</summary>
    public bool IsOnline
    {
        set => _reason.Text = _strings.GetString(value ? StringKeys.CheckYourConnectionAndTryAgain : StringKeys.YoureOffline);
    }
}
