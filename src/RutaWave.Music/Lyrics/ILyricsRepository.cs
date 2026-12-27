namespace RutaWave.Music.Lyrics;

public interface ILyricsRepository
{
    /// <summary><see langword="null"/> is "Lyrics not available".</summary>
    Task<Lyrics?> LyricsAsync(string browseId, CancellationToken cancellationToken = default);

    /// <summary><see langword="null"/> is "no timed lyrics": none exist, or the lines carry no times.</summary>
    Task<TimedLyrics?> TimedLyricsAsync(string browseId, CancellationToken cancellationToken = default);
}
