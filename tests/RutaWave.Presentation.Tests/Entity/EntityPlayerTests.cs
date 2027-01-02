using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Tests.NowPlaying;
using RutaWave.Presentation.Tests.Search;
using Xunit;

namespace RutaWave.Presentation.Tests.Entity;

/// <summary>An entity page beside the player: the macOS <c>LikedMusicPlayerRatingTests</c> and AC-10 to AC-12 of <c>HardeningAcceptanceTests</c>.</summary>
public sealed class EntityPlayerTests
{
    private static EntityViewModel Load(Harness harness, PlaylistPage page, EntityLoader loader, string browseId = "VLPL1")
    {
        EntityViewModel model = EntityPages.Model(
            loader with { Playlist = (_, _) => Task.FromResult(page) },
            new EntityKind.Playlist(browseId),
            toasts: harness.Toasts,
            library: harness.Model.Library);
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        harness.Settle();
        return model;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePlayerBarAndARowRemoveTheSameRowWithoutTouchingPlayback(bool fromPlayerBar)
    {
        using Harness h = new(signedIn: true, rateVideo: (_, _) => Task.CompletedTask);
        h.Player.Song = Harness.Song("b");
        h.Player.Like = LikeStatus.Like;
        EntityViewModel page = Load(h, EntityPages.Liked(["a", "b", "c"], "3 songs"), EntityPages.Stub, Route.LikedMusicBrowseId);
        Assert.Equal(Rating.Like, h.Model.LikeRating);

        if (fromPlayerBar)
        {
            h.Model.ToggleLike();
        }
        else
        {
            h.Model.Rate(Harness.Id("b"), Rating.Indifferent);
        }

        Assert.Equal(["a", "c"], EntityPages.VisibleIds(page));
        Assert.Empty(h.Player.Sent);
    }

    /// <summary>AC-10</summary>
    [Fact]
    public void LikeAllRatesTheLoadedSongsAndSaysTheRestCouldNotBeLoaded()
    {
        List<string> rated = [];
        using Harness h = Signed(rated);
        EntityViewModel playlist = Load(
            h, EntityPages.Playlist(next: "t1"), EntityPages.Stub with { MoreTracks = (_, _) => throw new TimeoutException() });
        h.Model.RateAll(Rating.Like, playlist.AllTrackIdsAsync);
        h.Settle();
        Assert.Equal(["a", "b"], rated);
        Assert.Equal("Liked 2 songs. The rest couldn't be loaded", h.Toasts.Message);
    }

    /// <summary>AC-11</summary>
    [Fact]
    public void A401WhileLoadingPagesRatesNothingAndShowsNoToast()
    {
        List<string> rated = [];
        using Harness h = Signed(rated);
        int asked = 0;
        EntityViewModel playlist = Load(h, EntityPages.Playlist(next: "t1"), EntityPages.Stub with
        {
            MoreTracks = (_, _) =>
            {
                asked++;
                throw new RemoteFailureException(RemoteFailure.SessionEnded);
            },
        });
        h.Model.RateAll(Rating.Like, playlist.AllTrackIdsAsync);
        h.Settle();
        Assert.Equal(1, asked);
        Assert.Empty(rated);
        Assert.Null(h.Toasts.Message);
    }

    /// <summary>AC-12: the sign-in dialog explains the failure, so saving to the library shows no error toast.</summary>
    [Fact]
    public void SavingWithAnEndedSessionRollsBackWithoutAToast()
    {
        TaskCompletionSource answer = new();
        using Harness h = Signed([]);
        EntityViewModel model = Load(h, EntityPages.Playlist(["a"]), EntityPages.Stub with { Save = (_, _) => answer.Task });
        model.ToggleSaved();
        Assert.True(EntityPages.Content(model)?.IsSaved);
        answer.SetException(new RemoteFailureException(RemoteFailure.SessionEnded));
        h.Settle();
        Assert.False(EntityPages.Content(model)?.IsSaved);
        Assert.Null(h.Toasts.Message);
    }

    private static Harness Signed(List<string> rated) => new(signedIn: true, rateVideo: (id, _) =>
    {
        rated.Add(id.RawValue);
        return Task.CompletedTask;
    });
}
