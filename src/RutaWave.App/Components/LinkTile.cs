using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;

namespace RutaWave.App.Components;

/// <summary>A mood or genre with its coloured edge.</summary>
internal sealed partial class LinkTile : UserControl
{
    private readonly Button _button;
    private readonly Border _stripe;
    private readonly TextBlock _title;
    private NavigationLink? _link;
    private Action<BrowseTarget>? _open;

    public LinkTile()
    {
        IsTabStop = false;
        _stripe = new Border { Width = AppResources.Get<double>("MoodGenreStripeWidth"), HorizontalAlignment = HorizontalAlignment.Left };
        _title = new TextBlock
        {
            Style = AppResources.Style("TitleTextStyle"),
            Margin = new Thickness(AppResources.Get<double>("Space16"), 0, AppResources.Get<double>("Space12"), 0),
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid content = new();
        content.Children.Add(_stripe);
        content.Children.Add(_title);
        _button = new Button { Content = content, Style = AppResources.Style("TileButtonStyle"), AllowFocusOnInteraction = false };
        _button.Click += (_, _) =>
        {
            if (_link is { } link)
            {
                _open?.Invoke(link.Target);
            }
        };
        Height = AppResources.Get<double>("MoodGenreTileHeight");
        Content = _button;
    }

    public void Show(NavigationLink link, Action<BrowseTarget> open, bool isPlaceholder)
    {
        _link = link;
        _open = open;
        _stripe.Background = link.StripeColor is { } argb && !isPlaceholder
            ? AppResources.ContentBrush(argb)
            : AppResources.Get<Brush>("StrokeSubtleBrush");
        _title.Text = isPlaceholder ? "" : link.Title;
        if (isPlaceholder)
        {
            MakeQuiet(_button);
        }
        else
        {
            AutomationProperties.SetName(_button, link.Title);
        }
    }

    /// <summary>For a tile that stands in for one still loading.</summary>
    public static void MakeQuiet(Button tile)
    {
        tile.IsHitTestVisible = false;
        tile.IsTabStop = false;
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);
    }
}
