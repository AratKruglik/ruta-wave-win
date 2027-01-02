using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>Mood and genre buttons. With a "Show all" page of its own, a shelf shows only the first rows.</summary>
internal sealed partial class LinkChipGrid : UserControl
{
    private const double MinTileWidth = 180;

    private readonly List<NavigationLink> _links;
    private readonly int? _maxRows;
    private readonly double _spacing = AppResources.Get<double>("Space16");
    private readonly UniformGridLayout _layout;
    private readonly ItemsRepeater _repeater;
    private int _columns;

    public LinkChipGrid(List<NavigationLink> links, int? maxRows, Action<BrowseTarget> open, bool isPlaceholder = false)
    {
        _links = links;
        _maxRows = maxRows;
        IsTabStop = false;
        _layout = new UniformGridLayout
        {
            MinItemWidth = MinTileWidth,
            MinItemHeight = AppResources.Get<double>("MoodGenreTileHeight"),
            MinColumnSpacing = _spacing,
            MinRowSpacing = _spacing,
            ItemsStretch = UniformGridLayoutItemsStretch.Fill,
        };
        _repeater = new ItemsRepeater
        {
            Layout = _layout,
            ItemTemplate = new ItemViewFactory((data, pool) =>
            {
                LinkTile tile = pool.Take<LinkTile>();
                tile.Show((NavigationLink)data, open, isPlaceholder);
                return tile;
            }),
            TabFocusNavigation = KeyboardNavigationMode.Local,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
        };
        Content = _repeater;
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    private void Fit(double width)
    {
        int columns = ShelfGeometry.Fit(width, MinTileWidth, _spacing).Count;
        if (width > 0 && columns != _columns)
        {
            _columns = columns;
            _repeater.ItemsSource = new List<object>(_maxRows is { } rows ? _links.Take(rows * columns) : _links);
        }
    }
}
