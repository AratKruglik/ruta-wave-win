using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Tests.Account;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

public sealed class NowPlayingLikeStateTests
{
    private static Harness Served(Rating rating, string? servedId = null, Rating? clicked = null)
    {
        Harness h = new(signedIn: true, watchNext: (_, _) => Task.FromResult(Next("a", rating: rating, servedId: servedId)));
        h.Model.NoteStartingRating(clicked, Id("a"));
        h.Player.Song = Song("a");
        h.LoadDetails(Song("a"));
        return h;
    }

    [Fact]
    public void RatingForAnotherServedVideoIsIgnored()
    {
        using Harness h = Served(Rating.Like, servedId: "b", clicked: Rating.Indifferent);
        Assert.Equal(Rating.Indifferent, h.Model.LikeRating);
    }

    [Fact]
    public void LikedPlayerStatusShowsLikedEvenWhenTheEngineSaysNeutral()
    {
        using Harness h = Served(Rating.Like);
        Assert.Equal(Rating.Like, h.Model.LikeRating);
    }

    [Fact]
    public void PlayerStatusBeatsAStaleStartingValue()
    {
        using Harness h = Served(Rating.Indifferent, clicked: Rating.Like);
        Assert.Equal(Rating.Indifferent, h.Model.LikeRating);
    }

    [Fact]
    public void PlayerStatusBeatsAStaleStartingValueTheOtherWay()
    {
        using Harness h = Served(Rating.Like, clicked: Rating.Indifferent);
        Assert.Equal(Rating.Like, h.Model.LikeRating);
    }

    [Fact]
    public void StartingValueShowsUntilTheStatusArrives()
    {
        using Harness h = new(signedIn: true);
        h.Model.NoteStartingRating(Rating.Like, Id("a"));
        h.Player.Song = Song("a");
        Assert.Equal(Rating.Like, h.Model.LikeRating);
    }

    [Fact]
    public void StartingValueIsIgnoredForAnotherTrack()
    {
        using Harness h = new(signedIn: true);
        h.Model.NoteStartingRating(Rating.Like, Id("a"));
        h.Player.Song = Song("b");
        Assert.Equal(Rating.Indifferent, h.Model.LikeRating);
    }

    [Fact]
    public void DetailsFailureFallsBackToTheEngineStatus()
    {
        using Harness h = new(signedIn: true, watchNext: (_, _) => throw new RemoteException(RemoteFailure.Transient));
        h.Player.Song = Song("a");
        h.Player.Like = LikeStatus.Like;
        h.LoadDetails(Song("a"));
        Assert.Equal(Rating.Like, h.Model.LikeRating);
    }

    [Fact]
    public void RowLikeOnTheCurrentTrackReachesTheBar()
    {
        using Harness h = new(signedIn: true, rateVideo: (_, _) => Task.CompletedTask);
        h.Player.Song = Song("a");
        h.Model.Rate(Id("a"), Rating.Like);
        Assert.Equal(Rating.Like, h.Model.LikeRating);
    }

    [Fact]
    public void BarLikeWritesThroughRateAndTogglesBack()
    {
        List<Rating> rated = [];
        using Harness h = new(signedIn: true, rateVideo: (_, rating) =>
        {
            rated.Add(rating);
            return Task.CompletedTask;
        });
        h.Player.Song = Song("a");
        h.Model.ToggleLike();
        Assert.Equal(Rating.Like, h.Model.LikeRating);
        h.Model.ToggleLike();
        Assert.Equal(Rating.Indifferent, h.Model.LikeRating);
        h.Model.ToggleDislike();
        h.Settle();
        Assert.Equal([Rating.Like, Rating.Indifferent, Rating.Dislike], rated);
        Assert.Equal(0, h.Player.Count<PlayerCommand.SetLike>());
    }

    [Fact]
    public void FailedBarLikeRollsBackAndToasts()
    {
        using Harness h = new(signedIn: true, rateVideo: (_, _) => throw new RemoteException(RemoteFailure.Transient));
        h.Player.Song = Song("a");
        h.Model.ToggleLike();
        h.Settle();
        Assert.Equal("Couldn't update the rating", h.Toasts.Message);
        Assert.Equal(Rating.Indifferent, h.Model.LikeRating);
    }

    [Fact]
    public void ResetAccountStateClearsTheStartingValue()
    {
        using Harness h = new(signedIn: true);
        h.Model.NoteStartingRating(Rating.Like, Id("a"));
        h.Model.ResetAccountState();
        h.Player.Song = Song("a");
        Assert.Equal(Rating.Indifferent, h.Model.LikeRating);
    }
}
