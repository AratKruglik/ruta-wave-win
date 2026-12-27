using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using Xunit;

namespace RutaWave.Music.Tests.Playback;

public sealed class EarlyStartAcceptanceTests
{
    private sealed class UnreadyPlayer : IPlayerPort
    {
        public SongInfo? Song { get; set; }
        public double Elapsed { get; set; }
        public bool IsPaused { get; set; } = true;
        public bool IsReady { get; set; }
        public bool IsBuffering { get; set; }
        public bool IsAd { get; set; }
        public double Volume { get; set; } = 0.5;
        public bool IsMuted { get; set; }
        public LikeStatus Like { get; set; } = LikeStatus.Indifferent;
        public RepeatMode RepeatMode { get; set; } = RepeatMode.Off;
        public bool IsShuffled { get; set; }
        public IReadOnlyList<QueueEntry> Queue { get; set; } = [];
        public List<PlayerCommand> Sent { get; } = [];

        public void Send(PlayerCommand command) => Sent.Add(command);

        public async IAsyncEnumerable<PlaybackEvent> Events([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class Settings : IPlaybackSettings
    {
        public double Volume { get; set; } = 0.7;
        public bool IsMuted { get; set; }
        public RepeatMode PlaybackRepeat { get; set; } = RepeatMode.Off;
        public bool Shuffle { get; set; }
        public bool ResumeOnStart { get; set; } = true;
        public bool PauseDuringCalls { get; set; } = true;
        public bool ResumeAfterCall { get; set; } = true;
        public LastPlayback? LastPlayback { get; set; } = new(VideoId.Create("last"), null, 42);
    }

    private sealed class PageCatalog : ICatalogRepository
    {
        public Task<PodcastPage> PodcastAsync(BrowseTarget target, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PodcastPage(
                new PageHeader("Show"),
                PlaylistId: null,
                new Page<Episode>(new EquatableList<Episode>([new Episode(VideoId.Create("episode"), "E")]), Continuation: null)));

        public Task<AlbumPage> AlbumAsync(BrowseTarget target, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AlbumPage(
                new PageHeader("A", Shuffle: new WatchTarget(VideoId.Create("shuffled"), PlaylistId.Create("OLAK1"))),
                Type: null,
                Year: null,
                AudioPlaylistId: null,
                Tracks: default,
                Shelves: default));

        public Task<BrowsePage> HomeAsync(string? paramsValue = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BrowsePage> BrowseAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Shelf>> BrowseContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ArtistPage> ArtistAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PlaylistPage> PlaylistAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Track>> PlaylistContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Episode>> PodcastContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ChartsPage> ChartsAsync(string? country = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SearchResults> SearchAsync(string query, string? paramsValue = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<MusicItem>> SearchContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SearchSuggestions> SearchSuggestionsAsync(string input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    public enum FetchedPick
    {
        PodcastCard,
        AlbumShuffle,
    }

    /// <summary>#305 AC-3, the picks that fetch a page first.</summary>
    [Theory]
    [InlineData(FetchedPick.PodcastCard)]
    [InlineData(FetchedPick.AlbumShuffle)]
    public void Ac3_APickStillBeingFetchedAtTheStartPlaysInsteadOfTheLastSession(FetchedPick pick)
    {
        using SingleThreadedContext context = SingleThreadedContext.Install();
        UnreadyPlayer player = new();
        using PlaybackService playback = new(player, new Settings(), new PageCatalog(), upNext: null);
        PlayerCommand expected;
        switch (pick)
        {
            case FetchedPick.PodcastCard:
                playback.Play(new MusicItem.PodcastItem(new Podcast("MPSP1", "Show")));
                expected = new PlayerCommand.Load(VideoId.Create("episode"), null);
                break;

            default:
                playback.Shuffle(new MusicItem.AlbumItem(new Album("MPREb1", "A")));
                expected = new PlayerCommand.Load(VideoId.Create("shuffled"), PlaylistId.Create("OLAK1"));
                break;
        }

        playback.ResumeLastSession();
        context.WaitUntil(() => player.Sent.Contains(expected));
        Assert.Equal([expected], player.Sent);
    }
}
