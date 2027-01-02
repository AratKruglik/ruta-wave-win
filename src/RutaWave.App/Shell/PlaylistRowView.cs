using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Presentation.Shell;

namespace RutaWave.App.Shell;

/// <summary>A playlist in the sidebar: a small cover, the title in up to two lines and the owner.</summary>
public sealed partial class PlaylistRowView : UserControl
{
    private readonly ArtworkImage _cover = new();
    private readonly TextBlock _title;
    private readonly TextBlock _subtitle;
    private readonly FontIcon _pin;

    public PlaylistRowView()
    {
        IsTabStop = false;
        double gap = AppResources.Get<double>("Space8");
        double side = AppResources.Get<double>("SidebarThumbSize");
        _title = new TextBlock
        {
            Style = AppResources.Style("TitleTextStyle"),
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
        };
        _subtitle = new TextBlock
        {
            Style = AppResources.Style("CaptionTextStyle"),
            Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _pin = new FontIcon
        {
            Glyph = AppResources.Get<string>("IconPinGlyph"),
            FontSize = AppResources.Get<double>("IconPinSize"),
            Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
        };

        Grid line = new() { ColumnSpacing = AppResources.Get<double>("Space4") };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_subtitle, 1);
        line.Children.Add(_pin);
        line.Children.Add(_subtitle);
        StackPanel texts = new() { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(_title);
        texts.Children.Add(line);

        Grid row = new() { ColumnSpacing = gap, Padding = new Thickness(0, gap / 2, 0, gap / 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(texts, 1);
        _cover.Width = _cover.Height = side;
        row.Children.Add(_cover);
        row.Children.Add(texts);
        // The list row around it carries the name.
        AutomationProperties.SetAccessibilityView(row, AccessibilityView.Raw);
        Content = row;
    }

    internal static FrameworkElement Placeholder()
    {
        double gap = AppResources.Get<double>("Space8");
        StackPanel lines = new() { Spacing = gap, Height = AppResources.Get<double>("RowHeightNumbered"), IsHitTestVisible = false };
        lines.Children.Add(new Border { Height = gap / 2 });
        lines.Children.Add(Skeleton.Line(120));
        lines.Children.Add(Skeleton.Line(64));
        AutomationProperties.SetAccessibilityView(lines, AccessibilityView.Raw);
        return lines;
    }

    internal void Show(SidebarPlaylistRow row)
    {
        bool showsPicture = row.CoverUrl is not null || row.IsLikedMusic;
        double side = AppResources.Get<double>("SidebarThumbSize");
        // A row without a cover leaves the place empty.
        _cover.Opacity = showsPicture ? 1 : 0;
        _cover.Visibility = showsPicture || row.HasCoverSlot ? Visibility.Visible : Visibility.Collapsed;
        _cover.Show(
            row.CoverUrl, side, side, AppResources.Get<double>("RadiusThumb"),
            placeholderKey: row.IsLikedMusic ? "IconHeartFillPathData" : "IconMusicNotePathData");
        _title.Text = row.Title;
        _subtitle.Text = row.Subtitle ?? "";
        _subtitle.Visibility = row.Subtitle is null ? Visibility.Collapsed : Visibility.Visible;
        _pin.Visibility = row.IsLikedMusic ? Visibility.Visible : Visibility.Collapsed;
    }
}
