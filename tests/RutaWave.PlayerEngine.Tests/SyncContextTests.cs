using System.Collections.Concurrent;
using RutaWave.Auth;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class SyncContextTests
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    private static SongInfo MakeSong(string id = "abc", Uri? artwork = null) =>
        new(
            VideoId: VideoId.Create(id),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri($"https://music.youtube.com/watch?v={id}"),
            ArtworkUrl: artwork);

    [Fact]
    public void ResolveAndCommitSongMarshalsOntoCapturedContext()
    {
        using SingleThreadedContext context = new();
        using var scope = context.Install();
        int pumpThreadId = Environment.CurrentManagedThreadId;

        int? runThreadId = null;
        SynchronizationContext? runContext = null;
        RecordingWebViewFactory factory = new(onRun: () =>
        {
            runThreadId = Environment.CurrentManagedThreadId;
            runContext = SynchronizationContext.Current;
        });

        TaskCompletionSource<bool> reachableTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using PlayerEngine engine = new(factory, _ => reachableTcs.Task);
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.ResumeAt = 12;

        Uri stripped = new("https://i.ytimg.com/cover");
        Uri original = new("https://i.ytimg.com/cover?q=1");
        _ = engine.Handle(new BridgeMessage.Song(MakeSong("abc", stripped), original));

        RunOnThreadPool(() => reachableTcs.SetResult(true));
        context.WaitForPost(WaitTimeout);

        Assert.Null(engine.Song);

        context.PumpUntil(() => engine.Song is not null, WaitTimeout);

        Assert.Equal(VideoId.Create("abc"), engine.Song?.VideoId);
        Assert.Equal(stripped, engine.Song?.ArtworkUrl);
        Assert.Equal(pumpThreadId, runThreadId);
        Assert.Same(context, runContext);
    }

    [Fact]
    public void ResolveAndCommitSongFromBackgroundThreadMarshalsViaRunOnContext()
    {
        using SingleThreadedContext context = new();
        using var scope = context.Install();
        int pumpThreadId = Environment.CurrentManagedThreadId;

        int? runThreadId = null;
        SynchronizationContext? runContext = null;
        RecordingWebViewFactory factory = new(onRun: () =>
        {
            runThreadId = Environment.CurrentManagedThreadId;
            runContext = SynchronizationContext.Current;
        });

        TaskCompletionSource<bool> reachableTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using PlayerEngine engine = new(factory, _ => reachableTcs.Task);
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.ResumeAt = 5;

        Uri stripped = new("https://i.ytimg.com/cover");
        RunOnThreadPool(() =>
        {
            _ = engine.Handle(new BridgeMessage.Song(MakeSong("abc", stripped), stripped));
            reachableTcs.SetResult(true);
        });

        context.WaitForPost(WaitTimeout);
        Assert.Null(engine.Song);

        context.PumpUntil(() => engine.Song is not null, WaitTimeout);

        Assert.Equal(VideoId.Create("abc"), engine.Song?.VideoId);
        Assert.Equal(pumpThreadId, runThreadId);
        Assert.Same(context, runContext);
    }

    [Fact]
    public void WatchdogTimeoutMarshalsOntoCapturedContext()
    {
        using SingleThreadedContext context = new();
        using var scope = context.Install();
        int pumpThreadId = Environment.CurrentManagedThreadId;

        int? reloadThreadId = null;
        SynchronizationContext? reloadContext = null;
        RecordingWebViewFactory factory = new(onNavigate: () =>
        {
            reloadThreadId = Environment.CurrentManagedThreadId;
            reloadContext = SynchronizationContext.Current;
        });

        using ControllableTimeProvider time = new();
        using PlayerEngine engine = new(
            factory,
            _ => Task.FromResult(true),
            playerTimeout: TimeSpan.FromSeconds(15),
            timeProvider: time);

        using CancellationTokenSource cts = new(WaitTimeout);
        engine.Start(new SessionIdentity.Guest());
        IAsyncEnumerator<PlaybackEvent> reader = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);

        engine.Load(VideoId.Create("abc"), null);
        Assert.Single(factory.Last.Navigations);

        time.WaitForTimer(WaitTimeout);
        RunOnThreadPool(() => time.Advance(TimeSpan.FromSeconds(15)));
        context.WaitForPost(WaitTimeout);

        Assert.Single(factory.Last.Navigations);

        context.PumpUntil(() => factory.Last.Navigations.Count == 2, WaitTimeout);

        Assert.Equal(pumpThreadId, reloadThreadId);
        Assert.Same(context, reloadContext);

        Assert.True(ReadNext(reader));
        Assert.Equal(new PlaybackEvent.Error(new PlayerError.PlayerTimeout()), reader.Current);
        DisposeReader(reader);
    }

    [Fact]
    public void RateCompletionMarshalsOntoCapturedContext()
    {
        using SingleThreadedContext context = new();
        using var scope = context.Install();

        TaskCompletionSource rateTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));
        engine.Start(new SessionIdentity.Personal());
        engine.Commit(MakeSong("abc"));
        engine.Rate = (_, _) => rateTcs.Task;

        using CancellationTokenSource cts = new(WaitTimeout);
        IAsyncEnumerator<PlaybackEvent> reader = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);

        engine.Send(new PlayerCommand.SetLike(LikeStatus.Like));
        RunOnThreadPool(() => rateTcs.SetResult());
        context.WaitForPost(WaitTimeout);

        Assert.Equal(LikeStatus.Indifferent, engine.Like);
        Assert.Null(engine.RatedLike);

        context.PumpUntil(() => engine.Like == LikeStatus.Like, WaitTimeout);

        Assert.Equal((VideoId.Create("abc"), LikeStatus.Like), engine.RatedLike);
        Assert.True(ReadNext(reader));
        Assert.Equal(new PlaybackEvent.LikeChanged(LikeStatus.Like), reader.Current);
        DisposeReader(reader);
    }

    [Fact]
    public void StopPreventsInFlightRateFromMutatingState()
    {
        using SingleThreadedContext context = new();
        using var scope = context.Install();

        TaskCompletionSource rateTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));
        engine.Start(new SessionIdentity.Personal());
        engine.Commit(MakeSong("abc"));
        engine.Rate = (_, _) => rateTcs.Task;

        using CancellationTokenSource eventCts = new(WaitTimeout);
        IAsyncEnumerator<PlaybackEvent> reader = engine.Events(eventCts.Token).GetAsyncEnumerator(eventCts.Token);

        engine.Send(new PlayerCommand.SetLike(LikeStatus.Like));
        engine.Stop();

        RunOnThreadPool(() => rateTcs.SetResult());
        context.WaitForPost(WaitTimeout);
        context.PumpAll();

        Assert.Null(engine.RatedLike);
        Assert.Equal(LikeStatus.Indifferent, engine.Like);

        Assert.True(ReadNext(reader));
        Assert.Equal(new PlaybackEvent.Stopped(), reader.Current);
        engine.Dispose();
        Assert.True(ReadNext(reader));
        Assert.Equal(new PlaybackEvent.Stopped(), reader.Current);
        Assert.False(ReadNext(reader));
        DisposeReader(reader);
    }

    private static void RunOnThreadPool(Action action)
    {
        using ManualResetEventSlim done = new(false);
        Exception? failure = null;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                done.Set();
            }
        });
        Assert.True(done.Wait(WaitTimeout), "Timed out waiting for background work item.");
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static bool ReadNext(IAsyncEnumerator<PlaybackEvent> reader) =>
        reader.MoveNextAsync().AsTask().GetAwaiter().GetResult();

    private static void DisposeReader(IAsyncEnumerator<PlaybackEvent> reader) =>
        reader.DisposeAsync().AsTask().GetAwaiter().GetResult();

    private sealed class SingleThreadedContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
        private readonly ManualResetEventSlim _posted = new(false);

        public IDisposable Install()
        {
            SynchronizationContext? previous = Current;
            SetSynchronizationContext(this);
            return new RestoreScope(previous);
        }

        public override void Post(SendOrPostCallback d, object? state)
        {
            _queue.Add((d, state));
            _posted.Set();
        }

        public void WaitForPost(TimeSpan timeout)
        {
            Assert.True(_posted.Wait(timeout), "Expected a callback to be posted to SynchronizationContext.");
        }

        public void PumpAll()
        {
            while (_queue.TryTake(out var item))
            {
                item.Callback(item.State);
            }
        }

        public void PumpUntil(Func<bool> predicate, TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (!predicate())
            {
                TimeSpan remaining = deadline - DateTime.UtcNow;
                Assert.True(remaining > TimeSpan.Zero, "Timed out waiting for condition while pumping SynchronizationContext.");
                Assert.True(_queue.TryTake(out var item, remaining), "Timed out waiting for posted callback.");
                item.Callback(item.State);
            }
        }

        public void Dispose()
        {
            _queue.Dispose();
            _posted.Dispose();
        }

        private sealed class RestoreScope(SynchronizationContext? previous) : IDisposable
        {
            public void Dispose() => SetSynchronizationContext(previous);
        }
    }

    private sealed class RecordingWebViewFactory(Action? onNavigate = null, Action? onRun = null) : IPlayerWebViewFactory
    {
        public RecordingWebView Last { get; private set; } = null!;

        public IPlayerWebView Create(SessionIdentity identity)
        {
            Last = new RecordingWebView(onNavigate, onRun);
            return Last;
        }
    }

    private sealed class RecordingWebView(Action? onNavigate, Action? onRun) : IPlayerWebView
    {
        public Uri? Url { get; private set; }
        public List<Uri> Navigations { get; } = [];

        public event EventHandler<WebViewMessageEventArgs>? MessageReceived
        {
            add { }
            remove { }
        }

        public event EventHandler<object?>? NavigationCommitted;

        public event EventHandler<WebViewNavigationFailedEventArgs>? NavigationFailed
        {
            add { }
            remove { }
        }

        public event EventHandler? ProcessCrashed
        {
            add { }
            remove { }
        }

        public object? Navigate(Uri url)
        {
            Url = url;
            Navigations.Add(url);
            onNavigate?.Invoke();
            return new object();
        }

        public void StopLoading() { }

        public Task<bool> RunAsync(string action, string argsJson, CancellationToken cancellationToken = default)
        {
            onRun?.Invoke();
            return Task.FromResult(true);
        }

        public void RaiseCommitted(object? navigation = null) =>
            NavigationCommitted?.Invoke(this, navigation);

        public void Dispose() { }
    }

    private sealed class ControllableTimeProvider : TimeProvider, IDisposable
    {
        private readonly object _lock = new();
        private readonly List<ControllableTimer> _timers = [];
        private readonly ManualResetEventSlim _timerRegistered = new(false);
        private DateTimeOffset _now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

        public void Dispose() => _timerRegistered.Dispose();

        public override DateTimeOffset GetUtcNow()
        {
            lock (_lock)
            {
                return _now;
            }
        }

        public override long GetTimestamp() => GetUtcNow().UtcTicks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            ControllableTimer timer = new(this, callback, state, dueTime);
            lock (_lock)
            {
                _timers.Add(timer);
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    _timerRegistered.Set();
                }
            }

            return timer;
        }

        public void WaitForTimer(TimeSpan timeout)
        {
            Assert.True(_timerRegistered.Wait(timeout), "Expected watchdog timer to be registered.");
        }

        public void Advance(TimeSpan delta)
        {
            List<(TimerCallback Callback, object? State)> due = [];
            lock (_lock)
            {
                _now = _now.Add(delta);
                foreach (ControllableTimer timer in _timers)
                {
                    if (timer.TryFire(_now, out TimerCallback? cb, out object? st))
                    {
                        due.Add((cb!, st));
                    }
                }
            }

            foreach ((TimerCallback callback, object? state) in due)
            {
                callback(state);
            }
        }

        private void Remove(ControllableTimer timer)
        {
            lock (_lock)
            {
                _timers.Remove(timer);
            }
        }

        private sealed class ControllableTimer : ITimer
        {
            private readonly ControllableTimeProvider _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private DateTimeOffset? _dueAt;
            private bool _disposed;

            public ControllableTimer(ControllableTimeProvider owner, TimerCallback callback, object? state, TimeSpan dueTime)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
                _dueAt = dueTime == Timeout.InfiniteTimeSpan ? null : owner._now.Add(dueTime);
            }

            public bool TryFire(DateTimeOffset now, out TimerCallback? callback, out object? state)
            {
                if (!_disposed && _dueAt is { } due && now >= due)
                {
                    _dueAt = null;
                    callback = _callback;
                    state = _state;
                    return true;
                }

                callback = null;
                state = null;
                return false;
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (_owner._lock)
                {
                    if (_disposed)
                    {
                        return false;
                    }

                    _dueAt = dueTime == Timeout.InfiniteTimeSpan ? null : _owner._now.Add(dueTime);
                    if (_dueAt is not null)
                    {
                        _owner._timerRegistered.Set();
                    }

                    return true;
                }
            }

            public void Dispose()
            {
                lock (_owner._lock)
                {
                    _disposed = true;
                    _dueAt = null;
                }

                _owner.Remove(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
