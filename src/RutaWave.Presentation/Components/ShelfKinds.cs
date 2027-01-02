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

    private static bool IsExploreTile(BrowseTarget target) =>
        target.BrowseId == BrowseTarget.NewReleases.BrowseId
        || target.BrowseId == BrowseTarget.Charts.BrowseId
        || target.BrowseId == BrowseTarget.MoodsAndGenres.BrowseId;
}
