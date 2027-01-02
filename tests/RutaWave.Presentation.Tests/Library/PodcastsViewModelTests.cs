using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Tests.Entity;
using RutaWave.Presentation.Tests.Search;
using Xunit;

namespace RutaWave.Presentation.Tests.Library;

/// <summary>Port of the macOS <c>PodcastsModelTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed class PodcastsViewModelTests : IDisposable
{
    /// <summary>Every section fails, as with the macOS stub.</summary>
    private static readonly LibraryLoader Failing = LibraryTestLoader.Stub with
    {
        Page = (_, _) => throw EntityPages.Failure(),
        More = (_, _) => throw EntityPages.Failure(),
        EpisodesForLater = _ => throw EntityPages.Failure(),
        MoreEpisodesForLater = (_, _) => throw EntityPages.Failure(),
        PodcastChannels = _ => throw EntityPages.Failure(),
        MorePodcastChannels = (_, _) => throw EntityPages.Failure(),
    };

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();

    public void Dispose() => _context.Dispose();

    private static MusicItem.PodcastItem Show(string id) => new(new Podcast(id, id));

    private static MusicItem.PlaylistItem Card(string id) => new(new Playlist(id, id));

    private static Task<LibraryPage> ShowsPage(EquatableList<MusicItem> items, string? next = null) =>
        Task.FromResult(new LibraryPage([], [], new Page<MusicItem>(items, next)));

    private static Task<Page<MusicItem>> MoreShows(EquatableList<MusicItem> items, string? next = null) =>
        Task.FromResult(new Page<MusicItem>(items, next));

    private static Task<Page<Episode>> EpisodesPage(string[] ids, string? next = null) =>
        Task.FromResult(new Page<Episode>([.. ids.Select(id => new Episode(VideoId.Create(id), id))], next));

    private static Task<Page<Artist>> ChannelsPage(string[] ids, string? next = null) =>
        Task.FromResult(new Page<Artist>([.. ids.Select(id => new Artist(id, id))], next));

    private static PodcastsSection<T>.Loaded? Feed<T>(PodcastsSection<T> section) => section as PodcastsSection<T>.Loaded;

    private static string[]? ShowIds(PodcastsViewModel model) => Feed(model.Shows)?.Items.Select(show => show.BrowseId).ToArray();

    private static string[]? EpisodeIds(PodcastsViewModel model) =>
        Feed(model.Episodes)?.Items.Select(episode => episode.VideoId.RawValue).ToArray();

    private static string?[]? ChannelIds(PodcastsViewModel model) => Feed(model.Channels)?.Items.Select(channel => (string?)channel.BrowseId).ToArray();

    private void Load(PodcastsViewModel model)
    {
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
    }

    private PodcastsViewModel Loaded(LibraryLoader loader)
    {
        PodcastsViewModel model = new(loader);
        Load(model);
        return model;
    }

    private void More(Action load)
    {
        load();
        _context.Drain();
    }

    [Fact]
    public void LoadsShowsAndEpisodes()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([Show("MPSPb"), Show("MPSPa")]),
            EpisodesForLater = _ => EpisodesPage(["episode2", "episode1"]),
        });
        Assert.Equal(["MPSPb", "MPSPa"], ShowIds(model)!);
        Assert.Equal(["episode2", "episode1"], EpisodeIds(model)!);
    }

    [Fact]
    public void ShowsKeepOnlyPodcastItems()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([Card("VLPL1"), Show("MPSPa"), Card("VLSE")]),
            EpisodesForLater = _ => EpisodesPage([]),
        });
        Assert.Equal(["MPSPa"], ShowIds(model)!);
    }

    [Fact]
    public void PagingDeDuplicatesShowsByBrowseIdAndEpisodesByVideoId()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([Show("MPSPa")], "t1"),
            More = (_, _) => MoreShows([Show("MPSPa"), Show("MPSPb")]),
            EpisodesForLater = _ => EpisodesPage(["episode1"], "e1"),
            MoreEpisodesForLater = (_, _) => EpisodesPage(["episode1", "episode2"]),
        });
        More(model.LoadMoreShows);
        More(model.LoadMoreEpisodes);
        Assert.Equal(["MPSPa", "MPSPb"], ShowIds(model)!);
        Assert.Equal(["episode1", "episode2"], EpisodeIds(model)!);
    }

    [Fact]
    public void StaleTokenEndsPaging()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([Show("MPSPa")], "t1"),
            More = (_, _) => MoreShows([Show("MPSPb")], "t1"),
            EpisodesForLater = _ => EpisodesPage([]),
        });
        More(model.LoadMoreShows);
        Assert.Equal(BrowsePaging.Done, Feed(model.Shows)!.Paging);
        Assert.Equal(["MPSPa", "MPSPb"], ShowIds(model)!);
    }

    [Fact]
    public void PlaylistOnlyPageDoesNotEndShowPaging()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([Show("MPSPa")], "t1"),
            More = (_, _) => MoreShows([Card("VLPL1")], "t2"),
            EpisodesForLater = _ => EpisodesPage([]),
        });
        More(model.LoadMoreShows);
        Assert.Equal(BrowsePaging.Idle, Feed(model.Shows)!.Paging);
        Assert.Equal(["MPSPa"], ShowIds(model)!);
    }

    [Fact]
    public void EpisodesNotAvailableIsAnEmptySection()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([Show("MPSPa")]),
            EpisodesForLater = _ => throw new RemoteFailureException(RemoteFailure.NotAvailable),
        });
        Assert.Empty(EpisodeIds(model)!);
        Assert.Equal(["MPSPa"], ShowIds(model)!);
    }

    [Fact]
    public void EpisodesFailureLeavesShowsLoaded()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            PodcastChannels = _ => ChannelsPage([]),
            Page = (_, _) => ShowsPage([Show("MPSPa")]),
        });
        Assert.Equal(["MPSPa"], ShowIds(model)!);
        Assert.IsType<PodcastsSection<Episode>.Failed>(model.Episodes);
        Assert.False(model.AllFailed);
    }

    [Fact]
    public void ShowsFailureLeavesEpisodesLoaded()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            PodcastChannels = _ => ChannelsPage([]),
            EpisodesForLater = _ => EpisodesPage(["episode1"]),
        });
        Assert.IsType<PodcastsSection<Podcast>.Failed>(model.Shows);
        Assert.Equal(["episode1"], EpisodeIds(model)!);
    }

    [Fact]
    public void RetryAfterFailureReloads()
    {
        int calls = 0;
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ++calls == 1 ? throw EntityPages.Failure() : ShowsPage([Show("MPSPa")]),
        });
        Assert.True(model.AllFailed);
        int key = model.LoadKey;
        model.Retry();
        Assert.NotEqual(key, model.LoadKey);
        Load(model);
        Assert.Equal(["MPSPa"], ShowIds(model)!);
        Assert.False(model.AllFailed);
    }

    [Fact]
    public void CancelInFlightDropsLateResults()
    {
        TaskCompletionSource<LibraryPage> answer = new();
        PodcastsViewModel model = Loaded(Failing with { Page = (_, _) => answer.Task });
        model.CancelInFlight();
        answer.SetResult(new LibraryPage([], [], new Page<MusicItem>([Show("MPSPa")], null)));
        _context.Drain();
        Assert.IsType<PodcastsSection<Podcast>.Loading>(model.Shows);
    }

    [Fact]
    public void InvalidateReloadsKeepingContent()
    {
        int calls = 0;
        TaskCompletionSource<LibraryPage> second = new();
        PodcastsViewModel model = Loaded(Failing with
        {
            PodcastChannels = _ => ChannelsPage([]),
            Page = (_, _) => ++calls == 1 ? ShowsPage([Show("MPSPa")]) : second.Task,
            EpisodesForLater = _ => EpisodesPage([]),
        });
        model.Invalidate();
        Load(model);
        Assert.Equal(["MPSPa"], ShowIds(model)!);
        second.SetResult(new LibraryPage([], [], new Page<MusicItem>([Show("MPSPb")], null)));
        _context.Drain();
        Assert.Equal(2, calls);
        Assert.Equal(["MPSPb"], ShowIds(model)!);
    }

    [Fact]
    public void LoadsChannels()
    {
        PodcastsViewModel model = Loaded(Failing with { PodcastChannels = _ => ChannelsPage(["UCb", "UCa"]) });
        Assert.Equal(["UCb", "UCa"], ChannelIds(model)!);
    }

    [Fact]
    public void ChannelPagingDeDuplicatesByBrowseId()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            PodcastChannels = _ => ChannelsPage(["UCa"], "c1"),
            MorePodcastChannels = (_, _) => ChannelsPage(["UCa", "UCb"], "c2"),
        });
        More(model.LoadMoreChannels);
        Assert.Equal(["UCa", "UCb"], ChannelIds(model)!);
        Assert.Equal(BrowsePaging.Idle, Feed(model.Channels)!.Paging);
    }

    [Fact]
    public void StaleChannelTokenEndsPaging()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            PodcastChannels = _ => ChannelsPage(["UCa"], "c1"),
            MorePodcastChannels = (_, _) => ChannelsPage(["UCb"], "c1"),
        });
        More(model.LoadMoreChannels);
        Assert.Equal(BrowsePaging.Done, Feed(model.Channels)!.Paging);
        Assert.Equal(["UCa", "UCb"], ChannelIds(model)!);
    }

    [Fact]
    public void ChannelTokenCycleEndsPaging()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            PodcastChannels = _ => ChannelsPage(["UCa"], "c1"),
            MorePodcastChannels = (token, _) => token == "c1" ? ChannelsPage(["UCb"], "c2") : ChannelsPage(["UCa"], "c1"),
        });
        More(model.LoadMoreChannels);
        Assert.Equal(["UCa", "UCb"], ChannelIds(model)!);
        Assert.Equal(BrowsePaging.Idle, Feed(model.Channels)!.Paging);
        More(model.LoadMoreChannels);
        Assert.Equal(BrowsePaging.Done, Feed(model.Channels)!.Paging);
        Assert.Equal(["UCa", "UCb"], ChannelIds(model)!);
    }

    [Fact]
    public void ChannelsFailureLeavesOtherSectionsLoaded()
    {
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([Show("MPSPa")]),
            EpisodesForLater = _ => EpisodesPage(["episode1"]),
        });
        Assert.IsType<PodcastsSection<Artist>.Failed>(model.Channels);
        Assert.Equal(["MPSPa"], ShowIds(model)!);
        Assert.Equal(["episode1"], EpisodeIds(model)!);
        Assert.False(model.AllFailed);
    }

    [Fact]
    public void AllFailedOnlyWhenEverySectionFails()
    {
        Assert.False(Loaded(Failing with { PodcastChannels = _ => ChannelsPage([]) }).AllFailed);
        Assert.True(Loaded(Failing).AllFailed);
    }

    [Fact]
    public void EmptyChannelsIsAnEmptyLoadedSection()
    {
        PodcastsViewModel model = Loaded(Failing with { PodcastChannels = _ => ChannelsPage([]) });
        Assert.Empty(ChannelIds(model)!);
        Assert.Equal(BrowsePaging.Done, Feed(model.Channels)!.Paging);
    }

    [Fact]
    public void ChannelFooterFailureRetriesOnReconnect()
    {
        int calls = 0;
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ShowsPage([]),
            EpisodesForLater = _ => EpisodesPage([]),
            PodcastChannels = _ => ChannelsPage(["UCa"], "c1"),
            MorePodcastChannels = (_, _) => ++calls == 1 ? throw EntityPages.Failure() : ChannelsPage(["UCb"]),
        });
        More(model.LoadMoreChannels);
        Assert.Equal(BrowsePaging.Failed, Feed(model.Channels)!.Paging);
        More(model.ReloadIfFailed);
        Assert.Equal(["UCa", "UCb"], ChannelIds(model)!);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void CancelInFlightDropsLateChannelPage()
    {
        TaskCompletionSource<Page<Artist>> answer = new();
        PodcastsViewModel model = Loaded(Failing with
        {
            PodcastChannels = _ => ChannelsPage(["UCa"], "c1"),
            MorePodcastChannels = (_, _) => answer.Task,
        });
        More(model.LoadMoreChannels);
        model.CancelInFlight();
        answer.SetResult(new Page<Artist>([new Artist("UCb", "UCb")], null));
        _context.Drain();
        Assert.Equal(["UCa"], ChannelIds(model)!);
    }

    // ---- Windows: the page follows PropertyChanged, and a load can be abandoned with its page ----

    [Fact]
    public void AFailedReloadKeepsTheContentAndReconnectingAsksForAnother()
    {
        int calls = 0;
        PodcastsViewModel model = Loaded(Failing with
        {
            Page = (_, _) => ++calls == 1 ? ShowsPage([Show("MPSPa")]) : throw EntityPages.Failure(),
            EpisodesForLater = _ => EpisodesPage([]),
            PodcastChannels = _ => ChannelsPage([]),
        });
        model.Invalidate();
        Load(model);
        Assert.Equal(["MPSPa"], ShowIds(model)!);
        int key = model.LoadKey;
        model.ReloadIfFailed();
        Assert.NotEqual(key, model.LoadKey);
    }

    [Fact]
    public void ALoadLeftWithItsPageStartsAgainOnTheNextVisit()
    {
        TaskCompletionSource<LibraryPage> first = new();
        int calls = 0;
        PodcastsViewModel model = new(Failing with { Page = (_, _) => ++calls == 1 ? first.Task : ShowsPage([Show("MPSPa")]) });
        using CancellationTokenSource left = new();
        _ = model.LoadAsync(cancellationToken: left.Token);
        _context.Drain();
        left.Cancel();
        first.SetResult(new LibraryPage([], [], new Page<MusicItem>([Show("MPSPold")], null)));
        _context.Drain();
        Assert.IsType<PodcastsSection<Podcast>.Loading>(model.Shows);
        Load(model);
        Assert.Equal(["MPSPa"], ShowIds(model)!);
    }

    [Fact]
    public void RetryingAFailedFooterLoadsTheSamePageAgain()
    {
        List<string> tokens = [];
        PodcastsViewModel model = Loaded(Failing with
        {
            EpisodesForLater = _ => EpisodesPage(["episode1"], "e1"),
            MoreEpisodesForLater = (token, _) =>
            {
                tokens.Add(token);
                return tokens.Count == 1 ? throw EntityPages.Failure() : EpisodesPage(["episode2"]);
            },
        });
        More(model.LoadMoreEpisodes);
        Assert.Equal(BrowsePaging.Failed, Feed(model.Episodes)!.Paging);
        More(model.LoadMoreEpisodes);
        More(model.RetryMoreEpisodes);
        Assert.Equal(["e1", "e1"], tokens);
        Assert.Equal(["episode1", "episode2"], EpisodeIds(model)!);
    }
}
