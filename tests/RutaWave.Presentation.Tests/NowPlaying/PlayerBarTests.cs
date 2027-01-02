using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.NowPlaying;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>What the bar shows and when its views are told. Windows only: on the Mac SwiftUI observes the model and the player.</summary>
public sealed class PlayerBarTests
{
    private static readonly ItemRef Artist = new("Okean Elzy", "UC1");
    private static readonly ItemRef Guest = new("Jamala", "UC2");
    private static readonly ItemRef Album1 = new("Gloria", "MPREb1");

    private static Harness WithDetails(EquatableList<ItemRef> artists, ItemRef? album)
    {
        WatchNext next = Next("a");
        Track track = Track("a") with { Artists = artists, Album = album };
        Harness h = new(watchNext: (_, _) => Task.FromResult(
            next with { Queue = new Page<QueueItem>([new QueueItem(track, true, null)], null) }));
        h.Player.Song = Song("a") with { Album = "Gloria" };
        h.LoadDetails(h.Player.Song);
        return h;
    }

    private static string Subtitle(Harness h) =>
        string.Concat(PlayerBarContent.Of(h.Model).Subtitle.Select(part => part.BrowseId is null ? part.Name : $"[{part.Name}]"));

    [Fact]
    public void TheSubtitleIsPlainTextUntilTheDetailsAreIn()
    {
        using Harness h = new();
        h.Player.Song = Song("a") with { Album = "Gloria" };
        Assert.Equal("A • Gloria", Subtitle(h));
        h.Player.Song = Song("a");
        Assert.Equal("A", Subtitle(h));
    }

    [Fact]
    public void TheSubtitleLinksEveryArtistAndTheAlbum()
    {
        using Harness h = WithDetails([Artist, Guest], Album1);
        Assert.Equal("[Okean Elzy], [Jamala] • [Gloria]", Subtitle(h));
    }

    [Fact]
    public void DetailsWithoutArtistsKeepThePlayersArtist()
    {
        using Harness h = WithDetails([], Album1);
        Assert.Equal("A • [Gloria]", Subtitle(h));
    }

    [Fact]
    public void AStartingItemReplacesThePlayingTrack()
    {
        using Harness h = new();
        h.Player.Song = Song("a");
        h.Model.Play(new MusicItem.EpisodeItem(new Episode(Id("e1"), "Episode", Subtitle: "Show")));
        Assert.Equal(new PlayerBarContent("Episode", [new ItemRef("Show", null)], null, IsVideo: true), PlayerBarContent.Of(h.Model));
    }

    [Fact]
    public void AnAdHasNoTitleOfItsOwnAndNoSubtitle()
    {
        using Harness h = new();
        h.Player.Song = Song("a");
        h.Player.IsAd = true;
        Assert.Equal(new PlayerBarContent(null, [], null, IsVideo: false), PlayerBarContent.Of(h.Model));
    }

    [Fact]
    public void ATickTellsTheViewsAboutTheTimeAlone()
    {
        using Harness h = new Harness().Start();
        h.Player.Report(Song("a"));
        h.Settle();
        List<string?> changes = Changes(h);
        h.Player.Elapsed = 3;
        h.Emit(new PlaybackEvent.TimeChanged(3));
        Assert.Equal(["Elapsed"], changes);
    }

    [Fact]
    public void BufferingTellsTheViewsAboutTheSpinner()
    {
        using Harness h = new Harness().Start();
        List<string?> changes = Changes(h);
        h.Player.IsBuffering = true;
        h.Emit(new PlaybackEvent.BufferingChanged(true));
        Assert.Equal(["ShowsSpinner"], changes);
        Assert.True(h.Model.ShowsSpinner);
    }

    [Fact]
    public void AClickTellsTheViewsAtOnce()
    {
        using Harness h = new();
        List<string?> changes = Changes(h);
        h.Model.Play(Item(Track("a")));
        Assert.Equal(["PendingItem", "IsStarting", "ShowsSpinner"], changes);
    }

    [Theory]
    [InlineData(0, VolumeLevel.Silent)]
    [InlineData(0.33, VolumeLevel.Low)]
    [InlineData(0.34, VolumeLevel.Medium)]
    [InlineData(0.66, VolumeLevel.Medium)]
    [InlineData(0.67, VolumeLevel.High)]
    [InlineData(1, VolumeLevel.High)]
    public void TheSpeakerHasFourStates(double volume, VolumeLevel expected) =>
        Assert.Equal(expected, PlayerBarRules.LevelOf(volume));

    [Fact]
    public void TheWheelCountsWholeNotches()
    {
        int pending = 0;
        Assert.Equal(1, PlayerBarRules.WheelSteps(120, ref pending));
        Assert.Equal(-2, PlayerBarRules.WheelSteps(-240, ref pending));
        Assert.Equal(0, PlayerBarRules.WheelSteps(50, ref pending));
        Assert.Equal(0, PlayerBarRules.WheelSteps(50, ref pending));
        Assert.Equal(1, PlayerBarRules.WheelSteps(50, ref pending));
        // Turning back does not have to undo what was left over first.
        Assert.Equal(-1, PlayerBarRules.WheelSteps(-120, ref pending));
    }

    [Fact]
    public void FractionsStayOnTheLine()
    {
        Assert.Equal(0.25, PlayerBarRules.Fraction(50, 200));
        Assert.Equal(0, PlayerBarRules.Fraction(-5, 200));
        Assert.Equal(1, PlayerBarRules.Fraction(500, 200));
        Assert.Equal(1, PlayerBarRules.Fraction(5, 0));
        Assert.Equal(0.5, PlayerBarRules.PlayedFraction(100, 200));
        Assert.Equal(0, PlayerBarRules.PlayedFraction(100, 0));
        Assert.Equal(0, PlayerBarRules.PlayedFraction(double.NaN, 200));
    }

    private static List<string?> Changes(Harness h)
    {
        List<string?> changes = [];
        h.Model.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        return changes;
    }
}
