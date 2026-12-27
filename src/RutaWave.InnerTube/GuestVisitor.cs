namespace RutaWave.InnerTube;

/// <summary>
/// Thread-safe in-memory guest visitor data with generation tracking so stale responses are dropped.
/// </summary>
public sealed class GuestVisitor
{
    public readonly record struct Snapshot(string? Value, int Generation);

    public static GuestVisitor Shared { get; } = new();

    private readonly Lock _lock = new();
    private Snapshot _snapshot = new(null, 0);

    public Snapshot GetSnapshot()
    {
        lock (_lock)
        {
            return _snapshot;
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            _snapshot = new Snapshot(null, _snapshot.Generation + 1);
        }
    }

    // A response that outlives a sign-in or sign-out carries the previous identity and is dropped.
    public void Accept(string? raw, int generation)
    {
        string? value = Validated(raw);
        if (value is null)
        {
            return;
        }

        lock (_lock)
        {
            if (_snapshot.Generation == generation)
            {
                _snapshot = new Snapshot(value, generation);
            }
        }
    }

    public static string? Validated(string? raw)
    {
        if (raw is null || raw.Length is < 1 or > 512)
        {
            return null;
        }

        foreach (char ch in raw)
        {
            bool allowed = ch is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' or '%' or '=';
            if (!allowed)
            {
                return null;
            }
        }

        return raw;
    }
}
