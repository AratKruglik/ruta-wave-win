namespace RutaWave.Music.Tests.Playback;

/// <summary>
/// Deterministic <see cref="TimeProvider"/> for tests; advancing time fires due timers synchronously.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private long _ticks;
    private readonly List<ManualTimer> _timers = [];

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_ticks);

    public void Advance(TimeSpan delta)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(delta.Ticks);
        long target = _ticks + delta.Ticks;
        while (true)
        {
            ManualTimer? next = null;
            foreach (ManualTimer timer in _timers)
            {
                if (!timer.Disposed && timer.DueTicks is { } due && due <= target
                    && (next is null || due < next.DueTicks))
                {
                    next = timer;
                }
            }

            if (next is null)
            {
                break;
            }

            _ticks = next.DueTicks!.Value;
            next.Fire();
        }

        _ticks = target;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ManualTimer timer = new(this, callback, state);
        timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan _period = Timeout.InfiniteTimeSpan;

        public long? DueTicks { get; private set; }
        public bool Disposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (Disposed)
            {
                return false;
            }

            _period = period;
            DueTicks = dueTime == Timeout.InfiniteTimeSpan ? null : owner._ticks + dueTime.Ticks;
            return true;
        }

        public void Fire()
        {
            if (Disposed)
            {
                return;
            }

            DueTicks = _period == Timeout.InfiniteTimeSpan || _period <= TimeSpan.Zero
                ? null
                : owner._ticks + _period.Ticks;
            callback(state);
        }

        public void Dispose()
        {
            Disposed = true;
            DueTicks = null;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
