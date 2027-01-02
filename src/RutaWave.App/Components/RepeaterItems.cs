using System.Collections.ObjectModel;
using Microsoft.UI.Xaml.Controls;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>The items of a repeater. A new version of the list moves only what differs, so the rows around it keep their place.</summary>
internal sealed class RepeaterItems(ItemsRepeater repeater)
{
    /// <summary>A larger change, as when the filter is cleared, shows a new list instead of moving every row.</summary>
    private const int MaxChanges = 200;

    private ObservableCollection<object> _items = [];
    private bool _isShown = true;

    public int Count => _items.Count;

    public object this[int index] => _items[index];

    /// <summary>A grid waits for its width: until then the repeater has no items.</summary>
    public bool IsShown
    {
        get => _isShown;
        set
        {
            _isShown = value;
            repeater.ItemsSource = value ? _items : null;
        }
    }

    public int IndexOf(object item) => _items.IndexOf(item);

    /// <param name="isSameLook">Off when every row has to be drawn again.</param>
    public void Show(IReadOnlyList<object> wanted, bool isSameLook = true)
    {
        ListChange change = ListChange.Between(_items, wanted);
        if (!isSameLook || !_isShown || repeater.ItemsSource is null || change.Removed + change.Added > MaxChanges)
        {
            _items = [.. wanted];
            IsShown = _isShown;
            return;
        }

        _items.Apply(change, wanted);
    }

    public void Append(IEnumerable<object> items)
    {
        foreach (object item in items)
        {
            _items.Add(item);
        }
    }
}
