using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;

namespace RutaWave.App.Components;

/// <summary>The large tiles at the top of Explore: new releases, charts, moods and genres.</summary>
internal sealed partial class ExploreTiles : Grid
{
    public ExploreTiles(List<NavigationLink> links, Action<BrowseTarget> open, bool isPlaceholder = false)
    {
        ColumnSpacing = AppResources.Get<double>("Space16");
        foreach (NavigationLink link in links)
        {
            Button tile = new()
            {
                Content = MakeContent(link, isPlaceholder),
                Style = AppResources.Style("TileButtonStyle"),
                CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusTile"),
                MinHeight = AppResources.Get<double>("ExploreTileMinHeight"),
                AllowFocusOnInteraction = false,
            };
            if (isPlaceholder)
            {
                LinkTile.MakeQuiet(tile);
            }
            else
            {
                AutomationProperties.SetName(tile, link.Title);
                tile.Click += (_, _) => open(link.Target);
            }

            SetColumn(tile, ColumnDefinitions.Count);
            ColumnDefinitions.Add(new ColumnDefinition());
            Children.Add(tile);
        }
    }

    private static StackPanel MakeContent(NavigationLink link, bool isPlaceholder)
    {
        StackPanel content = new()
        {
            Spacing = AppResources.Get<double>("Space8"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (isPlaceholder)
        {
            content.Children.Add(Skeleton.Line(100));
            return content;
        }

        content.Children.Add(MakeIcon(link.Target.BrowseId));
        content.Children.Add(new TextBlock
        {
            Text = link.Title,
            Style = AppResources.Style("TitleTextStyle"),
            MaxLines = 2,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
        });
        return content;
    }

    private static FrameworkElement MakeIcon(string browseId)
    {
        double size = AppResources.Get<double>("IconSidebarSize");
        if (browseId == BrowseTarget.MoodsAndGenres.BrowseId)
        {
            return new FontIcon { Glyph = AppResources.Get<string>("IconEmoji2Glyph"), FontSize = size };
        }

        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = new IconSourceElement
            {
                IconSource = AppResources.Get<IconSource>(
                    browseId == BrowseTarget.Charts.BrowseId ? "IconAreaChartSource" : "IconNewReleasesSource"),
            },
        };
    }
}
