using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Presentation.Navigation;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

public sealed class ResumeOnStartTests
{
    private static readonly PlayerCommand FullVolume = new PlayerCommand.SetVolume(1);

    private static LastPlayback Last(string id, string? playlistId, double elapsed) =>
        new(Id(id), playlistId is null ? null : List(playlistId), elapsed);

    private static Harness Started(LastPlayback? last = null)
    {
        Harness h = new();
        h.Preferences.LastPlayback = last;
        return h.Start();
    }

    private static void Change(Harness h, SongInfo song)
    {
        h.Player.Report(song);
        h.Settle();
    }

    [Fact]
    public void ResumesTheLastTrackPausedAtItsPosition()
    {
        using Harness h = Started(Last("abc", "PL1", 42));
        h.Model.ResumeLastSession();
        Assert.Equal(new PlayerCommand.Resume(Id("abc"), List("PL1"), 42), h.Player.Last);
    }

    [Fact]
    public void AnAccountChangeForgetsTheLastTrack()
    {
        using Harness h = new();
        h.Preferences.LastPlayback = Last("abc", "LM", 42);
        h.Player.Song = Song("abc", "LM");
        h.Start();
        h.Model.ResetAccountState();
        Assert.Null(h.Preferences.LastPlayback);
        h.Emit(new PlaybackEvent.TimeChanged(60));
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 61));
        h.Model.SavePosition();
        // Saving a position never brings the old account's track back.
        Assert.Null(h.Preferences.LastPlayback);
        h.Player.Song = null;
        h.Model.ResumeLastSession();
        Assert.Equal(0, h.Player.Count<PlayerCommand.Resume>());
    }

    [Fact]
    public void ALinkOpenedBeforeTheStartReplacesTheResume()
    {
        using Harness h = new();
        h.Preferences.LastPlayback = Last("abc", null, 42);
        h.Player.IsReady = false;
        h.Start();
        h.Model.Play(new WatchTarget(Id("v"), List("PL1")));
        Assert.Equal([FullVolume], h.Player.Sent);
        h.Model.ResumeLastSession();
        Assert.Equal(Load("v", "PL1"), h.Player.Last);
        Assert.Equal(0, h.Player.Count<PlayerCommand.Resume>());
    }

    [Fact]
    public void ALinkOpenedAfterTheStartLoadsAtOnce()
    {
        using Harness h = Started();
        h.Model.ResumeLastSession();
        h.Model.Play(new WatchTarget(Id("v")));
        Assert.Equal(Load("v", null), h.Player.Last);
    }

    [Fact]
    public void APlaylistLinkResolvesItsFirstTrack()
    {
        using Harness h = new(resolve: _ => Task.FromResult<string?>("first"));
        h.Start();
        h.Model.ResumeLastSession();
        h.Model.Play(new WatchTarget(PlaylistId: List("RD1")));
        h.Settle();
        Assert.Equal(Load("first", "RD1"), h.Player.Last);
    }

    [Fact]
    public void ResumesOnlyOncePerLaunch()
    {
        using Harness h = Started(Last("abc", null, 42));
        h.Model.ResumeLastSession();
        h.Model.ResumeLastSession();
        Assert.Equal(1, h.Player.Count<PlayerCommand.Resume>());
    }

    [Fact]
    public void DoesNotResumeWhenSwitchedOff()
    {
        using Harness h = Started(Last("abc", null, 42));
        h.Preferences.ResumeOnStart = false;
        h.Model.ResumeLastSession();
        Assert.Equal([FullVolume], h.Player.Sent);
    }

    [Fact]
    public void DoesNotReplaceATrackThatIsAlreadyPlaying()
    {
        using Harness h = Started(Last("abc", null, 42));
        h.Player.Song = Song("xyz");
        h.Model.ResumeLastSession();
        Assert.Equal([FullVolume], h.Player.Sent);
    }

    [Fact]
    public void RemembersTheTrackAndItsPosition()
    {
        using Harness h = Started();
        Change(h, Song("abc", "PL1", 300));
        Assert.Equal(Last("abc", "PL1", 0), h.Preferences.LastPlayback);
        h.Emit(new PlaybackEvent.TimeChanged(3));
        // Saved every few seconds, not on every tick.
        Assert.Equal(0, h.Preferences.LastPlayback?.Elapsed);
        h.Emit(new PlaybackEvent.TimeChanged(6));
        Assert.Equal(6, h.Preferences.LastPlayback?.Elapsed);
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 7.5));
        Assert.Equal(7.5, h.Preferences.LastPlayback?.Elapsed);
        Change(h, Song("def", null, 300));
        Assert.Equal(Last("def", null, 0), h.Preferences.LastPlayback);
    }

    [Fact]
    public void SavePositionWritesTheCurrentTime()
    {
        using Harness h = Started();
        Change(h, Song("abc", "PL1", 300));
        h.Player.Elapsed = 12;
        h.Model.SavePosition();
        Assert.Equal(12, h.Preferences.LastPlayback?.Elapsed);
    }

    [Fact]
    public void AdTimeIsNotSaved()
    {
        using Harness h = Started();
        Change(h, Song("abc", "PL1", 300));
        h.Player.IsAd = true;
        h.Emit(new PlaybackEvent.TimeChanged(20));
        Assert.Equal(0, h.Preferences.LastPlayback?.Elapsed);
    }

    [Fact]
    public void PositionBeforeTheResumeSeekIsNotSaved()
    {
        using Harness h = Started(Last("abc", "PL1", 42));
        h.Model.ResumeLastSession();
        Change(h, Song("abc", "PL1", 300));
        // The resumed track keeps its saved position.
        Assert.Equal(42, h.Preferences.LastPlayback?.Elapsed);
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 0.4));
        Assert.Equal(42, h.Preferences.LastPlayback?.Elapsed);
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 42));
        h.Emit(new PlaybackEvent.TimeChanged(50));
        Assert.Equal(50, h.Preferences.LastPlayback?.Elapsed);
    }

    [Fact]
    public void CurrentRowFollowsTheQueuePositionAmongDuplicates()
    {
        using Harness h = new();
        h.Player.Song = Song("a");
        h.Player.Queue = [Entry("a"), Entry("b"), Entry("a", current: true)];
        Assert.Equal(2, h.Model.CurrentRow([Track("a"), Track("b"), Track("a")]));
    }

    [Fact]
    public void CurrentRowFallsBackToTheFirstMatch()
    {
        using Harness h = new();
        Track[] songs = [Track("a"), Track("b"), Track("a")];
        h.Player.Song = Song("a");
        h.Player.Queue = [Entry("b", current: true)];
        Assert.Equal(0, h.Model.CurrentRow(songs));
        h.Player.Queue = [Entry("x"), Entry("y"), Entry("z"), Entry("a", current: true)];
        Assert.Equal(0, h.Model.CurrentRow(songs));
    }

    [Fact]
    public void CurrentRowIsNilWithoutASong()
    {
        using Harness h = new();
        Assert.Null(h.Model.CurrentRow([Track("a")]));
    }

    [Fact]
    public void TheClickedTrackIsRevealedBeforeItStarts()
    {
        using Harness h = new();
        h.Player.Song = Song("a");
        Assert.Equal(Id("a"), h.Model.TrackToReveal);
        h.Model.Play(Item(Track("b")));
        Assert.Equal(Id("b"), h.Model.TrackToReveal);
        // The highlight stays.
        Assert.Equal(0, h.Model.CurrentRow([Track("a"), Track("b")]));
        h.Call(true);
        Assert.True(h.Model.IsStartHeld);
        // The bar still shows the held track.
        Assert.Equal(Id("b"), h.Model.TrackToReveal);
    }

    [Fact]
    public void AStartingAlbumKeepsThePlayingTrackRevealed()
    {
        using Harness h = new();
        h.Player.Song = Song("a");
        h.Model.Play(Album(new WatchTarget(PlaylistId: List("OLAK1"))));
        Assert.NotNull(h.Model.PendingItem);
        Assert.Equal(Id("a"), h.Model.TrackToReveal);
    }

    [Fact]
    public void TheClickedRowIsRevealedAmongDuplicatesBeforeItStarts()
    {
        using Harness h = new();
        Track[] songs = [Track("a", setVideoId: "1"), Track("b", setVideoId: "2"), Track("b", setVideoId: "3")];
        h.Player.Song = Song("a");
        h.Player.Queue = [Entry("a", current: true)];
        Assert.Equal(0, h.Model.RowToReveal(songs));
        h.Model.Play(Item(songs[2]));
        Assert.Equal(2, h.Model.RowToReveal(songs));
        // The highlight stays.
        Assert.Equal(0, h.Model.CurrentRow(songs));
    }

    [Fact]
    public void ATrackClickedElsewhereIsRevealedByItsVideo()
    {
        using Harness h = new();
        h.Player.Song = Song("a");
        h.Model.Play(Item(Track("b")));
        Assert.Equal(1, h.Model.RowToReveal([Track("a"), Track("b", setVideoId: "2")]));
        Assert.Null(h.Model.RowToReveal([Track("a")]));
    }

    [Fact]
    public void TheClickedEpisodeIsRevealedBeforeItStarts()
    {
        using Harness h = new();
        Episode[] episodes = [new(Id("e1"), "E"), new(Id("e2"), "E")];
        Assert.Null(h.Model.RowToReveal(episodes));
        h.Player.Song = Song("e1");
        Assert.Equal(0, h.Model.RowToReveal(episodes));
        h.Model.Play(new MusicItem.EpisodeItem(episodes[1]));
        Assert.Equal(1, h.Model.RowToReveal(episodes));
        // The highlight stays.
        Assert.True(h.Model.IsPlaying(new MusicItem.EpisodeItem(episodes[0])));
        h.Model.Play(Item(Track("b")));
        // The clicked track is not on this page.
        Assert.Null(h.Model.RowToReveal(episodes));
    }

    [Fact]
    public void AClickedEpisodeReplacesThePlayingTrackInSongLists()
    {
        using Harness h = new();
        h.Player.Song = Song("a");
        h.Model.Play(new MusicItem.EpisodeItem(new Episode(Id("e1"), "E")));
        Assert.Equal(Id("e1"), h.Model.TrackToReveal);
        Assert.Null(h.Model.RowToReveal([Track("a")]));
        Assert.Equal(1, h.Model.RowToReveal([Track("a"), Track("e1")]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEarlierTracksPlaylistIsNotTheSourceOfAClickedOne(bool clicksAnEpisode)
    {
        using Harness h = new(watchNext: (_, _) => Task.FromResult(Next("a", playlistId: "PL1")));
        Route source = new Route.Playlist("VLPL1");
        h.Player.Song = Song("a");
        h.LoadDetails(Song("a"));
        Assert.Equal(source, h.Model.SourceToReveal);
        h.Model.Play(clicksAnEpisode ? new MusicItem.EpisodeItem(new Episode(Id("e1"), "E")) : Item(Track("b")));
        Assert.Null(h.Model.SourceToReveal);
        // Up next still names the playing queue.
        Assert.Equal(source, h.Model.SourceRoute);
    }

    [Fact]
    public void AnEpisodeMissingFromUpNextHasDetailsNotAFailure()
    {
        using Harness h = new(watchNext: (_, _) => Task.FromResult(Next("other", lyrics: "MPLYt", related: "MPTRt")));
        h.Player.Song = Song("a");
        h.LoadDetails(Song("a"));
        Assert.False(h.Model.DetailsFailed);
        Assert.NotNull(h.Model.Details);
        Assert.Empty(h.Model.Details.Artists);
        Assert.Null(h.Model.Details.Album);
        Assert.Equal("MPLYt", h.Model.Details.LyricsBrowseId);
        Assert.Equal("MPTRt", h.Model.Details.RelatedBrowseId);
    }

    [Fact]
    public void EpisodesMatchTheCurrentVideoAndLoadOnceOnADoubleClick()
    {
        using Harness h = new();
        MusicItem episode = new MusicItem.EpisodeItem(new Episode(Id("e1"), "E"));
        h.Player.Song = Song("e1");
        Assert.True(h.Model.IsPlaying(episode));
        Assert.False(h.Model.IsPlaying(new MusicItem.EpisodeItem(new Episode(Id("e2"), "E"))));
        h.Model.Play(episode);
        h.Clock.Advance(TimeSpan.FromMilliseconds(100));
        h.Model.Play(episode);
        Assert.Equal([Load("e1", null)], h.Player.Sent);
        h.Model.Play(new MusicItem.EpisodeItem(new Episode(Id("e3"), "E", IsAvailable: false)));
        Assert.Single(h.Player.Sent);
    }

    [Fact]
    public void AlbumsAndPlaylistsMatchTheCurrentCollectionByPlaylistId()
    {
        using Harness h = new();
        MusicItem playlist = new MusicItem.PlaylistItem(
            new Playlist("VLLM", "Liked", PlayTarget: new WatchTarget(PlaylistId: List("LM"))));
        MusicItem album = Album(new WatchTarget(PlaylistId: List("OLAK")));
        Assert.False(h.Model.IsPlaying(playlist));
        h.Player.Song = Song("a", "LM");
        Assert.True(h.Model.IsPlaying(playlist));
        Assert.False(h.Model.IsPlaying(album));
    }
}
