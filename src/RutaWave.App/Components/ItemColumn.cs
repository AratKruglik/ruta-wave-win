using RutaWave.Music.Catalog;

namespace RutaWave.App.Components;

/// <summary>Up to four rows of a shelf that scroll together.</summary>
internal sealed record ItemColumn(IReadOnlyList<MusicItem> Items);
