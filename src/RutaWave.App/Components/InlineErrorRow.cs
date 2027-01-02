using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>Stands where the next part of a list should be.</summary>
internal sealed partial class InlineErrorRow : UserControl
{
    public InlineErrorRow(IStrings strings, Action onRetry)
    {
        IsTabStop = false;
        Button retry = new()
        {
            Content = strings.GetString(StringKeys.Retry),
            Style = AppResources.Style("LinkButtonStyle"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        };
        retry.Click += (_, _) => onRetry();
        StackPanel row = PageMessages.Stack("Space12");
        row.Orientation = Orientation.Horizontal;
        row.Padding = AppResources.Get<Thickness>("InlineErrorPadding");
        row.Children.Add(PageMessages.Text(strings.GetString(StringKeys.CouldntLoadMore), "BodyTextStyle", "TextSecondaryBrush"));
        row.Children.Add(retry);
        Content = row;
    }
}
