using RutaWave.Music.Catalog;
using RutaWave.Music.Lyrics;

namespace RutaWave.Presentation.NowPlaying;

/// <param name="Lyrics"><see langword="null"/> is "Lyrics not available".</param>
/// <param name="TimedLyrics"><see langword="null"/> is "no timed lines". Guest only: the mobile request carries no credentials.</param>
public sealed record TrackTabsLoader(
    Func<string, CancellationToken, Task<Lyrics?>> Lyrics,
    Func<string, CancellationToken, Task<TimedLyrics?>> TimedLyrics,
    Func<string, CancellationToken, Task<BrowsePage>> Related)
{
    public static TrackTabsLoader Live(ILyricsRepository lyrics, ICatalogRepository catalog) => new(
        lyrics.LyricsAsync,
        lyrics.TimedLyricsAsync,
        (id, cancellationToken) => catalog.BrowseAsync(new BrowseTarget(id), cancellationToken));
}
