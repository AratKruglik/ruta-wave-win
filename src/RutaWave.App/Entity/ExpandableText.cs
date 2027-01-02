using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Entity;

/// <summary>Three lines of a description, and a button that shows the rest.</summary>
internal sealed partial class ExpandableText : StackPanel
{
    private const int CollapsedLines = 3;

    /// <summary>shortcut: the button shows for any text past this, whether or not the line limit truncates it.</summary>
    private const int CollapsedLength = 150;

    public ExpandableText(string text, IStrings strings)
    {
        Spacing = AppResources.Get<double>("Space4");
        TextBlock body = new()
        {
            Text = text,
            Style = AppResources.Style("BodyTextStyle"),
            Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
            MaxLines = CollapsedLines,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
        };
        Children.Add(body);
        if (text.Length <= CollapsedLength)
        {
            return;
        }

        Button toggle = new()
        {
            Content = strings.GetString(StringKeys.More),
            Style = AppResources.Style("LinkButtonStyle"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        };
        toggle.Click += (_, _) =>
        {
            bool expands = body.MaxLines == CollapsedLines;
            body.MaxLines = expands ? 0 : CollapsedLines;
            toggle.Content = strings.GetString(expands ? StringKeys.Less : StringKeys.More);
        };
        Children.Add(toggle);
    }
}
