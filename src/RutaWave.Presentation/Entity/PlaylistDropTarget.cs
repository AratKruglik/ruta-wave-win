namespace RutaWave.Presentation.Entity;

/// <summary>Where rows dropped on the user's own playlist go, and where the insertion line shows.</summary>
public abstract record PlaylistDropTarget
{
    private PlaylistDropTarget() { }

    public sealed record Before(string Key) : PlaylistDropTarget;

    public sealed record After(string Key) : PlaylistDropTarget;

    /// <summary>The zone below the last row.</summary>
    public sealed record ListEnd : PlaylistDropTarget;

    /// <summary>The top half of a row is before it, the bottom half after.</summary>
    /// <param name="key">The row under the pointer.</param>
    /// <param name="y">The pointer inside the row.</param>
    /// <param name="rowHeight">The height of the row.</param>
    /// <param name="canDropAfter">False for the last loaded row while the playlist has more: the next row is not known.</param>
    /// <returns><see langword="null"/> where nothing can be dropped.</returns>
    public static PlaylistDropTarget? Resolve(string key, double y, double rowHeight, bool canDropAfter) =>
        y < rowHeight / 2 ? new Before(key)
        : canDropAfter ? new After(key)
        : null;

    /// <summary>The row that the moved rows go before; <see langword="null"/> for the end of the playlist.</summary>
    public string? RowBelow(IReadOnlyList<string> order)
    {
        switch (this)
        {
            case Before { Key: var key }:
                return key;
            case After { Key: var key }:
                return order.SkipWhile(row => row != key).Skip(1).FirstOrDefault();
            default:
                return null;
        }
    }

    /// <summary>A keyboard step as a move of one row: the neighbour jumps over the selected block.</summary>
    /// <param name="step">From <c>TrackSelection.BlockMove</c>.</param>
    /// <param name="order">The keys of the rows.</param>
    public static (string Row, string? Before) NeighbourMove((int From, int To) step, IReadOnlyList<string> order)
    {
        ArgumentNullException.ThrowIfNull(order);
        (int from, int to) = step;
        int before = from < to ? to + 1 : to;
        return (order[from], before < order.Count ? order[before] : null);
    }
}
