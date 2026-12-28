using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Shared header parser and two-column browse helpers for album, playlist and podcast pages.
/// </summary>
internal static class PageHeaderParser
{
    /// <summary>An own playlist wraps the header in <c>musicEditablePlaylistDetailHeaderRenderer</c>.</summary>
    internal static JsonNode? TwoColumnFirstItem(this JsonNode? json) =>
        json.Get("contents")
            .Get("twoColumnBrowseResultsRenderer")
            .Get("tabs").At(0)
            .Get("tabRenderer")
            .Get("content")
            .Get("sectionListRenderer")
            .Get("contents").At(0);

    internal static JsonNode? TwoColumnHeader(this JsonNode? json)
    {
        JsonNode? first = json.TwoColumnFirstItem();
        return first.Get("musicResponsiveHeaderRenderer")
            ?? first.Get("musicEditablePlaylistDetailHeaderRenderer").Get("header").Get("musicResponsiveHeaderRenderer");
    }

    internal static JsonNode? TwoColumnSections(this JsonNode? json) =>
        json.Get("contents")
            .Get("twoColumnBrowseResultsRenderer")
            .Get("secondaryContents")
            .Get("sectionListRenderer");

    internal static PageHeader? ParseResponsive(JsonNode header)
    {
        string? title = InnerTubeJson.Text(header.Get("title"));
        if (title is null)
        {
            return null;
        }

        JsonArray? buttons = header.Get("buttons").AsArrayOrNull();
        List<JsonNode> menu = [];
        WatchTarget? play = null;
        bool isSaved = false;

        if (buttons is not null)
        {
            foreach (JsonNode? button in buttons)
            {
                if (play is null
                    && button.Get("musicPlayButtonRenderer").Get("playNavigationEndpoint") is JsonNode playEndpoint)
                {
                    play = ItemParser.WatchTargetOf(playEndpoint);
                }

                if (!isSaved
                    && button.Get("toggleButtonRenderer") is JsonNode toggle
                    && toggle.Get("defaultIcon").Get("iconType").AsString() == "BOOKMARK_BORDER"
                    && toggle.Get("isToggled").AsBool() == true)
                {
                    isSaved = true;
                }

                if (button.Get("menuRenderer").Get("items").AsArrayOrNull() is JsonArray items)
                {
                    foreach (JsonNode? item in items)
                    {
                        if (item.Get("menuNavigationItemRenderer") is JsonNode navItem)
                        {
                            menu.Add(navItem);
                        }
                    }
                }
            }
        }

        WatchTarget? MenuTarget(string icon)
        {
            foreach (JsonNode item in menu)
            {
                if (item.Get("icon").Get("iconType").AsString() == icon)
                {
                    return ItemParser.WatchTargetOf(item.Get("navigationEndpoint"));
                }
            }

            return null;
        }

        EquatableList<ItemRef> artists = ItemParser.Refs(header.Get("straplineTextOne").Get("runs").AsArrayOrNull() ?? []).Artists;
        if (artists.Count == 0
            && header.Get("facepile").Get("avatarStackViewModel") is JsonNode owner
            && owner.Get("text").Get("content").AsString() is string ownerName)
        {
            string? link = owner.Get("rendererContext")
                .Get("commandContext")
                .Get("onTap")
                .Get("innertubeCommand")
                .Get("browseEndpoint")
                .Get("browseId").AsString();
            artists = new EquatableList<ItemRef>([new ItemRef(ownerName, link)]);
        }

        return new PageHeader(
            Title: title,
            Subtitle: InnerTubeJson.Text(header.Get("subtitle")),
            SecondSubtitle: InnerTubeJson.Text(header.Get("secondSubtitle")),
            Description: InnerTubeJson.Text(header.Get("description").Get("musicDescriptionShelfRenderer").Get("description")),
            ThumbnailUrl: InnerTubeJson.LastThumbnailUri(ItemParser.Thumbnail(header.Get("thumbnail"))),
            Artists: artists,
            Play: play,
            Shuffle: MenuTarget("MUSIC_SHUFFLE"),
            Radio: MenuTarget("MIX"),
            IsExplicit: ItemParser.IsExplicit(header),
            IsSaved: isSaved);
    }
}
