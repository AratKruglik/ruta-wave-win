using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using Windows.Foundation;

namespace RutaWave.App.Components;

/// <summary>Turns the lines of <see cref="ItemMenuBuilder"/> into a menu. No screen builds a menu of an item itself.</summary>
internal static class ItemMenuFlyout
{
    public static MenuFlyout Make(IReadOnlyList<ItemMenuEntry> entries, IStrings strings, Action<ItemMenuEntry> perform)
    {
        MenuFlyout menu = new();
        foreach (ItemMenuEntry entry in entries)
        {
            if (entry.StartsGroup && menu.Items.Count > 0)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
            }

            menu.Items.Add(MakeItem(entry, strings, perform));
        }

        return menu;
    }

    public static void Show(MenuFlyout menu, FrameworkElement anchor, MenuRequest request)
    {
        if (menu.Items.Count > 0)
        {
            menu.ShowAt(anchor, OptionsOf(request.Position, request.Placement));
        }
    }

    public static FlyoutShowOptions OptionsOf(Point? position, FlyoutPlacementMode placement)
    {
        FlyoutShowOptions options = new() { Placement = placement };
        if (position is { } point)
        {
            options.Position = point;
        }

        return options;
    }

    /// <summary>A right click, the menu key, Shift+F10 or a long press on the element.</summary>
    /// <param name="show">Gets the position inside the element; none for the keyboard.</param>
    public static void OnContextRequested(FrameworkElement element, Action<Point?> show) =>
        element.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            show(e.TryGetPosition(element, out Point position) ? position : null);
        };

    private static MenuFlyoutItemBase MakeItem(ItemMenuEntry entry, IStrings strings, Action<ItemMenuEntry> perform)
    {
        string text = strings.GetString(entry.TextKey);
        if (entry.Submenu.Count > 0)
        {
            MenuFlyoutSubItem submenu = new() { Text = text, Icon = IconOf(entry) };
            foreach (ItemMenuEntry part in entry.Submenu)
            {
                MenuFlyoutItem line = new() { Text = part.Target?.Name ?? "" };
                line.Click += (_, _) => perform(part);
                submenu.Items.Add(line);
            }

            return submenu;
        }

        MenuFlyoutItem item = entry.IsChecked is { } isChecked ? new ToggleMenuFlyoutItem { IsChecked = isChecked } : new MenuFlyoutItem();
        item.Text = text;
        item.IsEnabled = entry.IsEnabled;
        if (entry.ValueKey is { } value)
        {
            item.KeyboardAcceleratorTextOverride = strings.GetString(value);
        }

        if (entry.IsChecked is null)
        {
            item.Icon = IconOf(entry);
        }

        if (entry.IsDestructive)
        {
            item.Foreground = AppResources.Get<Brush>("BrandRedBrush");
        }

        item.Click += (_, _) => perform(entry);
        return item;
    }

    private static IconElement? IconOf(ItemMenuEntry entry) => entry.IconKey switch
    {
        null => null,
        { } key when key.EndsWith("PathData", StringComparison.Ordinal) => AppResources.PathIcon(key),
        { } key => new FontIcon { Glyph = AppResources.Get<string>(key) },
    };
}
