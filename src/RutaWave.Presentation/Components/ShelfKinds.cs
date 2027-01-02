using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Components;

public static class ShelfKinds
{
    /// <summary>Keyed on the targets, never on a localised title.</summary>
    public static ShelfKind Kind(this Shelf shelf)
    {
        ArgumentNullException.ThrowIfNull(shelf);
        List<NavigationLink> links = shelf.Links();
        if (links.Count == 0 || links.Count != shelf.Items.Count)
        {
            return ShelfKind.Items;
        }

        return links.All(link => IsExploreTile(link.Target)) ? ShelfKind.ExploreTiles : ShelfKind.LinkGrid;
    }

    public static List<NavigationLink> Links(this Shelf shelf)
    {
        ArgumentNullException.ThrowIfNull(shelf);
        return [.. shelf.Items.OfType<MusicItem.LinkItem>().Select(item => item.Value)];
    }

    /// <summary>A channel's latest-episodes "More" page (<c>UC…</c> with params) was never captured, so it is not offered.</summary>
    public static Shelf HidingUncapturedMore(this Shelf shelf)
    {
        ArgumentNullException.ThrowIfNull(shelf);
        return shelf.More is { Params: not null } more && more.BrowseId.StartsWith("UC", StringComparison.Ordinal)
            && shelf.Items.Count > 0 && shelf.Items.All(item => item is MusicItem.EpisodeItem)
                ? shelf with { More = null }
                : shelf;
    }

    private static bool IsExploreTile(BrowseTarget target) =>
        target.BrowseId == BrowseTarget.NewReleases.BrowseId
        || target.BrowseId == BrowseTarget.Charts.BrowseId
        || target.BrowseId == BrowseTarget.MoodsAndGenres.BrowseId;
}
