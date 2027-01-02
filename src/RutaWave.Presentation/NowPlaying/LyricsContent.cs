using RutaWave.Music.Lyrics;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>At least one of the two is there; the timed lines are shown when they are.</summary>
public sealed record LyricsContent(Lyrics? Plain, TimedLyrics? Timed);
