using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.NowPlaying;

public sealed record QueueInfo(string? PlayingFrom, string? PlaylistId, EquatableList<QueueChip> Chips);
