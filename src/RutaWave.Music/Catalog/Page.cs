using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record Page<TItem>(EquatableList<TItem> Items, string? Continuation);
