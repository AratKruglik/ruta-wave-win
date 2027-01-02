using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.NowPlaying;

public sealed record QueueRef(EquatableList<ItemRef> Artists, ItemRef? Album);
