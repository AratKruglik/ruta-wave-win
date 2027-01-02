using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Library;

public abstract record HistoryState
{
    private HistoryState() { }

    public sealed record Loading : HistoryState;
    public sealed record Loaded(EquatableList<HistoryDay> Days) : HistoryState;
    public sealed record Empty : HistoryState;
    public sealed record Failed : HistoryState;
}
