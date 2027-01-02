using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Search;

namespace RutaWave.App.Search;

/// <summary>The list under the search field. Nothing in it takes the focus, which stays in the field.</summary>
internal sealed partial class SearchDropdown : UserControl
{
    private readonly Action<SearchFieldRow> _onSelect;
    private readonly Action<SearchHistoryEntry> _onRemove;
    private readonly string _removeLabel;
    private readonly StackPanel _panel;
    private readonly List<Button> _rows = [];

    public SearchDropdown(Action<SearchFieldRow> onSelect, Action<SearchHistoryEntry> onRemove, IStrings strings)
    {
        _onSelect = onSelect;
        _onRemove = onRemove;
        _removeLabel = strings.GetString(StringKeys.RemoveFromRecentSearches);
        IsTabStop = false;
        AllowFocusOnInteraction = false;

        _panel = new StackPanel { Padding = AppResources.Get<Thickness>("DropdownPadding") };
        CornerRadius corners = AppResources.Get<CornerRadius>("CornerRadiusDropdown");
        Border shadow = new();
        Grid root = new();
        root.Children.Add(shadow);
        root.Children.Add(new Border
        {
            Background = AppResources.Get<Brush>("ThemeBaseBrush"),
            CornerRadius = corners,
            Child = new Border
            {
                Background = AppResources.Get<Brush>("SurfaceRaisedBrush"),
                BorderBrush = AppResources.Get<Brush>("ButtonOutlineBrush"),
                BorderThickness = AppResources.Get<Thickness>("ButtonOutlineThickness"),
                CornerRadius = corners,
                Child = _panel,
            },
        });
        Content = root;
        CastShadow(shadow);
    }

    public static string NameOf(SearchFieldRow row) => row switch
    {
        SearchFieldRow.History { Entry.Query: var query } => query,
        SearchFieldRow.Query { Text: var query } => query,
        SearchFieldRow.Item { Value: var item } => item.CardSubtitle() is { } subtitle ? $"{item.CardTitle()}, {subtitle}" : item.CardTitle(),
        _ => "",
    };

    /// <param name="rows">What to list.</param>
    /// <param name="typed">The start of a suggestion that matches it is bright, the rest is dimmed.</param>
    public void Show(IReadOnlyList<SearchFieldRow> rows, string typed)
    {
        _rows.Clear();
        _panel.Children.Clear();
        for (int index = 0; index < rows.Count; index++)
        {
            SearchFieldRow row = rows[index];
            if (row is SearchFieldRow.Item && index > 0 && rows[index - 1] is not SearchFieldRow.Item)
            {
                _panel.Children.Add(new Border
                {
                    BorderBrush = AppResources.Get<Brush>("StrokeSubtleBrush"),
                    BorderThickness = AppResources.Get<Thickness>("DividerThickness"),
                    Margin = AppResources.Get<Thickness>("DropdownDividerMargin"),
                });
            }

            _panel.Children.Add(MakeRow(row, typed));
        }
    }

    public void Highlight(int? highlighted)
    {
        for (int index = 0; index < _rows.Count; index++)
        {
            _rows[index].Background = AppResources.Get<Brush>(index == highlighted ? "SurfaceFillBrush" : "TransparentBrush");
        }
    }

    private static void CastShadow(Border host)
    {
        Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
        DropShadow shadow = compositor.CreateDropShadow();
        shadow.BlurRadius = (float)AppResources.Get<double>("DropdownShadowRadius");
        shadow.Offset = new Vector3(0, (float)AppResources.Get<double>("DropdownShadowOffsetY"), 0);
        shadow.Color = AppResources.Get<SolidColorBrush>("ShadowBrush").Color;
        SpriteVisual visual = compositor.CreateSpriteVisual();
        visual.Shadow = shadow;
        ElementCompositionPreview.SetElementChildVisual(host, visual);
        host.SizeChanged += (_, e) => visual.Size = e.NewSize.ToVector2();
    }

    private UIElement MakeRow(SearchFieldRow row, string typed)
    {
        Button button = new()
        {
            Content = row switch
            {
                SearchFieldRow.History { Entry.Query: var query } => MakeTextRow(AppResources.PathIcon("IconHistoryPathData"), MakeText(query)),
                SearchFieldRow.Query { Text: var query } => MakeTextRow(
                    new FontIcon { Glyph = AppResources.Get<string>("IconSearchGlyph"), FontSize = AppResources.Get<double>("IconRowSize") },
                    MakeQuery(query, typed)),
                SearchFieldRow.Item { Value: var item } => MakeEntity(item),
                _ => null,
            },
            Style = AppResources.Style("RowButtonStyle"),
            Height = AppResources.Get<double>(row is SearchFieldRow.Item ? "SearchEntityRowHeight" : "SearchRowHeight"),
            Padding = AppResources.Get<Thickness>("DropdownRowPadding"),
            CornerRadius = default,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsTabStop = false,
            AllowFocusOnInteraction = false,
        };
        AutomationProperties.SetName(button, NameOf(row));
        button.Click += (_, _) => _onSelect(row);
        _rows.Add(button);
        if (row is not SearchFieldRow.History { Entry: var entry })
        {
            return button;
        }

        Thickness padding = button.Padding;
        padding.Right += AppResources.Get<double>("HitTargetMinSize");
        button.Padding = padding;
        Button remove = new()
        {
            Content = new FontIcon
            {
                Glyph = AppResources.Get<string>("IconDeleteGlyph"),
                FontSize = AppResources.Get<double>("IconRowSize"),
                Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
            },
            Style = AppResources.Style("IconButtonCircleStyle"),
            Margin = AppResources.Get<Thickness>("RowActionsMargin"),
            HorizontalAlignment = HorizontalAlignment.Right,
            IsTabStop = false,
            AllowFocusOnInteraction = false,
        };
        AutomationProperties.SetName(remove, _removeLabel);
        ToolTipService.SetToolTip(remove, _removeLabel);
        remove.Click += (_, _) => _onRemove(entry);
        Grid history = new();
        history.Children.Add(button);
        history.Children.Add(remove);
        return history;
    }

    private static Grid MakeTextRow(IconElement icon, TextBlock text)
    {
        icon.Foreground = AppResources.Get<Brush>("TextTertiaryBrush");
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return MakeColumns(icon, text);
    }

    private static TextBlock MakeText(string text, string styleKey = "BodyTextStyle", string brushKey = "TextPrimaryBrush") => new()
    {
        Text = text,
        Style = AppResources.Style(styleKey),
        Foreground = AppResources.Get<Brush>(brushKey),
        MaxLines = 1,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static TextBlock MakeQuery(string query, string typed)
    {
        if (typed.Length == 0 || !query.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
        {
            return MakeText(query);
        }

        TextBlock text = MakeText("");
        text.Inlines.Add(new Run { Text = query[..typed.Length] });
        text.Inlines.Add(new Run { Text = query[typed.Length..], Foreground = AppResources.Get<Brush>("TextSecondaryBrush") });
        return text;
    }

    private static Grid MakeEntity(MusicItem item)
    {
        ArtworkImage artwork = new();
        double size = AppResources.Get<double>("ArtworkSize");
        artwork.Show(item.ThumbnailUrl(), size, size, AppResources.Get<double>("RadiusThumb"), isCircle: item is MusicItem.ArtistItem);
        StackPanel texts = new() { Spacing = 2 };
        texts.Children.Add(MakeText(item.CardTitle(), "TitleTextStyle"));
        if (item.CardSubtitle() is { } subtitle)
        {
            texts.Children.Add(MakeText(subtitle, "CaptionTextStyle", "TextSecondaryBrush"));
        }

        return MakeColumns(artwork, texts);
    }

    private static Grid MakeColumns(FrameworkElement leading, FrameworkElement text)
    {
        Grid row = new() { ColumnSpacing = AppResources.Get<double>("Space12") };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        leading.VerticalAlignment = text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);
        row.Children.Add(leading);
        row.Children.Add(text);
        return row;
    }
}
