using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>
/// Grey blocks with the measures of the real cards and rows, so nothing moves when a page has loaded.
/// Nothing in them can be clicked, focused or read by Narrator.
/// </summary>
internal static class Skeleton
{
    private const double LineHeight = 12;
    private const double TitleBlockHeight = 24;
    private const double LyricsLineHeight = 18;

    /// <summary>The gap under a cover, a title and two lines of subtitle.</summary>
    public const double CardTextHeight = 62;

    public static FrameworkElement ShelfTitle() => Block(200, TitleBlockHeight);

    public static FrameworkElement PageTitle() => Quiet(Block(320, 40));

    /// <summary>A button, such as the country picker.</summary>
    public static FrameworkElement Pill() => Quiet(Block(160, Size("PillHeight")));

    /// <summary>A row of segments (see <see cref="SegmentedPicker"/>).</summary>
    public static FrameworkElement Segments() => Quiet(Block(420, Size("PillHeight")));

    public static FrameworkElement Chips(int count)
    {
        StackPanel chips = new() { Orientation = Orientation.Horizontal, Spacing = Size("Space8") };
        for (int i = 0; i < count; i++)
        {
            Border chip = Block(96, Size("ChipHeight"));
            chip.CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusChip");
            chips.Children.Add(chip);
        }

        return Quiet(chips);
    }

    public static FrameworkElement Card(bool isArtist = false)
    {
        HorizontalAlignment side = isArtist ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        StackPanel card = new() { Spacing = Size("Space8"), Tag = isArtist };
        card.Children.Add(new Border { Background = Fill() });
        card.Children.Add(Block(120, LineHeight, side));
        card.Children.Add(Block(80, LineHeight, side));
        ResizeCard(card, Size("CardSize"));
        return Quiet(card);
    }

    public static void ResizeCard(FrameworkElement card, double width)
    {
        card.Width = width;
        card.Height = width + CardTextHeight;
        Border cover = (Border)((StackPanel)card).Children[0];
        cover.Width = cover.Height = width;
        cover.CornerRadius = new CornerRadius(card.Tag is true ? width / 2 : Size("RadiusCard"));
    }

    public static FrameworkElement TrackRow(TrackRowDensity density)
    {
        bool isNumbered = density == TrackRowDensity.Numbered;
        double thumb = Size(isNumbered ? "RowThumbCompactSize" : "RowThumbSize");
        Grid row = Row(density switch
        {
            TrackRowDensity.Compact => "RowHeightCompact",
            TrackRowDensity.Detailed => "RowHeightDetailed",
            _ => "RowHeightNumbered",
        });
        if (isNumbered)
        {
            Add(row, GridLength.Auto, new Border { Width = Size("RankColumnWidth"), Child = Block(16, LineHeight) });
        }

        Add(row, GridLength.Auto, Cover(thumb, Size("RadiusThumb")));
        Add(row, new GridLength(1, GridUnitType.Star), Lines(160, 100));
        if (density == TrackRowDensity.Detailed)
        {
            Add(row, new GridLength(1, GridUnitType.Star), Block(120, LineHeight));
        }

        Add(row, GridLength.Auto, Block(28, LineHeight));
        return Quiet(row);
    }

    public static FrameworkElement ArtistRow(bool isRanked = false)
    {
        double thumb = Size("RowThumbSize");
        Grid row = Row(isRanked ? "RowHeightNumbered" : "RowHeightDetailed");
        if (isRanked)
        {
            Add(row, GridLength.Auto, new Border { Width = Size("RankColumnWidth"), Child = Block(16, LineHeight) });
        }

        Add(row, GridLength.Auto, Cover(thumb, thumb / 2));
        Add(row, new GridLength(1, GridUnitType.Star), Lines(140, 110));
        return Quiet(row);
    }

    public static FrameworkElement EpisodeRow()
    {
        double thumb = Size("RowThumbSize");
        Grid row = new() { Padding = AppResources.Get<Thickness>("EpisodeRowPadding"), ColumnSpacing = Size("Space12") };
        Add(row, GridLength.Auto, Cover(thumb, Size("RadiusThumb")));
        Add(row, new GridLength(1, GridUnitType.Star), Lines(220, 120, 320));
        Add(row, GridLength.Auto, Block(40, LineHeight));
        foreach (FrameworkElement child in row.Children.Cast<FrameworkElement>())
        {
            child.VerticalAlignment = VerticalAlignment.Top;
        }

        return Quiet(row);
    }

    public static FrameworkElement Lyrics()
    {
        StackPanel lines = new() { Spacing = Size("Space16"), VerticalAlignment = VerticalAlignment.Top };
        for (int i = 0; i < 6; i++)
        {
            lines.Children.Add(Block(i % 2 == 0 ? 230 : 180, LyricsLineHeight));
        }

        return Quiet(lines);
    }

    public static FrameworkElement Line(double width, HorizontalAlignment side = HorizontalAlignment.Left) => Block(width, LineHeight, side);

    private static Grid Row(string heightKey) => new()
    {
        Height = Size(heightKey),
        Padding = AppResources.Get<Thickness>("RowPadding"),
        ColumnSpacing = Size("Space12"),
    };

    private static StackPanel Lines(params double[] widths)
    {
        StackPanel lines = new() { Spacing = Size("Space8"), VerticalAlignment = VerticalAlignment.Center };
        foreach (double width in widths)
        {
            lines.Children.Add(Block(width, LineHeight));
        }

        return lines;
    }

    public static Border Cover(double side, double radius) => new()
    {
        Width = side,
        Height = side,
        Background = Fill(),
        CornerRadius = new CornerRadius(radius),
    };

    private static Border Block(double width, double height, HorizontalAlignment side = HorizontalAlignment.Left) => new()
    {
        Width = width,
        Height = height,
        Background = Fill(),
        CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusThumb"),
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static void Add(Grid row, GridLength width, FrameworkElement child)
    {
        Grid.SetColumn(child, row.ColumnDefinitions.Count);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        row.Children.Add(child);
    }

    private static FrameworkElement Quiet(FrameworkElement view)
    {
        view.IsHitTestVisible = false;
        AutomationProperties.SetAccessibilityView(view, AccessibilityView.Raw);
        return view;
    }

    private static Brush Fill() => AppResources.Get<Brush>("SurfaceFillBrush");

    private static double Size(string key) => AppResources.Get<double>(key);
}
