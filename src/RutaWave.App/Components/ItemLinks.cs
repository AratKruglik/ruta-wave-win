using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.App.Components;

/// <summary>
/// Names that open their page (artist, album, show), joined like a subtitle. A name without an id stays plain text,
/// and a click on it goes to the row or card behind.
/// </summary>
public sealed partial class ItemLinks : InlinePanel
{
    /// <summary>A space of Segoe UI, as a part of the font size.</summary>
    private const double SpaceWidth = 0.274;

    private EquatableList<ItemRef> _refs;
    private Action<BrowseTarget>? _open;

    /// <summary>The links match the line they sit in.</summary>
    public string TextStyleKey { get; set; } = "CaptionTextStyle";

    public string TextBrushKey { get; set; } = "TextSecondaryBrush";

    internal void Show(EquatableList<ItemRef> refs, string separator, Action<BrowseTarget> open)
    {
        _open = open;
        if (_refs == refs && Children.Count > 0)
        {
            return;
        }

        _refs = refs;
        Children.Clear();
        foreach (ItemRef part in refs)
        {
            if (Children.Count > 0)
            {
                TextBlock between = MakeText(separator.TrimEnd());
                // A text block leaves a space at its end, no-break ones included, out of its width.
                between.Margin = new Thickness(0, 0, (separator.Length - separator.TrimEnd().Length) * SpaceWidth * between.FontSize, 0);
                AutomationProperties.SetAccessibilityView(between, AccessibilityView.Raw);
                Children.Add(between);
            }

            Children.Add(part.BrowseId is { } browseId ? MakeLink(part.Name, browseId) : MakeText(part.Name));
        }
    }

    private Button MakeLink(string name, string browseId)
    {
        Button link = new()
        {
            Content = MakeText(name),
            Style = AppResources.Style("LinkButtonStyle"),
            // The underline takes it.
            Foreground = AppResources.Get<Brush>(TextBrushKey),
            AllowFocusOnInteraction = false,
        };
        AutomationProperties.SetName(link, name);
        link.Click += (_, _) => _open?.Invoke(new BrowseTarget(browseId));
        return link;
    }

    private TextBlock MakeText(string text) => new()
    {
        Text = text,
        Style = AppResources.Style(TextStyleKey),
        Foreground = AppResources.Get<Brush>(TextBrushKey),
        TextTrimming = TextTrimming.CharacterEllipsis,
        IsHitTestVisible = false,
    };
}
