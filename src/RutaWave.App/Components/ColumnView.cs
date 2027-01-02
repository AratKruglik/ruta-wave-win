using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.Components;

/// <summary>One column of a rows carousel.</summary>
internal sealed partial class ColumnView : StackPanel
{
    private readonly ItemViewPool _pool = new();

    public void Show(ItemColumn column, Func<object, ItemViewPool, UIElement> showItem)
    {
        UIElement[] old = [.. Children];
        Children.Clear();
        foreach (UIElement row in old)
        {
            _pool.Return(row);
        }

        foreach (object item in column.Items)
        {
            Children.Add(showItem(item, _pool));
        }
    }

    public UIElement RowAt(int index) => Children[index];
}
