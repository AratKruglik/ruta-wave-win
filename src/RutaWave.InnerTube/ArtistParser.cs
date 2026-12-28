using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses artist and podcast channel (<c>UC…</c>) pages.
/// </summary>
internal static class ArtistParser
{
    internal static ArtistPage Parse(JsonNode json)
    {
        if (json is not JsonObject root || !root.ContainsKey("contents"))
        {
            throw InnerTubeException.NotAvailable();
        }

        JsonNode? header = json.Get("header").Get("musicImmersiveHeaderRenderer")
            ?? json.Get("header").Get("musicVisualHeaderRenderer");
        string? name = InnerTubeJson.Text(header.Get("title"));
        JsonNode? list = json.SectionList();
        if (header is null || name is null || list is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        JsonNode? subscribe = header.Get("subscriptionButton").Get("subscribeButtonRenderer");
        JsonArray? blocks = list.Get("contents").AsArrayOrNull();
        JsonNode? about = null;
        List<JsonNode> shelfBlocks = [];
        if (blocks is not null)
        {
            foreach (JsonNode? block in blocks)
            {
                if (block is null)
                {
                    continue;
                }

                if (block.Get("musicDescriptionShelfRenderer") is JsonNode desc)
                {
                    about ??= desc;
                }
                else
                {
                    shelfBlocks.Add(block);
                }
            }
        }

        ChannelId? channelId = subscribe.Get("channelId").AsString() is string rawChannel
            && ChannelId.TryCreate(rawChannel, out ChannelId parsedChannel)
            ? parsedChannel
            : null;

        return new ArtistPage(
            Name: name,
            ThumbnailUrl: InnerTubeJson.LastThumbnailUri(header.Get("thumbnail").Get("musicThumbnailRenderer").Get("thumbnail")),
            SubscriberCountText: InnerTubeJson.Text(subscribe.Get("longSubscriberCountText")),
            IsSubscribed: subscribe.Get("subscribed").AsBool(),
            ChannelId: channelId,
            Shuffle: ItemParser.WatchTargetOf(header.Get("playButton").Get("buttonRenderer").Get("navigationEndpoint")),
            Radio: ItemParser.WatchTargetOf(header.Get("startRadioButton").Get("buttonRenderer").Get("navigationEndpoint")),
            Shelves: new EquatableList<Shelf>(Blocks.ParseBlocks(shelfBlocks, ItemParser.Section)),
            Description: InnerTubeJson.Text(about.Get("description")) ?? InnerTubeJson.Text(header.Get("description")),
            ViewCountText: InnerTubeJson.Text(about.Get("subheader")));
    }
}
