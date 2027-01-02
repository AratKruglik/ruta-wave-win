using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Tests.NowPlaying;

internal sealed class FakePlayer : IPlayerPort
{
    private readonly Queue<PlaybackEvent> _events = new();
    private TaskCompletionSource? _arrival;

    public SongInfo? Song { get; set; }
    public double Elapsed { get; set; }
    public bool IsPaused { get; set; }
    public bool IsReady { get; set; } = true;
    public bool IsBuffering { get; set; }
    public bool IsAd { get; set; }
    public double Volume { get; set; } = 0.5;
    public bool IsMuted { get; set; }
    public LikeStatus Like { get; set; } = LikeStatus.Indifferent;
    public RepeatMode RepeatMode { get; set; } = RepeatMode.Off;
    public bool IsShuffled { get; set; }
    public IReadOnlyList<QueueEntry> Queue { get; set; } = [];
    public List<PlayerCommand> Sent { get; } = [];

    public PlayerCommand? Last => Sent.Count > 0 ? Sent[^1] : null;

    public IEnumerable<PlayerCommand> Loads => Sent.Where(c => c is PlayerCommand.Load);

    /// <summary>Everything that could make music come out.</summary>
    public IEnumerable<PlayerCommand> Starts =>
        Sent.Where(c => c is PlayerCommand.Load or PlayerCommand.Resume or PlayerCommand.Play);

    public IReadOnlyList<EquatableList<VideoId>> Enqueued =>
        [.. Sent.OfType<PlayerCommand.Enqueue>().Select(c => c.VideoIds)];

    public int Count<T>() where T : PlayerCommand => Sent.Count(c => c is T);

    public void Send(PlayerCommand command) => Sent.Add(command);

    // Waits on the captured context, so events are handled on the test's own thread.
    public async IAsyncEnumerable<PlaybackEvent> Events(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            while (_events.TryDequeue(out PlaybackEvent? next))
            {
                yield return next;
            }

            _arrival = new TaskCompletionSource();
            await _arrival.Task;
        }
    }

    public void Emit(PlaybackEvent playbackEvent)
    {
        _events.Enqueue(playbackEvent);
        _arrival?.TrySetResult();
    }

    public void Report(SongInfo song)
    {
        Song = song;
        Emit(new PlaybackEvent.SongChanged(song));
    }

    /// <summary>What the page reports after a queue edit.</summary>
    public void ReportQueue(params QueueEntry[] queue)
    {
        Queue = queue;
        Emit(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>(queue)));
    }
}
