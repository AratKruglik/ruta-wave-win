using RutaWave.Music.Library;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.Presentation.Library;

public static class HistoryEntries
{
    /// <summary>By token where there is one: the same song played twice is two rows, and a refresh gives a play of its own another token.</summary>
    public static IReadOnlyList<string> SelectionKeys(IEnumerable<HistoryEntry> entries) =>
        TrackSelection.DistinctKeys(entries.Select(entry => entry.FeedbackToken ?? entry.Song.RowKey()));
}
