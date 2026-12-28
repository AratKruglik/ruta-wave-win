using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses album pages (<c>MPREb_…</c>).
/// </summary>
internal static partial class AlbumParser
{
    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex YearRegex();

    internal static AlbumPage Parse(JsonNode json)
    {
        if (json is not JsonObject root || !root.ContainsKey("contents"))
        {
            throw InnerTubeException.NotAvailable();
        }

        JsonNode? renderer = json.TwoColumnHeader();
        PageHeader? header = renderer is not null ? PageHeaderParser.ParseResponsive(renderer) : null;
        if (renderer is null || header is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        List<string> subtitleParts = (renderer.Get("subtitle").Get("runs").AsArrayOrNull() ?? [])
            .Select(static r => r.Get("text").AsString())
            .Where(static s => s is not null)
            .Select(static s => s!)
            .ToList();

        JsonArray? sections = json.TwoColumnSections().Get("contents").AsArrayOrNull();
        JsonArray? rows = null;
        List<JsonNode> shelfBlocks = [];
        if (sections is not null)
        {
            foreach (JsonNode? section in sections)
            {
                if (section is null)
                {
                    continue;
                }

                if (section.Get("musicShelfRenderer") is JsonNode musicShelf)
                {
                    rows ??= musicShelf.Get("contents").AsArrayOrNull();
                }
                else
                {
                    shelfBlocks.Add(section);
                }
            }
        }

        List<AlbumTrack> tracks = Blocks.ParseBlocks(rows, static row =>
        {
            Track? track = ItemParser.Song(row);
            if (track is null)
            {
                return null;
            }

            string? numberText = InnerTubeJson.Text(row.Get("musicResponsiveListItemRenderer").Get("index"));
            int? number = numberText is not null && int.TryParse(numberText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : null;
            return new AlbumTrack(number, track);
        });

        return new AlbumPage(
            Header: header,
            Type: subtitleParts.Count > 0 ? subtitleParts[0] : null,
            Year: subtitleParts.FirstOrDefault(static s => YearRegex().IsMatch(s)),
            AudioPlaylistId: header.Play?.PlaylistId,
            Tracks: new EquatableList<AlbumTrack>(tracks),
            Shelves: new EquatableList<Shelf>(Blocks.ParseBlocks(shelfBlocks, ItemParser.Section)));
    }
}
