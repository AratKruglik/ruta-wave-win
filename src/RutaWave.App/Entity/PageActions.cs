using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.App.Platform;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;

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
        button.Click += (_, _) => LinkClipboard.Copy(url, context.Toasts, strings);
        return button;
    }

    /// <param name="item">The album, playlist or artist of the page when the menu opens.</param>
    /// <param name="request">What the page adds to the menu.</param>
    public static Button MoreButton(PageContext context, Func<MusicItem?> item, Func<MenuRequest> request)
    {
        Button button = CircleButton("IconMoreGlyph", context.Items.Strings.GetString(StringKeys.MoreActions));
        button.Click += (_, _) =>
        {
            if (item() is { } shown)
            {
                context.Items.ShowMenu(button, shown, request());
            }
        };
        return button;
    }

    public static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
}
