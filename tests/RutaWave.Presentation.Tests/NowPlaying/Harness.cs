using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>The view model on one thread and a manual clock: <see cref="Eventually"/> stands for the macOS tests' waiting.</summary>
internal sealed class Harness : IDisposable
{
    private static readonly DictionaryStrings Strings = DictionaryStrings.FromResw("en-US");

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();

    public Harness(
        bool signedIn = false,
        Func<WatchTarget, Task<string?>>? resolve = null,
        Func<WatchTarget, Task<IReadOnlyList<VideoId>>>? resolveAll = null,
        Func<VideoId, Rating, Task>? rateVideo = null,
        Func<WatchTarget, CancellationToken, Task<WatchNext>>? watchNext = null,
        TimeSpan? pendingTimeout = null)
    {
        if (resolve is not null)
        {
            resolveAll = async target => await resolve(target) is { } first ? [Id(first)] : [];
        }

        Toasts = new ToastCenter(Clock);
        Preferences = new Preferences(new InMemorySettingsStore());
        Model = new NowPlayingViewModel(
            Player,
            Toasts,
            Strings,
            Preferences,
            () => signedIn,
            watchNext: watchNext,
            rateVideo: rateVideo,
            resolveQueue: resolveAll,
            pendingTimeout: pendingTimeout,
            timeProvider: Clock);
    }

    public FakePlayer Player { get; } = new();

    public ManualTimeProvider Clock { get; } = new();

    public ToastCenter Toasts { get; }

    public Preferences Preferences { get; }

    public NowPlayingViewModel Model { get; }

    public static VideoId Id(string id) => VideoId.Create(id);

    public static PlaylistId List(string id) => PlaylistId.Create(id);

    public static SongInfo Song(string id, string? playlistId = null, double duration = 1) =>
        new(Id(id), "T", "A", duration, new Uri($"https://music.youtube.com/watch?v={id}"),
            PlaylistId: playlistId is null ? null : List(playlistId));

    public static Track Track(string id, string? playlistId = null, string? setVideoId = null) =>
        new(Id(id), "T", playlistId is null ? null : List(playlistId), PlaylistSetVideoId: setVideoId);

    public static MusicItem Item(Track track) => new MusicItem.TrackItem(track);

    public static MusicItem Album(WatchTarget? target) => new MusicItem.AlbumItem(new Album("MPREb1", "A", PlayTarget: target));

    public static QueueEntry Entry(string id, bool current = false) => new(Id(id), "T", "A", null, 1, current);

    public static PlayerCommand Load(string id, string? playlistId) =>
        new PlayerCommand.Load(Id(id), playlistId is null ? null : List(playlistId));

    public static WatchNext Next(
        string id, string? lyrics = null, string? related = null, string? playlistId = null, Rating? rating = null, string? servedId = null) =>
        new(
            new Page<QueueItem>([new QueueItem(Track(id), IsCurrent: true, Counterpart: null)], Continuation: null),
            Automix: null,
            Chips: [],
            PlayingFrom: null,
            playlistId,
            lyrics,
            related,
            rating,
            rating is null ? null : Id(servedId ?? id));

    public Harness Start()
    {
        _ = Model.RunAsync(TestContext.Current.CancellationToken);
        Settle();
        return this;
    }

    public void Settle() => _context.Drain();

    public void Emit(PlaybackEvent playbackEvent)
    {
        Player.Emit(playbackEvent);
        Settle();
    }

    public void Call(bool isInCall) => Model.Playback.CallChanged(isInCall);

    /// <summary>Lets time pass until <paramref name="condition"/> holds, and tells whether it did.</summary>
    public bool Eventually(Func<bool> condition, double seconds = 6)
    {
        const double Step = 0.02;
        for (double waited = 0; ; waited += Step)
        {
            Settle();
            if (condition() || waited >= seconds)
            {
                return condition();
            }

            Clock.Advance(TimeSpan.FromSeconds(Step));
        }
    }

    public void LoadDetails(SongInfo song)
    {
        Task load = Model.LoadDetailsAsync(song);
        Settle();
        Assert.True(load.IsCompletedSuccessfully);
    }

    public void Dispose()
    {
        Model.Dispose();
        _context.Dispose();
    }
}
