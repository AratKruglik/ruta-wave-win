using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Components;

/// <summary>Items with no real content; the views draw grey blocks in their places while a page loads.</summary>
public static class Placeholders
{
    private static readonly Track Track = new(
        VideoId.TryCreate("placeholder", out VideoId id) ? id : throw new InvalidOperationException("The placeholder is a valid video id."),
        "Placeholder");

    private static readonly Track RankedTrack = Track with { Rank = new ChartRank(1, ChartTrend.Neutral) };

    private static readonly Album Album = new("placeholder", "Placeholder");

    public static Shelf Shelf(ShelfLayout layout, int count = 6, bool ranked = false)
    {
        MusicItem item = layout is ShelfLayout.Rows or ShelfLayout.List
            ? new MusicItem.TrackItem(ranked ? RankedTrack : Track)
            : new MusicItem.AlbumItem(Album);
        return new Shelf("Placeholder", layout, new EquatableList<MusicItem>(Enumerable.Repeat(item, count)));
    }

    public static Shelf Links(IEnumerable<BrowseTarget> targets, string? title = null) => new(
        title,
        ShelfLayout.Grid,
        new EquatableList<MusicItem>(targets.Select(target => new MusicItem.LinkItem(new NavigationLink("Placeholder", target)))));
}
