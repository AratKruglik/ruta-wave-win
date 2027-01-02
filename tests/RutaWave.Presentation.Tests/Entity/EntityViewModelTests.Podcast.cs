using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Entity;
using Xunit;
using static RutaWave.Presentation.Tests.Entity.EntityPages;

namespace RutaWave.Presentation.Tests.Entity;

public sealed partial class EntityViewModelTests
{
    private static readonly EntityKind PodcastKind = new EntityKind.Podcast("MPSPPLshow");

    private static EntityLoader Shows(PodcastPage page) => Stub with { Podcast = (_, _) => Task.FromResult(page) };

    private static string[] EpisodeIds(EntityViewModel model) => [.. Content(model)!.Episodes.Select(episode => episode.VideoId.RawValue)];

    [Fact]
    public void APodcastLoadsItsEpisodesAndPlaysTheFirstAvailableOne()
    {
        EntityViewModel model = Loaded(
            Shows(Podcast([Episode("a", available: false), Episode("b"), Episode("c")], "e1")), PodcastKind);
        Assert.Equal(["a", "b", "c"], EpisodeIds(model));
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Equal(new WatchTarget(VideoId.Create("b")), model.PlayTarget);
        Assert.Null(model.ShuffleTarget);
        Assert.Equal(new Uri("https://music.youtube.com/browse/MPSPPLshow"), model.ShareUrl);
    }

    [Fact]
    public void AMissingPodcastIsNotAvailable() => Assert.IsType<EntityState.NotAvailable>(
        Loaded(Stub with { Podcast = (_, _) => throw Rejected(RemoteFailure.NotAvailable) }, PodcastKind).State);

    [Fact]
    public void PodcastLoadMoreAppendsTheNextPageWithoutDuplicates()
    {
        EntityViewModel model = Loaded(
            Shows(Podcast([Episode("a"), Episode("b")], "e1")) with
            {
                MoreEpisodes = (_, _) => Task.FromResult(new Page<Episode>([Episode("b"), Episode("c")], null)),
            },
            PodcastKind);
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b", "c"], EpisodeIds(model));
    }

    [Fact]
    public void AStaleContinuationReturningPageOneEndsPodcastPaging()
    {
        EntityViewModel model = Loaded(
            Shows(Podcast([Episode("a"), Episode("b")], "e1")) with
            {
                MoreEpisodes = (_, _) => Task.FromResult(new Page<Episode>([Episode("a"), Episode("b")], "e2")),
            },
            PodcastKind);
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(2, EpisodeIds(model).Length);
    }

    [Fact]
    public void SavingAPodcastSavesItsPlaylistAndReportsThePodcastChange()
    {
        EntityViewModel model = Loaded(
            Shows(Podcast([Episode("a")])) with
            {
                Save = (id, saved) =>
                {
                    _calls.Add($"{id}:{saved}");
                    return Task.CompletedTask;
                },
            },
            PodcastKind);
        Assert.True(model.CanSave);
        model.ToggleSaved();
        _context.Drain();
        Assert.Equal([new LibraryChange.Podcast()], _changes);
        Assert.Equal(["PLshow:True"], _calls);
    }

    [Fact]
    public void AGuestCannotSaveAPodcastAndAShowWithoutAPlaylistIdOffersNoSave()
    {
        EntityViewModel guest = Loaded(
            Shows(Podcast([Episode("a")])) with
            {
                Save = (_, _) =>
                {
                    _calls.Add("save");
                    return Task.CompletedTask;
                },
            },
            PodcastKind,
            signedIn: false);
        guest.ToggleSaved();
        _context.Drain();
        Assert.False(Content(guest)?.IsSaved);
        Assert.Empty(_calls);
        Assert.False(Loaded(Shows(Podcast([Episode("a")], playlistId: null)), PodcastKind).CanSave);
    }
}
