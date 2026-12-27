using RutaWave.Music.Catalog;

namespace RutaWave.Music.Library;

public sealed record HistoryEntry(
    Track Song,
    string? FeedbackToken);
