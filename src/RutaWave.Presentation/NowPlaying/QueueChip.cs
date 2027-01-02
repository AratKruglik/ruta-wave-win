using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.NowPlaying;

public sealed record QueueChip(string Title, WatchTarget Target, bool IsSelected);
