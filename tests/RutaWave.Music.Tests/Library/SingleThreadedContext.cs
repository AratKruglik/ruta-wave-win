namespace RutaWave.Music.Tests.Library;

/// <summary>
/// A minimal single-threaded synchronization context mirroring Swift's <c>@MainActor</c>
/// so <see cref="LibraryService"/> tests run deterministically with no thread races.
/// </summary>
internal sealed class SingleThreadedContext : SynchronizationContext, IDisposable
{
    private readonly SynchronizationContext? _previous;
    private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();

    private SingleThreadedContext()
    {
        _previous = Current;
        SetSynchronizationContext(this);
    }

    public static SingleThreadedContext Install() => new();

    public override void Post(SendOrPostCallback d, object? state) =>
        _queue.Enqueue((d, state));

    public override void Send(SendOrPostCallback d, object? state) => d(state);

    public bool RunNext()
    {
        if (!_queue.TryDequeue(out var work))
        {
            return false;
        }

        work.Callback(work.State);
        return true;
    }

    public void Drain(int maxSteps = 50_000)
    {
        for (int i = 0; i < maxSteps && RunNext(); i++)
        {
        }
    }

    public bool WaitUntil(Func<bool> condition, int maxSteps = 50_000)
    {
        for (int i = 0; i < maxSteps; i++)
        {
            if (condition())
            {
                return true;
            }

            if (!RunNext())
            {
                break;
            }
        }

        return condition();
    }

    public void Dispose() => SetSynchronizationContext(_previous);
}
