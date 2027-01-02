using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.Components;

/// <summary>Builds the elements of an <see cref="ItemsRepeater"/> in code and reuses the ones scrolled away.</summary>
internal sealed partial class ItemViewFactory(Func<object, ItemViewPool, UIElement> show) : IElementFactory
{
    private readonly ItemViewPool _pool = new();

    public UIElement GetElement(ElementFactoryGetArgs args) => show(args.Data, _pool);

    public void RecycleElement(ElementFactoryRecycleArgs args) => _pool.Return(args.Element);
}
