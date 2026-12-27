using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

public sealed record HistoryDay(
    string Title,
    EquatableList<HistoryEntry> Entries);
