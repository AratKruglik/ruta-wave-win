using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses the Charts page including the country picker backed by <c>frameworkUpdates</c> form mutations.
/// </summary>
internal static class ChartsParser
{
    internal static ChartsPage Parse(JsonNode json)
    {
        BrowsePage page = BrowseParser.Parse(json);

        // The country code exists only in the form mutations; options reference it by `formItemEntityKey`.
        Dictionary<string, string> codes = new(StringComparer.Ordinal);
        string? selected = null;
        bool selectedFound = false;
        if (json.Get("frameworkUpdates").Get("entityBatchUpdate").Get("mutations").AsArrayOrNull() is JsonArray mutations)
        {
            foreach (JsonNode? mutation in mutations)
            {
                JsonNode? choice = mutation.Get("payload").Get("musicFormBooleanChoice");
                if (choice is null)
                {
                    continue;
                }

                string? id = choice.Get("id").AsString();
                string? opaqueToken = choice.Get("opaqueToken").AsString();
                if (id is not null && opaqueToken is not null)
                {
                    codes.TryAdd(id, opaqueToken);
                }

                if (!selectedFound && choice.Get("selected").AsBool() == true)
                {
                    selectedFound = true;
                    selected = opaqueToken;
                }
            }
        }

        JsonArray? options = null;
        if (json.SectionList().Get("contents").AsArrayOrNull() is JsonArray contents)
        {
            foreach (JsonNode? block in contents)
            {
                JsonArray? candidate = block.Get("musicShelfRenderer")
                    .Get("subheaders").At(0)
                    .Get("musicSideAlignedItemRenderer")
                    .Get("startItems").At(0)
                    .Get("musicSortFilterButtonRenderer")
                    .Get("menu")
                    .Get("musicMultiSelectMenuRenderer")
                    .Get("options").AsArrayOrNull();
                if (candidate is not null)
                {
                    options = candidate;
                    break;
                }
            }
        }

        List<ChartCountry> countries = [];
        if (options is not null)
        {
            foreach (JsonNode? option in options)
            {
                JsonNode? renderer = option.Get("musicMultiSelectMenuItemRenderer");
                string? key = renderer.Get("formItemEntityKey").AsString();
                string? name = InnerTubeJson.Text(renderer.Get("title"));
                if (key is not null && name is not null && codes.TryGetValue(key, out string? code))
                {
                    countries.Add(new ChartCountry(code, name));
                }
            }
        }

        return new ChartsPage(page, new EquatableList<ChartCountry>(countries), selected);
    }
}
