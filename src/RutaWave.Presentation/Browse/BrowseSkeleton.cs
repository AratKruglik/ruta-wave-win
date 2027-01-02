using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Browse;

/// <summary>The layout a page shows in grey while it loads.</summary>
public sealed record BrowseSkeleton(bool HasTitle, bool HasChips, bool HasCountry, IReadOnlyList<Shelf> Shelves)
{
    private static readonly Shelf Cards = Placeholders.Shelf(ShelfLayout.Cards);

    public static BrowseSkeleton Of(BrowseSource source) => source switch
    {
        BrowseSource.Home => new BrowseSkeleton(false, true, false, [Cards, Cards, Cards]),
        BrowseSource.Charts => Titled(Repeat(Placeholders.Shelf(ShelfLayout.Rows, 12, ranked: true))) with { HasCountry = true },
        BrowseSource.Target { Value.BrowseId: var id } => id switch
        {
            _ when id == BrowseTarget.Explore.BrowseId => new BrowseSkeleton(false, false, false,
                [Placeholders.Links([BrowseTarget.NewReleases, BrowseTarget.Charts, BrowseTarget.MoodsAndGenres]), Cards, Cards]),
            _ when id == BrowseTarget.MoodsAndGenres.BrowseId => Titled(Repeat(Placeholders.Links(
                Enumerable.Repeat(new BrowseTarget(BrowseRouting.MoodCategoryId, ""), 12), "Placeholder"))),
            BrowseRouting.MoodCategoryId => Titled(Repeat(Cards)),
            _ => Titled([Placeholders.Shelf(ShelfLayout.Grid, 12)]),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    private static BrowseSkeleton Titled(IReadOnlyList<Shelf> shelves) => new(true, false, false, shelves);

    private static Shelf[] Repeat(Shelf shelf) => [shelf, shelf];
}
