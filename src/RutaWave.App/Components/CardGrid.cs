using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RutaWave.App.Library;
using RutaWave.App.Theme;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>Cards in as many columns as fit, stretched to fill the line.</summary>
internal sealed partial class CardGrid : UserControl
{
    private readonly UniformGridLayout _layout = new();
    private readonly ItemsRepeater _repeater;
    private readonly Action<UIElement, double> _resize;
    private double _cardWidth = AppResources.Get<double>("CardSize");

    public CardGrid(Func<object, ItemViewPool, UIElement> show, Action<UIElement, double> resize)
    {
        IsTabStop = false;
        _resize = resize;
        _layout.MinColumnSpacing = AppResources.Get<double>("Space16");
        _layout.MinRowSpacing = AppResources.Get<double>("Space24");
        _repeater = new ItemsRepeater
        {
            Layout = _layout,
            ItemTemplate = new ItemViewFactory((item, pool) =>
            {
                UIElement card = show(item, pool);
                resize(card, _cardWidth);
                return card;
            }),
            TabFocusNavigation = KeyboardNavigationMode.Local,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        Items = new RepeaterItems(_repeater) { IsShown = false };
        _repeater.SizeChanged += OnSizeChanged;
        Content = _repeater;
    }

    public RepeaterItems Items { get; }

    public static void ResizeCard(UIElement view, double width)
    {
        switch (view)
        {
            case MusicCard card:
                card.Resize(width);
                break;
            case NewPlaylistCard card:
                card.Resize(width);
                break;
            default:
                Skeleton.ResizeCard((FrameworkElement)view, width);
                break;
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double fitted = Math.Floor(ShelfGeometry.Fit(e.NewSize.Width, AppResources.Get<double>("CardSize"), _layout.MinColumnSpacing).ItemWidth);
        if (fitted == _cardWidth && Items.IsShown)
        {
            return;
        }

        _cardWidth = fitted;
        _layout.MinItemWidth = fitted;
        // Two lines of subtitle, so that a longer one later in the grid has room.
        _layout.MinItemHeight = fitted + Skeleton.CardTextHeight;
        for (int index = 0; index < Items.Count; index++)
        {
            if (_repeater.TryGetElement(index) is { } card)
            {
                _resize(card, fitted);
            }
        }

        if (!Items.IsShown)
        {
            Items.IsShown = true;
        }
    }
}
