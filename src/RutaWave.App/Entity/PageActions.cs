using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;
using Windows.ApplicationModel.DataTransfer;

namespace RutaWave.App.Entity;

/// <summary>The round buttons of both headers.</summary>
internal static class PageActions
{
    public static FontIcon Glyph(string key) => new() { Glyph = AppResources.Get<string>(key), FontSize = AppResources.Get<double>("IconRowSize") };

    public static Button CircleButton(string glyphKey, string label)
    {
        Button button = new() { Content = Glyph(glyphKey), Style = AppResources.Style("CircleIconButtonStyle"), AllowFocusOnInteraction = false };
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
        return button;
    }

    public static Button CopyLinkButton(Uri url, PageContext context)
    {
        IStrings strings = context.Items.Strings;
        Button button = CircleButton("IconLinkGlyph", strings.GetString(StringKeys.CopyLink));
        button.Click += (_, _) =>
        {
            DataPackage data = new();
            data.SetText(url.AbsoluteUri);
            Clipboard.SetContent(data);
            context.Toasts.Show(strings.GetString(StringKeys.LinkCopied));
        };
        return button;
    }

    /// <param name="fill">Adds the items each time the menu opens.</param>
    public static Button MoreButton(PageContext context, Action<MenuFlyout> fill)
    {
        Button button = CircleButton("IconMoreGlyph", context.Items.Strings.GetString(StringKeys.MoreActions));
        button.Click += (_, _) =>
        {
            MenuFlyout menu = new();
            fill(menu);
            menu.ShowAt(button);
        };
        return button;
    }

    public static void AddItem(this MenuFlyout menu, string title, Action onClick, bool isEnabled = true)
    {
        MenuFlyoutItem item = new() { Text = title, IsEnabled = isEnabled };
        item.Click += (_, _) => onClick();
        menu.Items.Add(item);
    }

    public static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
}
