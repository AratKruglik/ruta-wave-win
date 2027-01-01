namespace RutaWave.Presentation.Tests;

/// <summary>Deterministic <see cref="TimeProvider"/>; <see cref="Advance"/> fires the timers that fall due.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private long _ticks;

    public int ActiveTimers => _timers.Count(t => t.DueTicks is not null);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_ticks);

    public void Advance(TimeSpan delta)
    {
        _ticks += delta.Ticks;
        foreach (ManualTimer timer in _timers.Where(t => t.DueTicks <= _ticks).ToArray())
        {
            timer.Fire();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ManualTimer timer = new(this, () => callback(state));
        timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    /// <summary>One-shot only: nothing under test uses a period.</summary>
    private sealed class ManualTimer(ManualTimeProvider owner, Action callback) : ITimer
    {
        public long? DueTicks { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            DueTicks = dueTime == Timeout.InfiniteTimeSpan ? null : owner._ticks + dueTime.Ticks;
            return true;
        }

        public void Fire()
        {
            DueTicks = null;
            callback();
        }

        public void Dispose() => DueTicks = null;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
