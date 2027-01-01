using System.Text.Encodings.Web;
using System.Text.Json;
using RutaWave.AppSettings;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Navigation;

/// <summary>
/// What survives a relaunch: the section and each section's back stack. History and the player page do not.
/// The JSON is the one the macOS app writes. Equal states give equal bytes, so compare <see cref="ToJson"/>.
/// </summary>
public sealed record NavigationSnapshot(
    SidebarSection Section,
    IReadOnlyDictionary<SidebarSection, EquatableList<Route>> Paths,
    bool IsSignedIn,
    int Version = NavigationSnapshot.CurrentVersion)
{
    public const int CurrentVersion = 1;

    // The bytes go to the settings file, never into HTML, so Cyrillic queries need no escapes.
    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public byte[] ToJson()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            writer.WritePropertyName("section");
            WriteCase(writer, Section.Preference());
            writer.WriteBoolean("isSignedIn", IsSignedIn);
            // A Swift dictionary with enum keys is an array of alternating keys and values.
            writer.WriteStartArray("paths");
            foreach (SidebarSection section in SidebarSections.All)
            {
                if (Paths.TryGetValue(section, out EquatableList<Route> path))
                {
                    WriteCase(writer, section.Preference());
                    writer.WriteStartArray();
                    foreach (Route route in path)
                    {
                        Write(writer, route);
                    }

                    writer.WriteEndArray();
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary><see langword="null"/> for anything unreadable or over <see cref="Preferences.MaxNavigationStateBytes"/>.</summary>
    public static NavigationSnapshot? FromJson(byte[]? json)
    {
        if (json is null || json.Length > Preferences.MaxNavigationStateBytes)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            return new NavigationSnapshot(
                ReadSection(root.GetProperty("section")), ReadPaths(root.GetProperty("paths")),
                root.GetProperty("isSignedIn").GetBoolean(), root.GetProperty("version").GetInt32());
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static void Write(Utf8JsonWriter writer, Route route)
    {
        switch (route)
        {
            case Route.Explore(var page):
                writer.WriteStartObject();
                writer.WriteStartObject("explore");
                writer.WritePropertyName("_0");
                Write(writer, page);
                writer.WriteEndObject();
                writer.WriteEndObject();
                break;
            case Route.Library(var section):
                WriteCase(writer, "library", ("section", section));
                break;
            case Route.Search(var query, var filter):
                WriteCase(writer, "search", ("query", query), ("filter", filter));
                break;
            case Route.Album(var browseId, var parameters):
                WriteCase(writer, "album", ("browseId", browseId), ("params", parameters));
                break;
            case Route.Artist(var channelId):
                WriteCase(writer, "artist", ("channelId", channelId));
                break;
            case Route.Playlist(var browseId):
                WriteCase(writer, "playlist", ("browseId", browseId));
                break;
            case Route.Podcast(var browseId):
                WriteCase(writer, "podcast", ("browseId", browseId));
                break;
            case Route.More(var browseId, var parameters):
                WriteCase(writer, "more", ("browseId", browseId), ("params", parameters));
                break;
            case Route.History:
                WriteCase(writer, "history");
                break;
            default:
                throw new InvalidOperationException($"No JSON for {route.GetType().Name}.");
        }
    }

    private static void Write(Utf8JsonWriter writer, ExploreRoute page)
    {
        switch (page)
        {
            case ExploreRoute.NewReleases:
                WriteCase(writer, "newReleases");
                break;
            case ExploreRoute.Charts:
                WriteCase(writer, "charts");
                break;
            case ExploreRoute.Moods:
                WriteCase(writer, "moods");
                break;
            case ExploreRoute.Mood(var parameters):
                WriteCase(writer, "mood", ("params", parameters));
                break;
            default:
                throw new InvalidOperationException($"No JSON for {page.GetType().Name}.");
        }
    }

    private static void WriteCase(Utf8JsonWriter writer, string name, params ReadOnlySpan<(string Name, string? Value)> values)
    {
        writer.WriteStartObject();
        writer.WriteStartObject(name);
        foreach ((string key, string? value) in values)
        {
            if (value is not null)
            {
                writer.WriteString(key, value);
            }
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static Dictionary<SidebarSection, EquatableList<Route>> ReadPaths(JsonElement element)
    {
        Dictionary<SidebarSection, EquatableList<Route>> paths = [];
        foreach (JsonElement[] pair in element.EnumerateArray().Chunk(2))
        {
            if (pair.Length != 2)
            {
                throw new JsonException("A section without its path.");
            }

            paths[ReadSection(pair[0])] = [.. pair[1].EnumerateArray().Select(ReadRoute)];
        }

        return paths;
    }

    private static SidebarSection ReadSection(JsonElement element) =>
        SidebarSections.FromPreference(ReadCase(element).Name) ?? throw new JsonException("Unknown section.");

    private static Route ReadRoute(JsonElement element)
    {
        (string name, JsonElement values) = ReadCase(element);
        return name switch
        {
            "explore" => new Route.Explore(ReadExploreRoute(values.GetProperty("_0"))),
            "library" => new Route.Library(Optional(values, "section")),
            "search" => new Route.Search(Required(values, "query"), Optional(values, "filter")),
            "album" => new Route.Album(Required(values, "browseId"), Optional(values, "params")),
            "artist" => new Route.Artist(Required(values, "channelId")),
            "playlist" => new Route.Playlist(Required(values, "browseId")),
            "podcast" => new Route.Podcast(Required(values, "browseId")),
            "more" => new Route.More(Required(values, "browseId"), Optional(values, "params")),
            "history" => new Route.History(),
            _ => throw new JsonException("Unknown route."),
        };
    }

    private static ExploreRoute ReadExploreRoute(JsonElement element)
    {
        (string name, JsonElement values) = ReadCase(element);
        return name switch
        {
            "newReleases" => new ExploreRoute.NewReleases(),
            "charts" => new ExploreRoute.Charts(),
            "moods" => new ExploreRoute.Moods(),
            "mood" => new ExploreRoute.Mood(Required(values, "params")),
            _ => throw new JsonException("Unknown explore page."),
        };
    }

    /// <summary>A Swift enum case is an object with one property: the case name, holding its values.</summary>
    private static (string Name, JsonElement Values) ReadCase(JsonElement element)
    {
        JsonProperty property = element.EnumerateObject().Single();
        return (property.Name, property.Value);
    }

    private static string Required(JsonElement values, string name) =>
        Optional(values, name) ?? throw new JsonException($"Missing {name}.");

    private static string? Optional(JsonElement values, string name) =>
        values.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;
}
