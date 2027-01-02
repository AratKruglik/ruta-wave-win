using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.AppSettings;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>Says once that rows can be selected and dragged; closing it is remembered.</summary>
internal sealed partial class SelectionTip : UserControl
{
    private readonly Preferences _preferences;

    public SelectionTip(Preferences preferences, IStrings strings)
    {
        _preferences = preferences;
        IsTabStop = false;
        Visibility = Visibility.Collapsed;
        Grid line = new() { ColumnSpacing = AppResources.Get<double>("Space12") };
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(new TextBlock
        {
            Text = strings.GetString(StringKeys.SelectSeveralTracksWithCommandOrShiftAndDragThemOntoAPlaylist),
            Style = AppResources.Style("BodyTextStyle"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        });
        Button close = new()
        {
            Content = new FontIcon { Glyph = AppResources.Get<string>("IconCancelGlyph"), FontSize = AppResources.Get<double>("IconRowSize") },
            Style = AppResources.Style("TitleBarIconButtonStyle"),
        };
        string label = strings.GetString(StringKeys.Close);
        AutomationProperties.SetName(close, label);
        ToolTipService.SetToolTip(close, label);
        close.Click += (_, _) =>
        {
            _preferences.SelectionTipDismissed = true;
            Visibility = Visibility.Collapsed;
        };
        Grid.SetColumn(close, 1);
        line.Children.Add(close);
        Content = new Border
        {
            Child = line,
            Padding = AppResources.Get<Thickness>("SelectionTipPadding"),
            CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusTile"),
            Background = AppResources.Get<Brush>("SurfaceFillBrush"),
        };
    }

    /// <param name="hasRows">The list has something to select.</param>
    public void Show(bool hasRows) =>
        Visibility = hasRows && !_preferences.SelectionTipDismissed ? Visibility.Visible : Visibility.Collapsed;
}
