using System.Text;
using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class WatchNextParserTests
{
    [Fact]
    public void PodcastEpisodeRowsNeverEnterTheQueue()
    {
        const string config = "\"watchEndpointMusicSupportedConfigs\":{\"watchEndpointMusicConfig\":{\"musicVideoType\":\"MUSIC_VIDEO_TYPE_PODCAST_EPISODE\"}}";
        JsonNode row = JsonNode.Parse(
            $"{{\"title\":{{\"runs\":[{{\"text\":\"Ep\"}}]}},\"navigationEndpoint\":{{\"watchEndpoint\":{{\"videoId\":\"ep\",{config}}}}}}}")!;
        Assert.Null(ItemParser.QueueItem(row));
    }

    [Fact]
    public void RadioHasItemsCurrentMarkerChipsAndSource()
    {
        WatchNext next = WatchNextParser.Parse(Fixture.Json("next-radio"));
        Assert.Equal(["Airbag", "Let Down", "505"], next.Queue.Items.Select(i => i.Song.Title));
        Assert.Equal([true, false, false], next.Queue.Items.Select(i => i.IsCurrent));
        Assert.Equal(TimeSpan.FromSeconds(288), next.Queue.Items[0].Song.Duration);
        Assert.Equal(["Radiohead"], next.Queue.Items[0].Song.Artists.Select(a => a.Name));
        Assert.Equal("OK Computer", next.Queue.Items[0].Song.Album?.Name);
        Assert.All(next.Queue.Items, item => Assert.Null(item.Counterpart));
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", next.Queue.Continuation);
        Assert.Equal("Airbag Mix", next.PlayingFrom);
        Assert.Equal("RDAMVMjNY_wLukVW0", next.PlaylistId);
        Assert.Equal("All", next.Chips[0].Title);
        Assert.True(next.Chips[0].IsSelected);
        Assert.All(next.Chips, chip =>
        {
            Assert.NotNull(chip.WatchTarget?.PlaylistId);
            Assert.Null(chip.Target);
        });
        Assert.Null(next.Automix);
    }

    [Fact]
    public void CurrentItemIsTheSelectedOneNotTheFirst()
    {
        JsonNode root = Fixture.Json("next-radio");
        Selecting("Let Down", root);
        WatchNext next = WatchNextParser.Parse(root);
        Assert.Equal([false, true, false], next.Queue.Items.Select(i => i.IsCurrent));
    }

    private static void Selecting(string title, JsonNode node)
    {
        if (node is JsonObject obj)
        {
            if (obj["playlistPanelVideoRenderer"] is JsonObject renderer)
            {
                renderer["selected"] = InnerTubeJson.Text(renderer.Get("title")) == title;
            }

            foreach (KeyValuePair<string, JsonNode?> kvp in obj)
            {
                if (kvp.Value is not null)
                {
                    Selecting(title, kvp.Value);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                if (item is not null)
                {
                    Selecting(title, item);
                }
            }
        }
    }

    [Fact]
    public void TabsAreFoundByPageType()
    {
        WatchNext next = WatchNextParser.Parse(Fixture.Json("next-radio"));
        Assert.True(next.LyricsBrowseId?.StartsWith("MPLY", StringComparison.Ordinal));
        Assert.True(next.RelatedBrowseId?.StartsWith("MPTR", StringComparison.Ordinal));
    }

    [Fact]
    public void AlbumQueueHasAutomixAndNoChips()
    {
        WatchNext next = WatchNextParser.Parse(Fixture.Json("next-album"));
        Assert.Equal(2, next.Queue.Items.Count);
        Assert.Null(next.Queue.Continuation);
        Assert.Empty(next.Chips);
        Assert.Equal("OK Computer", next.PlayingFrom);
        Assert.True(next.Automix?.PlaylistId?.RawValue.StartsWith("RDAMPL", StringComparison.Ordinal));
        Assert.NotNull(next.Automix?.Params);
    }

    [Fact]
    public void UnselectableLyricsTabHasNoLyricsId()
    {
        WatchNext next = WatchNextParser.Parse(Fixture.Json("next-no-lyrics"));
        Assert.Null(next.LyricsBrowseId);
        Assert.NotNull(next.RelatedBrowseId);
    }

    [Fact]
    public void CounterpartIsParsedFromTheWrapper()
    {
        var items = WatchNextParser.Parse(Fixture.Json("next-counterpart")).Queue.Items;
        Assert.Equal(2, items.Count);
        Assert.False(items[0].Song.IsVideo);
        Assert.True(items[0].Counterpart?.IsVideo);
        Assert.Equal("PLACEHOLDERVID", items[0].Counterpart?.VideoId.RawValue);
        Assert.Null(items[1].Counterpart);
    }

    [Fact]
    public void ContinuationPagesTheQueue()
    {
        Page<QueueItem> page = WatchNextParser.ParseContinuation(Fixture.Json("next-continuation"));
        Assert.Equal(2, page.Items.Count);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", page.Continuation);
    }

    [Fact]
    public void UnplayableRowsAreSkipped()
    {
        string text = Encoding.UTF8.GetString(Fixture.Data("next-radio"))
            .Replace("\"selected\": true,", "\"selected\": true, \"unplayableText\": {\"runs\": [{\"text\": \"x\"}]},", StringComparison.Ordinal);
        WatchNext next = WatchNextParser.Parse(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(text)));
        Assert.Equal(["Let Down", "505"], next.Queue.Items.Select(i => i.Song.Title));
    }

    [Fact]
    public void UnknownRootIsUnexpected()
    {
        InnerTubeException nextEx = Assert.Throws<InnerTubeException>(() => WatchNextParser.Parse(new JsonObject()));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, nextEx.Kind);

        InnerTubeException contEx = Assert.Throws<InnerTubeException>(() => WatchNextParser.ParseContinuation(new JsonObject()));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, contEx.Kind);
    }
}
