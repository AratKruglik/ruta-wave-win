using RutaWave.Presentation.NowPlaying;

namespace RutaWave.Presentation.Components;

/// <summary>What a press on a track row does.</summary>
public enum RowClick
{
    SelectOnly,
    Toggle,
    Extend,
    Play,
    Ignore,
}

public static class RowClicks
{
    /// <summary>Keyboard and Narrator activations play; a mouse press selects until it is the second of a double click.</summary>
    public static RowClick Decide(bool isCtrl, bool isShift, bool isMouse, int clickCount) =>
        isShift ? RowClick.Extend
        : isCtrl ? RowClick.Toggle
        : !isMouse || clickCount == 2 ? RowClick.Play
        : clickCount < 2 ? RowClick.SelectOnly
        : RowClick.Ignore;
}

/// <summary>A multi-selection keyed by row, not index, so paging and removals never shift it onto other rows.</summary>
public sealed class TrackSelection
{
    private HashSet<string> _keys = [];

    public IReadOnlyCollection<string> Keys => _keys;

    public string? Anchor { get; private set; }

    /// <summary>The moving end of the keyboard range; the anchor is the fixed end.</summary>
    public string? Cursor { get; private set; }

    /// <summary>The cursor while its row is still selected: what Enter acts on.</summary>
    public string? ActiveCursor => Cursor is not null && _keys.Contains(Cursor) ? Cursor : null;

    public bool IsEmpty => _keys.Count == 0;

    public int Count => _keys.Count;

    public bool Contains(string key) => _keys.Contains(key);

    public void SelectOnly(string key)
    {
        _keys = [key];
        Anchor = Cursor = key;
    }

    public void Toggle(string key)
    {
        if (!_keys.Remove(key))
        {
            _ = _keys.Add(key);
        }

        Anchor = Cursor = key;
    }

    /// <summary>Selects the rows between the anchor and <paramref name="key"/>, both ends included. Without an anchor it selects the row alone.</summary>
    public void ExtendTo(string key, IReadOnlyList<string> order)
    {
        int from = Anchor is null ? -1 : IndexOf(order, Anchor);
        int to = IndexOf(order, key);
        if (from < 0 || to < 0)
        {
            SelectOnly(key);
            return;
        }

        _keys = [.. order.Skip(Math.Min(from, to)).Take(Math.Abs(from - to) + 1)];
        Cursor = key;
    }

    /// <summary>
    /// Steps the cursor one row, without a wrap: a plain step selects only the new row, Shift extends from the anchor.
    /// Without a cursor in <paramref name="order"/> it lands on the first row (down) or the last (up).
    /// </summary>
    /// <returns>The new cursor; <see langword="null"/> for an empty list.</returns>
    public string? Move(bool isUp, bool isExtending, IReadOnlyList<string> order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.Count == 0)
        {
            return null;
        }

        int index = Cursor is null ? -1 : IndexOf(order, Cursor);
        string next = index < 0 ? order[isUp ? ^1 : 0] : order[Math.Clamp(index + (isUp ? -1 : 1), 0, order.Count - 1)];
        if (isExtending && index >= 0)
        {
            ExtendTo(next, order);
        }
        else
        {
            SelectOnly(next);
        }

        return next;
    }

    public void SelectAll(IReadOnlyList<string> order)
    {
        ArgumentNullException.ThrowIfNull(order);
        _keys = [.. order];
        Anchor = order.Count > 0 ? order[0] : null;
        Cursor = order.Count > 0 ? order[^1] : null;
    }

    public void Clear()
    {
        _keys = [];
        Anchor = Cursor = null;
    }

    /// <summary>Drops the keys that are no longer in the list after a removal or a reload.</summary>
    public void Retain(IReadOnlyList<string> validKeys)
    {
        HashSet<string> valid = [.. validKeys];
        _keys.IntersectWith(valid);
        Anchor = Anchor is not null && valid.Contains(Anchor) ? Anchor : null;
        Cursor = Cursor is not null && valid.Contains(Cursor) ? Cursor : null;
    }

    /// <summary>
    /// The one neighbour move that shifts the selected block a step up or down: <c>From</c> is the row jumping over the block
    /// and <c>To</c> is where it lands. <see langword="null"/> at an edge, or when the selection is not one contiguous block.
    /// </summary>
    public (int From, int To)? BlockMove(IReadOnlyList<string> order, bool isUp)
    {
        ArgumentNullException.ThrowIfNull(order);
        int[] indexes = [.. Enumerable.Range(0, order.Count).Where(i => _keys.Contains(order[i]))];
        if (indexes.Length == 0 || indexes.Length != _keys.Count || indexes[^1] - indexes[0] + 1 != indexes.Length)
        {
            return null;
        }

        (int first, int last) = (indexes[0], indexes[^1]);
        return isUp
            ? first > 0 ? (first - 1, last) : null
            : last < order.Count - 1 ? (last + 1, first) : null;
    }

    /// <summary>Moves queue keys (<c>q&lt;index&gt;</c>) with their rows after a queue move.</summary>
    public void ShiftQueueKeys(int delta)
    {
        string Shifted(string key) =>
            NowPlayingViewModel.QueueIndex(key) is { } index ? NowPlayingViewModel.QueueKey(index + delta) : key;
        _keys = [.. _keys.Select(Shifted)];
        Anchor = Anchor is null ? null : Shifted(Anchor);
        Cursor = Cursor is null ? null : Shifted(Cursor);
    }

    /// <summary>The selected keys in list order.</summary>
    public IReadOnlyList<string> OrderedIn(IReadOnlyList<string> order) => [.. order.Where(_keys.Contains)];

    /// <summary>Keys for a list that can repeat one: later copies get <c>#2</c>, <c>#3</c>.</summary>
    public static IReadOnlyList<string> DistinctKeys(IEnumerable<string> keys)
    {
        Dictionary<string, int> seen = [];
        return [.. keys.Select(key =>
        {
            int copy = seen[key] = seen.GetValueOrDefault(key) + 1;
            return copy == 1 ? key : $"{key}#{copy}";
        })];
    }

    private static int IndexOf(IReadOnlyList<string> order, string key)
    {
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i] == key)
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>One highlighted selection per page: the list that selects last clears the one before it, never on focus loss.</summary>
public sealed class SelectionScope
{
    private object? _owner;
    private Action? _clear;

    public void Claim(object list, Action clear)
    {
        Action? previous = ReferenceEquals(_owner, list) ? null : _clear;
        _owner = list;
        _clear = clear;
        previous?.Invoke();
    }
}
