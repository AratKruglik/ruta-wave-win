using Microsoft.UI.Xaml;

namespace RutaWave.App.Components;

/// <summary>The rows and cards a list no longer shows, by type, ready to show other items.</summary>
internal sealed class ItemViewPool
{
    private readonly Dictionary<Type, Stack<UIElement>> _views = [];

    public T Take<T>()
        where T : UIElement, new() =>
        _views.TryGetValue(typeof(T), out Stack<UIElement>? views) && views.TryPop(out UIElement? view) ? (T)view : new T();

    public void Return(UIElement view)
    {
        if (!_views.TryGetValue(view.GetType(), out Stack<UIElement>? views))
        {
            _views[view.GetType()] = views = new Stack<UIElement>();
        }

        views.Push(view);
    }
}
