using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Tests.Account;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>Port of the macOS <c>NowPlayingModelTests</c>.</summary>
public sealed class NowPlayingViewModelTests
{
    private static readonly PlayerCommand FullVolume = new PlayerCommand.SetVolume(1);
    private static readonly PlayerCommand SavedVolume = new PlayerCommand.SetVolume(0.3);

    private static PlaybackEvent.VolumeChanged VolumeChanged(double volume, bool muted) => new PlaybackEvent.VolumeChanged(volume, muted);

    private static PlaybackEvent.Error Unavailable(string id) => new PlaybackEvent.Error(new PlayerError.Unavailable(Id(id)));

    private static QueueChip Chill { get; } = new("Chill", new WatchTarget(PlaylistId: List("RDX")), IsSelected: false);

    [Fact]
    public void SendsSavedVolumeAtLaunch()
    {
        using Harness h = new();
        h.Preferences.Volume = 0.3;
        h.Start();
        Assert.Equal([SavedVolume], h.Player.Sent);
    }

    [Fact]
    public void SetVolumeAboveZeroWhileMutedUnmutesFirst()
    {
        using Harness h = new();
        h.Player.IsMuted = true;
        h.Model.SetVolume(0.5);
        Assert.Equal([new PlayerCommand.Unmute(), new PlayerCommand.SetVolume(0.5)], h.Player.Sent);
    }

    [Fact]
    public void SetVolumeToZeroWhileMutedDoesNotUnmute()
    {
        using Harness h = new();
        h.Player.IsMuted = true;
        h.Model.SetVolume(0);
        Assert.Equal([new PlayerCommand.SetVolume(0)], h.Player.Sent);
    }

    [Fact]
    public void SetVolumeWhileNotMutedDoesNotUnmute()
    {
        using Harness h = new();
        h.Model.SetVolume(0.5);
        Assert.Equal([new PlayerCommand.SetVolume(0.5)], h.Player.Sent);
    }

    [Fact]
    public void UnmuteReappliesSavedVolumeOnce()
    {
        using Harness h = new();
        h.Preferences.Volume = 0.3;
        h.Player.IsMuted = true;
        h.Start();
        h.Model.ToggleMute();
        h.Emit(VolumeChanged(0.5, muted: false));
        h.Emit(VolumeChanged(0.5, muted: false));
        Assert.Equal([SavedVolume, new PlayerCommand.ToggleMute(), SavedVolume], h.Player.Sent);
    }

    [Fact]
    public void UnmuteKeepsVolumeThePageAlreadyRestored()
    {
        using Harness h = new();
        h.Preferences.Volume = 0.3;
        h.Player.IsMuted = true;
        h.Start();
        h.Model.ToggleMute();
        h.Emit(VolumeChanged(0.3, muted: false));
        Assert.Equal([SavedVolume, new PlayerCommand.ToggleMute()], h.Player.Sent);
    }

    [Fact]
    public void MuteDoesNotScheduleAVolumeRestore()
    {
        using Harness h = new();
        h.Preferences.Volume = 0.3;
        h.Start();
        h.Model.ToggleMute();
        h.Emit(VolumeChanged(0.5, muted: true));
        Assert.Equal([SavedVolume, new PlayerCommand.ToggleMute()], h.Player.Sent);
    }

    [Fact]
    public void ToggleMutePersistsMute()
    {
        using Harness h = new();
        h.Model.ToggleMute();
        Assert.True(h.Preferences.IsMuted);
        h.Player.IsMuted = true;
        h.Model.ToggleMute();
        Assert.False(h.Preferences.IsMuted);
    }

    [Fact]
    public void ToggleMuteWhileNotReadyDoesNotPersist()
    {
        using Harness h = new();
        h.Player.IsReady = false;
        h.Model.ToggleMute();
        Assert.False(h.Preferences.IsMuted);
    }

    [Fact]
    public void ReappliesSavedMuteWhenThePageReportsUnmuted()
    {
        using Harness h = new();
        h.Preferences.IsMuted = true;
        h.Start();
        h.Emit(new PlaybackEvent.Ready());
        h.Emit(VolumeChanged(0.5, muted: false));
        Assert.Equal(new PlayerCommand.Mute(), h.Player.Last);
    }

    [Fact]
    public void ReappliesSavedMuteOnSongChange()
    {
        using Harness h = new();
        h.Preferences.IsMuted = true;
        h.Start();
        h.Emit(new PlaybackEvent.SongChanged(Song("a")));
        Assert.Equal(new PlayerCommand.Mute(), h.Player.Last);
    }

    [Fact]
    public void SongChangeWhileUnmutedSendsNoMuteCommand()
    {
        using Harness h = new();
        h.Start();
        h.Emit(new PlaybackEvent.SongChanged(Song("a")));
        Assert.Equal(0, h.Player.Count<PlayerCommand.Mute>());
    }

    [Fact]
    public void UnmutesWhenThePageReportsMutedButSavedStateIsUnmuted()
    {
        using Harness h = new();
        h.Start();
        h.Emit(VolumeChanged(0.5, muted: true));
        Assert.Equal(new PlayerCommand.Unmute(), h.Player.Last);
    }

    [Fact]
    public void MatchingMuteStateSendsNothing()
    {
        using Harness h = new();
        h.Preferences.IsMuted = true;
        h.Start();
        h.Emit(VolumeChanged(0.5, muted: true));
        Assert.Equal([FullVolume], h.Player.Sent);
    }

    [Fact]
    public void DragAboveZeroWhileMutedClearsSavedMute()
    {
        using Harness h = new();
        h.Preferences.IsMuted = true;
        h.Player.IsMuted = true;
        h.Model.SetVolume(0.5);
        Assert.False(h.Preferences.IsMuted);
    }

    [Fact]
    public void UnmuteAfterRelaunchRestoresSavedVolume()
    {
        using Harness h = new();
        h.Preferences.IsMuted = true;
        h.Preferences.Volume = 0.3;
        h.Player.IsMuted = true;
        h.Start();
        h.Model.ToggleMute();
        h.Emit(VolumeChanged(0.5, muted: false));
        Assert.Equal([SavedVolume, new PlayerCommand.ToggleMute(), SavedVolume], h.Player.Sent);
    }

    [Fact]
    public void PageReloadCancelsAPendingUnmuteRestore()
    {
        using Harness h = new();
        h.Preferences.Volume = 0.3;
        h.Player.IsMuted = true;
        h.Start();
        h.Model.ToggleMute();
        h.Emit(new PlaybackEvent.Ready());
        h.Emit(VolumeChanged(0.5, muted: false));
        Assert.Equal([SavedVolume, new PlayerCommand.ToggleMute()], h.Player.Sent);
    }

    [Fact]
    public void RestoresRepeatAndShuffleOncePerPageLoad()
    {
        using Harness h = new();
        h.Preferences.RepeatMode = "one";
        h.Preferences.Shuffle = true;
        h.Start();
        h.Emit(new PlaybackEvent.Ready());
        h.Emit(new PlaybackEvent.RepeatChanged(RepeatMode.Off));
        h.Emit(new PlaybackEvent.ShuffleChanged(false));
        h.Emit(new PlaybackEvent.RepeatChanged(RepeatMode.All));
        h.Emit(new PlaybackEvent.ShuffleChanged(true));
        Assert.Equal(
            [FullVolume, new PlayerCommand.CycleRepeat(), new PlayerCommand.CycleRepeat(), new PlayerCommand.ToggleShuffle()],
            h.Player.Sent);
    }

    [Fact]
    public void DoesNotRestoreBeforeReady()
    {
        using Harness h = new();
        h.Preferences.RepeatMode = "all";
        h.Start();
        h.Emit(new PlaybackEvent.RepeatChanged(RepeatMode.Off));
        Assert.Equal([FullVolume], h.Player.Sent);
    }

    [Fact]
    public void UserActionsPersistOnlyWhenReady()
    {
        using Harness h = new();
        h.Model.CycleRepeat();
        h.Model.ToggleShuffle();
        h.Model.SetVolume(0.4);
        Assert.Equal("all", h.Preferences.RepeatMode);
        Assert.True(h.Preferences.Shuffle);
        Assert.Equal(0.4, h.Preferences.Volume);

        using Harness cold = new();
        cold.Player.IsReady = false;
        cold.Model.CycleRepeat();
        cold.Model.ToggleShuffle();
        cold.Model.SetVolume(0.2);
        Assert.Equal("off", cold.Preferences.RepeatMode);
        Assert.False(cold.Preferences.Shuffle);
        Assert.Equal(1, cold.Preferences.Volume);
        Assert.Equal(
            [new PlayerCommand.CycleRepeat(), new PlayerCommand.ToggleShuffle(), new PlayerCommand.SetVolume(0.2)],
            cold.Player.Sent);
    }

    [Fact]
    public void GuestLikeAndDislikePromptInsteadOfSending()
    {
        List<(VideoId, Rating)> rated = [];
        using Harness h = new(signedIn: false, rateVideo: Record(rated));
        h.Player.Song = Song("a");
        h.Model.ToggleLike();
        Assert.Equal(LikePrompt.Like, h.Model.LikePrompt);
        h.Model.ToggleDislike();
        Assert.Equal(LikePrompt.Dislike, h.Model.LikePrompt);
        h.Settle();
        Assert.Empty(rated);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void SignedInLikeTogglesBackToIndifferent()
    {
        List<(VideoId Id, Rating Rating)> rated = [];
        using Harness h = new(signedIn: true, rateVideo: Record(rated));
        h.Player.Song = Song("a");
        h.Model.ToggleLike();
        h.Model.ToggleLike();
        h.Model.ToggleDislike();
        Assert.True(h.Eventually(() => rated.Count == 3));
        Assert.Equal([(Id("a"), Rating.Like), (Id("a"), Rating.Indifferent), (Id("a"), Rating.Dislike)], rated);
        Assert.Equal(0, h.Player.Count<PlayerCommand.SetLike>());
        Assert.Null(h.Model.LikePrompt);
    }

    [Fact]
    public void AdjustVolumeStepsFromCurrentLevel()
    {
        using Harness h = new();
        h.Model.AdjustVolume(2);
        Assert.Equal([new PlayerCommand.SetVolume(0.6)], h.Player.Sent);
    }

    [Fact]
    public void QueueRowDurationsComeFromThePlayer()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("long", current: true) with { Duration = 3782 }, Entry("short") with { Duration = 185 }];
        Assert.Equal([TimeSpan.FromSeconds(3782), TimeSpan.FromSeconds(185)], h.Model.QueueSongs.Select(t => t.Duration!.Value));
    }

    [Fact]
    public void UnavailableTrackShowsToastAndSkipsAfterDelay()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"));
        h.Emit(Unavailable("a"));
        Assert.Equal("This track is unavailable", h.Toasts.Message);
        Assert.Equal(0, h.Player.Count<PlayerCommand.Next>());
        Assert.True(h.Eventually(() => h.Player.Count<PlayerCommand.Next>() == 1));
    }

    [Fact]
    public void UnavailableLastTrackShowsToastButDoesNotSkip()
    {
        using Harness h = WithQueue(Entry("a"), Entry("b", current: true));
        h.Emit(Unavailable("b"));
        Assert.NotNull(h.Toasts.Message);
        Assert.False(h.Eventually(() => h.Player.Count<PlayerCommand.Next>() > 0, seconds: 3.5));
    }

    [Fact]
    public void UserActionCancelsPendingSkip()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"));
        h.Emit(Unavailable("a"));
        h.Model.TogglePlay();
        Assert.False(h.Eventually(() => h.Player.Count<PlayerCommand.Next>() > 0, seconds: 3.5));
        Assert.Equal(1, h.Player.Count<PlayerCommand.TogglePlay>());
    }

    [Fact]
    public void PerformCancelsPendingSkip()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"));
        h.Emit(Unavailable("a"));
        h.Model.Perform(new PlayerCommand.Next());
        Assert.False(h.Eventually(() => h.Player.Count<PlayerCommand.Next>() > 1, seconds: 3.5));
        Assert.Equal(1, h.Player.Count<PlayerCommand.Next>());
    }

    [Fact]
    public void DifferentSongCancelsPendingSkip()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"));
        h.Emit(Unavailable("a"));
        h.Emit(new PlaybackEvent.SongChanged(Song("b")));
        Assert.False(h.Eventually(() => h.Player.Count<PlayerCommand.Next>() > 0, seconds: 3.5));
    }

    [Fact]
    public void AllUnavailableQueueStopsSkippingUnderRepeatAll()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"));
        h.Player.RepeatMode = RepeatMode.All;
        h.Emit(Unavailable("a"));
        Assert.True(h.Eventually(() => h.Player.Count<PlayerCommand.Next>() == 1));
        h.Emit(Unavailable("b"));
        Assert.False(h.Eventually(() => h.Player.Count<PlayerCommand.Next>() > 1, seconds: 3.5));
    }

    [Fact]
    public void SongAndVideoLoadWithTheirPlaylist()
    {
        using Harness h = new();
        h.Model.Play(Item(Track("s1", "PL1")));
        h.Model.Play(Item(Track("v1") with { IsVideo = true }));
        Assert.Equal([Load("s1", "PL1"), Load("v1", "RDAMVMv1")], h.Player.Sent);
    }

    [Fact]
    public void ClickedTrackIsPendingUntilThePlayerReportsASong()
    {
        using Harness h = new Harness().Start();
        MusicItem clicked = Item(Track("s1"));
        h.Model.Play(clicked);
        Assert.Equal(clicked, h.Model.PendingItem);
        Assert.True(h.Model.IsPending(clicked));
        h.Emit(new PlaybackEvent.SongChanged(Song("s1")));
        Assert.Null(h.Model.PendingItem);
    }

    [Fact]
    public void PendingClearsWhenNothingCanPlay()
    {
        using Harness h = new(resolve: _ => Task.FromResult<string?>(null));
        h.Model.Play(Album(new WatchTarget(PlaylistId: List("OLAK1"))));
        Assert.NotNull(h.Model.PendingItem);
        Assert.True(h.Eventually(() => h.Model.PendingItem is null));
    }

    [Fact]
    public void PendingExpiresWhenThePlayerStaysSilent()
    {
        using Harness h = new(pendingTimeout: TimeSpan.FromMilliseconds(50));
        h.Model.Play(Item(Track("s1")));
        Assert.NotNull(h.Model.PendingItem);
        Assert.True(h.Eventually(() => h.Model.PendingItem is null));
        Assert.Equal("Playback didn't start. Try again", h.Toasts.Message);
    }

    [Fact]
    public void AHeaderTargetWaitsWithoutATitleAndAnIdentityChangeDropsItSilently()
    {
        using Harness h = new();
        h.Model.Play(new WatchTarget(Id("v")));
        Assert.True(h.Model.IsStarting);
        Assert.Null(h.Model.PendingItem);
        h.Model.ResetAccountState();
        Assert.False(h.Model.IsStarting);
        Assert.Null(h.Toasts.Message);
    }

    [Fact]
    public void PlayingReportedBeforeTheNewSongKeepsTheSpinner()
    {
        using Harness h = new Harness().Start();
        h.Player.Song = Song("old");
        h.Model.Play(Item(Track("s1")));
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        Assert.True(h.Model.IsStarting);
    }

    [Fact]
    public void ReloadingThePlayingTrackClearsTheSpinner()
    {
        using Harness h = new Harness().Start();
        h.Player.Song = Song("s1");
        h.Model.Play(Item(Track("s1")));
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        Assert.False(h.Model.IsStarting);
    }

    [Fact]
    public void OnlyPlaylistAndAlbumQueuesHaveASourcePage()
    {
        Assert.Equal(new Route.Playlist("VLPL1"), NowPlayingViewModel.SourceRouteOf("PL1"));
        Assert.Equal(new Route.Playlist("VLOLAK1"), NowPlayingViewModel.SourceRouteOf("OLAK1"));
        Assert.Null(NowPlayingViewModel.SourceRouteOf("RDAMVM1"));
        Assert.Null(NowPlayingViewModel.SourceRouteOf(null));
    }

    [Fact]
    public void UnavailableSongIsNeverPending()
    {
        using Harness h = new();
        h.Model.Play(Item(Track("x") with { IsAvailable = false }));
        Assert.Null(h.Model.PendingItem);
    }

    [Fact]
    public void UnavailableSongNeverLoads()
    {
        using Harness h = new();
        Track song = Track("x") with { IsAvailable = false };
        h.Model.Play(Item(song));
        h.Model.StartRadio(song);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void StartRadioAlwaysLoadsTheSongRadio()
    {
        using Harness h = new();
        h.Model.StartRadio(Track("s1"));
        h.Model.StartRadio(Track("s2", "RDX"));
        Assert.Equal([Load("s1", "RDAMVMs1"), Load("s2", "RDAMVMs2")], h.Player.Sent);
    }

    [Fact]
    public void DoubleClickOnARowLoadsOnce()
    {
        using Harness h = new();
        MusicItem song = Item(Track("s1", "PL1"));
        h.Model.Play(song);
        h.Clock.Advance(TimeSpan.FromMilliseconds(100));
        h.Model.Play(song);
        Assert.Equal([Load("s1", "PL1")], h.Player.Sent);
        h.Clock.Advance(TimeSpan.FromSeconds(10));
        h.Model.Play(song);
        Assert.Equal(2, h.Player.Sent.Count);
    }

    [Fact]
    public void DoubleClickStartsRadioAndJumpsOnce()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a", current: true), Entry("b")];
        Track song = Track("s1");
        h.Model.StartRadio(song);
        h.Model.StartRadio(song);
        h.Model.Jump(1);
        h.Model.Jump(1);
        Assert.Equal(2, h.Player.Sent.Count);
        h.Clock.Advance(TimeSpan.FromSeconds(10));
        h.Model.StartRadio(song);
        h.Model.Jump(1);
        Assert.Equal(4, h.Player.Sent.Count);
    }

    [Fact]
    public void ADifferentRowIsNeverSuppressed()
    {
        using Harness h = new();
        h.Model.Play(Item(Track("s1", "PL1")));
        h.Model.Play(Item(Track("s2", "PL1")));
        Assert.Equal(2, h.Player.Sent.Count);
    }

    [Fact]
    public void WatchTargetWithAVideoLoadsDirectly()
    {
        using Harness h = new();
        h.Model.Play(new WatchTarget(Id("v1"), List("PL1")));
        Assert.Equal([Load("v1", "PL1")], h.Player.Sent);
    }

    [Fact]
    public void PlaylistOnlyWatchTargetResolvesItsFirstTrack()
    {
        using Harness h = new(resolve: _ => Task.FromResult<string?>("first"));
        h.Model.Play(new WatchTarget(PlaylistId: List("PL1")));
        h.Settle();
        Assert.Equal([Load("first", "PL1")], h.Player.Sent);
    }

    [Fact]
    public void PlaylistOnlyAlbumResolvesItsFirstTrack()
    {
        WatchTarget? requested = null;
        WatchTarget target = new(PlaylistId: List("OLAK1"), Params: "wAEB");
        using Harness h = new(resolve: asked =>
        {
            requested = asked;
            return Task.FromResult<string?>("first");
        });
        h.Model.Play(Album(target));
        h.Settle();
        Assert.Equal([Load("first", "OLAK1")], h.Player.Sent);
        Assert.Equal(target, requested);
    }

    [Fact]
    public void PlaylistCardFallsBackToItsBrowseId()
    {
        WatchTarget? requested = null;
        using Harness h = new(resolve: asked =>
        {
            requested = asked;
            return Task.FromResult<string?>("first");
        });
        h.Model.Play(new MusicItem.PlaylistItem(new Playlist("VLPL1", "P")));
        h.Settle();
        Assert.NotEmpty(h.Player.Sent);
        Assert.Equal(new WatchTarget(PlaylistId: List("PL1")), requested);
    }

    [Fact]
    public void ARowShowsARatingOfThisSessionOverThePages()
    {
        using Harness h = new(signedIn: true, rateVideo: Accept);
        Track disliked = Track("v1") with { Rating = Rating.Dislike };
        Assert.Null(h.Model.RatingOf(Track("v1")));
        Assert.Equal(Rating.Dislike, h.Model.RatingOf(disliked));
        h.Model.Rate(Id("v1"), Rating.Like);
        Assert.Equal(Rating.Like, h.Model.RatingOf(disliked));
    }

    [Fact]
    public void ResetClearsRowRatings()
    {
        using Harness h = new(signedIn: true, rateVideo: Accept);
        h.Model.Rate(Id("v1"), Rating.Like);
        Assert.Equal(Rating.Like, h.Model.RowRatings[Id("v1")]);
        h.Model.ResetAccountState();
        Assert.Empty(h.Model.RowRatings);
    }

    [Fact]
    public void RateAsGuestDoesNotWrite()
    {
        using Harness h = new(signedIn: false, rateVideo: Accept);
        h.Model.Rate(Id("v1"), Rating.Like);
        Assert.Empty(h.Model.RowRatings);
    }

    [Fact]
    public void ResetCancelsAPendingCollectionPlay()
    {
        TaskCompletionSource<string?> answer = new();
        using Harness h = new(resolve: _ => answer.Task);
        h.Model.Play(Album(new WatchTarget(PlaylistId: List("OLAK1"))));
        h.Settle();
        h.Model.ResetAccountState();
        answer.SetResult("first");
        h.Settle();
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void TargetWithAVideoLoadsDirectly()
    {
        using Harness h = new(resolve: _ => throw new InvalidOperationException("resolver must not run"));
        h.Model.Play(new MusicItem.PlaylistItem(new Playlist("RD1", "Mix", PlayTarget: new WatchTarget(Id("v9"), List("RD1")))));
        h.Settle();
        Assert.Equal([Load("v9", "RD1")], h.Player.Sent);
        Assert.Null(h.Toasts.Message);
    }

    [Fact]
    public void FailedOrEmptyResolveShowsAToastAndSendsNothing()
    {
        MusicItem album = Album(new WatchTarget(PlaylistId: List("OLAK1")));
        using Harness empty = new(resolve: _ => Task.FromResult<string?>(null));
        empty.Model.Play(album);
        Assert.True(empty.Eventually(() => empty.Toasts.Message is not null));
        Assert.Empty(empty.Player.Sent);

        using Harness failing = new(resolve: _ => throw new RemoteException(RemoteFailure.Transient));
        failing.Model.Play(album);
        Assert.True(failing.Eventually(() => failing.Toasts.Message is not null));
        Assert.Empty(failing.Player.Sent);

        using Harness noTarget = new();
        noTarget.Model.Play(Album(null));
        Assert.NotNull(noTarget.Toasts.Message);
    }

    [Fact]
    public void ArtistAndLinkDoNotPlay()
    {
        using Harness h = new();
        h.Model.Play(new MusicItem.ArtistItem(new Artist("UC1", "N")));
        h.Model.Play(new MusicItem.LinkItem(new NavigationLink("L", new BrowseTarget("FEx"))));
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void EnqueueShowsItsToastOnlyAfterTheQueueChanges()
    {
        using Harness h = WithQueue(Entry("a", current: true));
        h.Model.Enqueue([Id("x"), Id("y")], playNext: false);
        Assert.Equal(new PlayerCommand.Enqueue([Id("x"), Id("y")], false), h.Player.Last);
        Assert.Null(h.Toasts.Toast);
        ReportQueue(h, Entry("a", current: true), Entry("x"), Entry("y"));
        Assert.True(h.Toasts.Toast?.HasUndo);
        Assert.Equal("Added to queue", h.Toasts.Message);
    }

    [Fact]
    public void UndoOfPlayNextRemovesTheInsertedRowsDescending()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"));
        h.Model.Enqueue([Id("x"), Id("y")], playNext: true);
        ReportQueue(h, Entry("a", current: true), Entry("x"), Entry("y"), Entry("b"));
        Assert.Equal("Playing next", h.Toasts.Message);
        h.Toasts.Undo();
        Assert.Equal([new PlayerCommand.RemoveQueueItem(2), new PlayerCommand.RemoveQueueItem(1)], h.Player.Sent.TakeLast(2));
    }

    [Fact]
    public void RemoveUndoAppendsThenMovesBack()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"), Entry("c"));
        h.Model.RemoveQueueItem(1);
        ReportQueue(h, Entry("a", current: true), Entry("c"));
        Assert.NotNull(h.Toasts.Toast);
        h.Toasts.Undo();
        Assert.Equal(new PlayerCommand.Enqueue([Id("b")], false), h.Player.Last);
        ReportQueue(h, Entry("a", current: true), Entry("c"), Entry("b"));
        Assert.Equal(new PlayerCommand.MoveQueueItem(2, 1), h.Player.Last);
    }

    [Fact]
    public void RemovingTheCurrentRowIsRefused()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a", current: true)];
        h.Model.RemoveQueueItem(0);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void RateAllReportsPartialFailure()
    {
        using Harness h = new(signedIn: true, rateVideo: (id, _) =>
            id == Id("bad") ? throw new RemoteException(RemoteFailure.Transient) : Task.CompletedTask);
        h.Model.RateAll(Rating.Like, () => Task.FromResult(new RateAllList([Id("a"), Id("bad"), Id("c")])));
        h.Settle();
        Assert.NotNull(h.Toasts.Toast);
        Assert.Equal(Rating.Like, h.Model.RowRatings[Id("a")]);
        Assert.False(h.Model.RowRatings.ContainsKey(Id("bad")));
    }

    [Theory]
    [InlineData(true, "Liked 2 songs. The rest couldn't be loaded")]
    [InlineData(false, "Liked 0 songs. YouTube Music is limiting requests, try again later")]
    public void RateAllNeverGivesTheLoadedCountAsTheSize(bool succeeds, string expected)
    {
        using Harness h = new(signedIn: true, rateVideo: (_, _) =>
            succeeds ? Task.CompletedTask : throw new RemoteException(RemoteFailure.RateLimited));
        h.Model.RateAll(Rating.Like, () => Task.FromResult(new RateAllList([Id("a"), Id("b")], IsComplete: false)));
        h.Settle();
        Assert.Equal(expected, h.Toasts.Message);
    }

    [Theory]
    [InlineData("cut", Rating.Like, 600, true, 0, 0, "Liked 500 of 600 songs")]
    [InlineData("cut dislike", Rating.Dislike, 600, true, 0, 0, "Disliked 500 of 600 songs")]
    [InlineData("cut, one failed", Rating.Like, 600, true, 0, 3, "Liked 499 of 600 songs")]
    [InlineData("exactly 500", Rating.Like, 500, true, 0, 0, "Liked 500 songs")]
    [InlineData("cut, incomplete", Rating.Like, 600, false, 0, 0, "Liked 500 songs. The rest couldn't be loaded")]
    [InlineData("cut, incomplete dislike", Rating.Dislike, 600, false, 0, 0, "Disliked 500 songs. The rest couldn't be loaded")]
    [InlineData("cut, rate limited", Rating.Like, 600, true, 121, 0, "Liked 120 of 600 songs. YouTube Music is limiting requests, try again later")]
    [InlineData("rate limited at once", Rating.Dislike, 600, true, 1, 0, "Disliked 0 of 600 songs. YouTube Music is limiting requests, try again later")]
    [InlineData("cut, incomplete, rate limited", Rating.Dislike, 600, false, 121, 0, "Disliked 120 songs. YouTube Music is limiting requests, try again later")]
    public void ABulkRatingToastNamesEveryReason(
        string name, Rating rating, int songs, bool isComplete, int rateLimitedAt, int failingAt, string expected)
    {
        int attempts = 0;
        using Harness h = new(signedIn: true, rateVideo: (_, _) =>
        {
            attempts++;
            return attempts == rateLimitedAt ? throw new RemoteException(RemoteFailure.RateLimited)
                : attempts == failingAt ? throw new RemoteException(RemoteFailure.Transient)
                : Task.CompletedTask;
        });
        h.Model.RateAll(rating, () => Task.FromResult(new RateAllList(Ids(songs), isComplete)));
        h.Settle();
        Assert.True(expected == h.Toasts.Message, $"{name}: {h.Toasts.Message}");
    }

    [Fact]
    public void ADropOfSongsAndAPlaylistIsOneBatch()
    {
        using Harness h = new(resolveAll: _ => Task.FromResult<IReadOnlyList<VideoId>>([Id("p1"), Id("p2")]));
        h.Player.Queue = [Entry("playing", current: true)];
        h.Start();
        Assert.True(h.Model.Enqueue([new TrackDrag(["a"]), new TrackDrag(PlaylistId: "PL1")], playNext: true));
        h.Settle();
        Assert.Equal([[Id("a"), Id("p1"), Id("p2")]], h.Player.Enqueued);
    }

    [Fact]
    public void AnAlbumOver200SaysHowManyWereLeftOut()
    {
        using Harness h = new(resolveAll: _ => Task.FromResult<IReadOnlyList<VideoId>>(Ids(250)));
        h.Player.Queue = [Entry("playing", current: true)];
        h.Start();
        h.Model.Enqueue(Album(new WatchTarget(PlaylistId: List("OLAK1"))), playNext: true);
        h.Settle();
        Assert.Single(h.Player.Enqueued);
        ReportQueue(h, [Entry("playing", current: true), .. Ids(200).Select(id => Entry(id.RawValue))]);
        Assert.Equal("Playing the first 200 of 250 songs next", h.Toasts.Message);
    }

    [Fact]
    public void QueueRowsKeyRepeatedVideosByIndex()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a", current: true), Entry("a")];
        Assert.Equal(["q0", "q1"], h.Model.QueueSongs.Select(t => t.PlaylistSetVideoId));
        Assert.Equal(1, NowPlayingViewModel.QueueIndex("q1"));
        Assert.Null(NowPlayingViewModel.QueueIndex("x1"));
    }

    [Fact]
    public void QueueEditsAreRefusedWhileAnAdPlaysOrNotReady()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a", current: true), Entry("b")];
        h.Player.IsAd = true;
        h.Model.Enqueue([Id("x")], playNext: false);
        h.Model.RemoveQueueItem(1);
        h.Model.MoveQueueItem(1, 0);
        h.Model.Jump(1);
        h.Player.IsAd = false;
        h.Player.IsReady = false;
        h.Model.Enqueue([Id("x")], playNext: true);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void EnqueueingNothingSendsNothing()
    {
        using Harness h = new();
        h.Model.Enqueue(Array.Empty<VideoId>(), playNext: false);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void UndoOfAddToQueueRemovesTheTailDescending()
    {
        using Harness h = WithQueue(Entry("a", current: true));
        h.Model.Enqueue([Id("x"), Id("y")], playNext: false);
        ReportQueue(h, Entry("a", current: true), Entry("x"), Entry("y"));
        h.Toasts.Undo();
        Assert.Equal([new PlayerCommand.RemoveQueueItem(2), new PlayerCommand.RemoveQueueItem(1)], h.Player.Sent.TakeLast(2));
    }

    [Fact]
    public void UndoSkipsRowsThatNoLongerMatch()
    {
        using Harness h = WithQueue(Entry("a", current: true));
        h.Model.Enqueue([Id("x")], playNext: false);
        ReportQueue(h, Entry("a", current: true), Entry("x"));
        Assert.NotNull(h.Toasts.Toast);
        h.Player.Queue = [Entry("a", current: true), Entry("other")];
        int sentBefore = h.Player.Sent.Count;
        h.Toasts.Undo();
        Assert.Equal(sentBefore, h.Player.Sent.Count);
    }

    [Fact]
    public void RemovingSeveralRowsSkipsTheCurrentAndShowsOneToastWithoutUndo()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        h.Model.RemoveQueueItems([0, 1, 3]);
        Assert.Equal([new PlayerCommand.RemoveQueueItem(3), new PlayerCommand.RemoveQueueItem(1)], h.Player.Sent.TakeLast(2));
        Assert.Null(h.Toasts.Toast);
        ReportQueue(h, Entry("a", current: true), Entry("c"));
        Assert.Equal("Removed 2 songs", h.Toasts.Message);
        Assert.False(h.Toasts.Toast!.HasUndo);
    }

    [Fact]
    public void MovingARowShowsUndoThatMovesItBack()
    {
        using Harness h = WithQueue(Entry("a", current: true), Entry("b"), Entry("c"));
        h.Model.MoveQueueItem(2, 1);
        Assert.Equal(new PlayerCommand.MoveQueueItem(2, 1), h.Player.Last);
        ReportQueue(h, Entry("a", current: true), Entry("c"), Entry("b"));
        Assert.True(h.Toasts.Toast?.HasUndo);
        h.Toasts.Undo();
        Assert.Equal(new PlayerCommand.MoveQueueItem(1, 2), h.Player.Last);
    }

    [Fact]
    public void PlayNextMovesARowRightAfterTheCurrentOne()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a"), Entry("b", current: true), Entry("c"), Entry("d")];
        h.Model.PlayNext(3);
        Assert.Equal(new PlayerCommand.MoveQueueItem(3, 2), h.Player.Last);
        h.Model.PlayNext(0);
        Assert.Equal(new PlayerCommand.MoveQueueItem(0, 1), h.Player.Last);
    }

    [Fact]
    public void PlayNextIsANoOpForTheCurrentOrAlreadyNextRow()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a", current: true), Entry("b")];
        h.Model.PlayNext(0);
        h.Model.PlayNext(1);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void AStaleQueueChangeDoesNotFireTheToast()
    {
        using Harness h = WithQueue(Entry("a", current: true));
        h.Model.Enqueue([Id("x")], playNext: false);
        ReportQueue(h, Entry("a", current: true));
        Assert.Null(h.Toasts.Toast);
    }

    [Fact]
    public void DraggedTrackIdsAreEnqueuedDirectly()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a", current: true)];
        h.Model.Enqueue([new TrackDrag(["x", "y"])], playNext: true);
        Assert.Equal(new PlayerCommand.Enqueue([Id("x"), Id("y")], true), h.Player.Last);
    }

    [Fact]
    public void ADraggedCardIsResolvedToItsTracksFirst()
    {
        using Harness h = new(resolve: target => Task.FromResult(target.PlaylistId == List("PL9") ? "first" : null));
        h.Player.Queue = [Entry("a", current: true)];
        h.Start();
        h.Model.Enqueue([new TrackDrag(PlaylistId: "PL9")], playNext: false);
        h.Settle();
        Assert.Equal(new PlayerCommand.Enqueue([Id("first")], false), h.Player.Last);
    }

    [Fact]
    public void ACardThatResolvesToNothingShowsAnError()
    {
        using Harness h = new(resolve: _ => Task.FromResult<string?>(null));
        h.Model.Enqueue([new TrackDrag(PlaylistId: "PL9")], playNext: false);
        h.Settle();
        Assert.Equal("Couldn't add to the queue", h.Toasts.Message);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void AnUnavailableSongIsNotEnqueued()
    {
        using Harness h = new();
        h.Player.Queue = [Entry("a", current: true)];
        h.Model.Enqueue(Item(Track("u") with { IsAvailable = false }), playNext: false);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void SelectingAChipReloadsTheCurrentSongWithTheChipPlaylist()
    {
        using Harness h = new();
        h.Player.Song = Song("cur");
        h.Model.SelectChip(Chill);
        Assert.Equal(Load("cur", "RDX"), h.Player.Last);
    }

    [Fact]
    public void AToggleDuringAChipReloadCancelsIt()
    {
        using Harness h = new();
        h.Player.Song = Song("cur");
        h.Model.SelectChip(Chill);
        Assert.True(h.Model.IsStarting);
        h.Model.TogglePlay();
        Assert.Equal(new PlayerCommand.Pause(), h.Player.Last);
        Assert.False(h.Model.IsStarting);
    }

    [Fact]
    public void ARefusedChipLeavesTheWaitingTrackAlone()
    {
        using Harness h = new();
        MusicItem clicked = Item(Track("s1"));
        h.Model.Play(clicked);
        h.Model.SelectChip(Chill);
        Assert.Equal(clicked, h.Model.PendingItem);
    }

    [Fact]
    public void RateAllAnnouncesFullSuccess()
    {
        using Harness h = new(signedIn: true, rateVideo: Accept);
        h.Model.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList([Id("a"), Id("b")])));
        h.Settle();
        Assert.Equal(2, h.Model.RowRatings.Count);
        Assert.Equal("Disliked 2 songs", h.Toasts.Message);
    }

    [Fact]
    public void RateAllDoesNothingForAGuest()
    {
        int rated = 0;
        using Harness h = new(rateVideo: (_, _) => Task.FromResult(rated++));
        h.Model.RateAll(Rating.Like, () => Task.FromResult(new RateAllList([Id("a")])));
        h.Settle();
        Assert.Equal(0, rated);
        Assert.Empty(h.Model.RowRatings);
        Assert.Null(h.Toasts.Toast);
    }

    [Fact]
    public void RateAllStopsWhenTheAccountChangesWhileIdsResolve()
    {
        int rated = 0;
        using Harness h = new(signedIn: true, rateVideo: (_, _) => Task.FromResult(rated++));
        TaskCompletionSource<RateAllList> answer = new();
        bool asked = false;
        h.Model.RateAll(Rating.Like, () =>
        {
            asked = true;
            return answer.Task;
        });
        h.Settle();
        Assert.True(asked);
        h.Model.ResetAccountState();
        answer.SetResult(new RateAllList([Id("a"), Id("b")]));
        h.Settle();
        Assert.Equal(0, rated);
        Assert.Null(h.Toasts.Toast);
    }

    [Fact]
    public void DetailsKeepTheLyricsAndRelatedBrowseIds()
    {
        using Harness h = new(watchNext: (_, _) => Task.FromResult(Next("a", lyrics: "MPLYt_a", related: "MPTRt_a")));
        h.Player.Song = Song("a");
        h.LoadDetails(Song("a"));
        Assert.Equal(Id("a"), h.Model.Details?.VideoId);
        Assert.Equal("MPLYt_a", h.Model.Details?.LyricsBrowseId);
        Assert.Equal("MPTRt_a", h.Model.Details?.RelatedBrowseId);
        Assert.False(h.Model.DetailsFailed);
    }

    [Fact]
    public void UnselectableLyricsLeaveDetailsWithoutAnId()
    {
        TaskCompletionSource<WatchNext> answer = new();
        using Harness h = new(watchNext: (_, _) => answer.Task);
        h.Player.Song = Song("a");
        _ = h.Model.LoadDetailsAsync(Song("a"), TestContext.Current.CancellationToken);
        Assert.Null(h.Model.Details);
        answer.SetResult(Next("a", related: "MPTRt_a"));
        h.Settle();
        Assert.NotNull(h.Model.Details);
        Assert.Null(h.Model.Details.LyricsBrowseId);
    }

    [Fact]
    public void LyricsAreUnavailableOnlyForCurrentDetailsWithoutALyricsId()
    {
        using Harness h = new(watchNext: (_, _) => Task.FromResult(Next("a", related: "MPTRt_a")));
        h.Player.Song = Song("a");
        Assert.False(h.Model.IsLyricsUnavailable);
        h.LoadDetails(Song("a"));
        Assert.True(h.Model.IsLyricsUnavailable);
        h.Player.Song = Song("b");
        Assert.False(h.Model.IsLyricsUnavailable);
    }

    [Fact]
    public void ASongChangeBeforeTheResponseLeavesNothingBehind()
    {
        using Harness h = new(watchNext: (_, _) => Task.FromResult(Next("a", lyrics: "x", related: "y")));
        h.Player.Song = Song("b");
        h.LoadDetails(Song("a"));
        Assert.Null(h.Model.Details);
        Assert.False(h.Model.DetailsFailed);
    }

    [Fact]
    public void ASongChangeLoadsDetailsWithoutAnyView()
    {
        List<string> requests = [];
        List<string> albums = [];
        using Harness h = new(watchNext: (target, _) =>
        {
            string id = target.VideoId!.Value.RawValue;
            requests.Add(id);
            return Task.FromResult(Next(id));
        });
        h.Model.AlbumChanged = (videoId, _) => albums.Add(videoId.RawValue);
        h.Start();
        h.Player.Report(Song("a"));
        h.Settle();
        Assert.Equal(Id("a"), h.Model.Details?.VideoId);
        Assert.Equal(["a"], albums);
        Assert.Equal(["a"], requests);
    }

    [Fact]
    public void ANewSongDropsTheEarlierDetailsLoad()
    {
        TaskCompletionSource<WatchNext> first = new();
        using Harness h = new(watchNext: (target, _) =>
            target.VideoId == Id("a") ? first.Task : Task.FromResult(Next(target.VideoId!.Value.RawValue)));
        h.Start();
        h.Player.Report(Song("a"));
        h.Settle();
        h.Player.Report(Song("b"));
        h.Settle();
        Assert.Equal(Id("b"), h.Model.Details?.VideoId);
        first.SetResult(Next("a"));
        h.Settle();
        Assert.Equal(Id("b"), h.Model.Details?.VideoId);
    }

    [Fact]
    public void StoppingThePlayerClearsTheDetails()
    {
        using Harness h = new(watchNext: (target, _) => Task.FromResult(Next(target.VideoId!.Value.RawValue)));
        h.Start();
        h.Player.Report(Song("a"));
        h.Settle();
        Assert.NotNull(h.Model.Details);
        h.Player.Song = null;
        h.Emit(new PlaybackEvent.Stopped());
        Assert.Null(h.Model.Details);
        Assert.False(h.Model.DetailsFailed);
    }

    [Fact]
    public void AFailedNextSetsTheFlagAndTheNextLoadClearsIt()
    {
        bool fails = true;
        using Harness h = new(watchNext: (_, _) =>
            fails ? throw new RemoteException(RemoteFailure.Transient) : Task.FromResult(Next("a", lyrics: "x", related: "y")));
        h.Player.Song = Song("a");
        h.LoadDetails(Song("a"));
        Assert.True(h.Model.DetailsFailed);
        Assert.Null(h.Model.Details);
        fails = false;
        h.LoadDetails(Song("a"));
        Assert.False(h.Model.DetailsFailed);
        Assert.NotNull(h.Model.Details);
    }

    private static Func<VideoId, Rating, Task> Accept { get; } = (_, _) => Task.CompletedTask;

    private static Func<VideoId, Rating, Task> Record(List<(VideoId, Rating)> rated) => (id, rating) =>
    {
        rated.Add((id, rating));
        return Task.CompletedTask;
    };

    private static EquatableList<VideoId> Ids(int count) => [.. Enumerable.Range(0, count).Select(i => Id($"v{i}"))];

    private static Harness WithQueue(params QueueEntry[] queue)
    {
        Harness h = new();
        h.Player.Queue = queue;
        return h.Start();
    }

    private static void ReportQueue(Harness h, params QueueEntry[] queue)
    {
        h.Player.ReportQueue(queue);
        h.Settle();
    }
}
