using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;

namespace RutaWave.Presentation.Tests.Browse;

/// <summary>Answers of a browse loader, and a record of what was asked.</summary>
internal sealed class BrowseTestPages
{
    public List<BrowseSource> Sources { get; } = [];

    public List<string> Tokens { get; } = [];

    public static Shelf Shelf(string title) =>
        new(title, ShelfLayout.Cards, [new MusicItem.TrackItem(new Track(VideoId.Create(title), title))]);

    public static ChartsPage Page(string[] titles, string? next = null, params Chip[] chips) =>
        new(new BrowsePage(null, [.. chips], new Page<Shelf>([.. titles.Select(Shelf)], next)), [], null);

    public static Page<Shelf> More(string[] titles, string? next = null) => new([.. titles.Select(Shelf)], next);

    public BrowseLoader Loader(Func<BrowseSource, Task<ChartsPage>> page, Func<string, Task<Page<Shelf>>>? more = null) => new(
        (source, _) =>
        {
            Sources.Add(source);
            return page(source);
        },
        (token, _) =>
        {
            Tokens.Add(token);
            return more is null ? Task.FromResult(More([])) : more(token);
        });
}
