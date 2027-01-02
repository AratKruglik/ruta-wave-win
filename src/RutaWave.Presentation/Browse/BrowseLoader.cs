using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Browse;

/// <param name="Page">The first part of a page.</param>
/// <param name="More">The part behind a continuation token.</param>
public sealed record BrowseLoader(
    Func<BrowseSource, CancellationToken, Task<ChartsPage>> Page,
    Func<string, CancellationToken, Task<Page<Shelf>>> More)
{
    public static BrowseLoader Live(ICatalogRepository catalog) => new(
        async (source, cancellationToken) => source switch
        {
            BrowseSource.Home home => new ChartsPage(await catalog.HomeAsync(home.ChipParams, cancellationToken), [], null),
            BrowseSource.Target target => new ChartsPage(await catalog.BrowseAsync(target.Value, cancellationToken), [], null),
            BrowseSource.Charts charts => await catalog.ChartsAsync(charts.Country, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(source)),
        },
        catalog.BrowseContinuationAsync);
}
