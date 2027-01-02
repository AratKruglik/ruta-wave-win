using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>AC-15 needs the macOS <c>SidebarModel</c> and comes with it.</summary>
public sealed class QueueLimitsAcceptanceTests
{
    /// <summary>AC-17</summary>
    [Fact]
    public void ASelectionOver200QueuesTheFirst200AndSaysSo()
    {
        using Harness h = new(signedIn: true);
        h.Player.Queue = [Entry("playing", current: true)];
        h.Start();
        VideoId[] ids = [.. Enumerable.Range(0, 350).Select(i => Id($"v{i}"))];
        h.Model.Enqueue(ids, playNext: false);
        Assert.Equal([[.. ids.Take(200)]], h.Player.Enqueued);
        h.Player.ReportQueue([Entry("playing", current: true), .. ids.Take(200).Select(id => Entry(id.RawValue))]);
        h.Settle();
        Assert.Equal("Added the first 200 of 350 songs to the queue", h.Toasts.Message);
        h.Toasts.Undo();
        Assert.Equal(200, h.Player.Count<PlayerCommand.RemoveQueueItem>());
    }

    /// <summary>AC-21</summary>
    [Fact]
    public void AnAlbumWhoseSongsArriveDuringAnAdSaysItCouldNotBeAdded()
    {
        FakePlayer? player = null;
        using Harness h = new(signedIn: true, resolveAll: _ =>
        {
            player!.IsAd = true;
            return Task.FromResult<IReadOnlyList<VideoId>>([Id("a"), Id("b")]);
        });
        player = h.Player;
        player.Queue = [Entry("playing", current: true)];
        h.Start();
        h.Model.Enqueue(Album(new WatchTarget(PlaylistId: List("OLAK1"))), playNext: false);
        h.Settle();
        Assert.Equal("Couldn't add to the queue", h.Toasts.Message);
        Assert.Empty(player.Enqueued);
    }
}
