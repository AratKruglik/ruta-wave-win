using System.Globalization;
using System.Text;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Navigation;

/// <summary>
/// What a <c>rutawave://</c> or <c>https://music.youtube.com/…</c> link asks for. Links are untrusted input, so
/// anything that is not a known path, or fails an ID check, is <see langword="null"/>.
/// </summary>
public abstract record MusicLink
{
    private const string WebHost = "music.youtube.com";
    private const int MaxQueryLength = 200;
    private const int YouTubeVideoIdLength = 11;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private MusicLink() { }

    public sealed record SectionLink(SidebarSection Section) : MusicLink;
    public sealed record RouteLink(Route Route) : MusicLink;
    public sealed record PlayLink(WatchTarget Target) : MusicLink;
    public sealed record BrowserLink(Uri Url) : MusicLink;

    /// <summary>
    /// Reads the link as it was written: <see cref="Uri"/> would resolve dot segments and unescape the path before
    /// the checks, so callers holding one pass its <see cref="Uri.OriginalString"/>.
    /// </summary>
    public static MusicLink? Parse(string? link)
    {
        if (link is null)
        {
            return null;
        }

        string withoutFragment = link.Split('#', 2)[0];
        string[] parts = withoutFragment.Split('?', 2);
        return Segments(parts[0]) is { } segments ? Link(segments, Query(parts.Length == 2 ? parts[1] : "")) : null;
    }

    private static List<string>? Segments(string link)
    {
        int colon = link.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            return null;
        }

        string scheme = link[..colon];
        string path = link[(colon + 1)..];
        string host = "";
        if (path.StartsWith("//", StringComparison.Ordinal))
        {
            int end = path.IndexOf('/', 2);
            host = end < 0 ? path[2..] : path[2..end];
            path = end < 0 ? "" : path[end..];
        }

        if (scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            // An exact match also refuses a user name, a password and a port.
            if (!host.Equals(WebHost, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }
        else if (scheme.Equals("rutawave", StringComparison.OrdinalIgnoreCase))
        {
            if (host.AsSpan().ContainsAny('@', ':'))
            {
                return null;
            }

            path = host + "/" + path;
        }
        else
        {
            return null;
        }

        List<string> segments = [];
        foreach (string raw in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Decoded(raw) is not { } segment)
            {
                return null;
            }

            segments.Add(segment);
        }

        return segments;
    }

    /// <summary>The first value of a repeated parameter wins; an undecodable parameter is skipped.</summary>
    private static Dictionary<string, string> Query(string query)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        foreach (string item in query.Split('&'))
        {
            string[] pair = item.Split('=', 2);
            // Form encoding: a literal `+` is a space, while `%2B` stays a plus, so replace before decoding.
            string value = pair.Length == 2 ? pair[1].Replace('+', ' ') : "";
            if (Decoded(pair[0]) is { } name && Decoded(value) is { } decoded)
            {
                values.TryAdd(name, decoded);
            }
        }

        return values;
    }

    /// <summary><see langword="null"/> for a broken escape or bytes that are not UTF-8, which <see cref="Uri.UnescapeDataString(string)"/> lets through.</summary>
    private static string? Decoded(string text)
    {
        if (!text.Contains('%', StringComparison.Ordinal))
        {
            return text;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        List<byte> bytes = new(utf8.Length);
        for (int i = 0; i < utf8.Length; i++)
        {
            if (utf8[i] != '%')
            {
                bytes.Add(utf8[i]);
                continue;
            }

            if (i + 2 >= utf8.Length || !char.IsAsciiHexDigit((char)utf8[i + 1]) || !char.IsAsciiHexDigit((char)utf8[i + 2]))
            {
                return null;
            }

            bytes.Add(byte.Parse(utf8.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
            i += 2;
        }

        try
        {
            return StrictUtf8.GetString([.. bytes]);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static MusicLink? Link(List<string> segments, Dictionary<string, string> query) => segments switch
    {
        [] => new SectionLink(SidebarSection.Home),
        ["explore"] => new SectionLink(SidebarSection.Explore),
        ["library"] => new SectionLink(SidebarSection.Library),
        ["history"] => new RouteLink(new Route.History()),
        ["new_releases"] => new RouteLink(new Route.Explore(new ExploreRoute.NewReleases())),
        ["charts"] => new RouteLink(new Route.Explore(new ExploreRoute.Charts())),
        ["moods_and_genres"] => new RouteLink(new Route.Explore(new ExploreRoute.Moods())),
        ["watch"] => Watch(query.GetValueOrDefault("v"), query.GetValueOrDefault("list")),
        ["playlist"] => Playlist(query.GetValueOrDefault("list")),
        ["browse", var id] when BrowseId.TryCreate(id, out _) => Browse(id),
        ["channel", var id] when ChannelId.TryCreate(id, out _) && id.StartsWith("UC", StringComparison.Ordinal) =>
            new RouteLink(new Route.Artist(id)),
        ["podcast", var id] when BrowseId.TryCreate(id, out _) => Podcast(id),
        ["search"] => Search(query.GetValueOrDefault("q")),
        _ => null,
    };

    private static PlayLink? Watch(string? video, string? list)
    {
        if (!VideoId.TryCreate(video, out VideoId videoId))
        {
            return null;
        }

        if (list is null)
        {
            return new PlayLink(new WatchTarget(videoId));
        }

        return PlaylistId.TryCreate(list, out PlaylistId playlistId) ? new PlayLink(new WatchTarget(videoId, playlistId)) : null;
    }

    private static MusicLink? Playlist(string? list)
    {
        if (!PlaylistId.TryCreate(list, out PlaylistId id))
        {
            return null;
        }

        string browseId = "VL" + id.RawValue;
        if (browseId == BrowseTarget.EpisodesForLater.BrowseId)
        {
            return new SectionLink(SidebarSection.Podcasts);
        }

        return id.RawValue.StartsWith("RD", StringComparison.Ordinal)
            ? new PlayLink(new WatchTarget(PlaylistId: id))
            : new RouteLink(new Route.Playlist(browseId));
    }

    private static MusicLink? Browse(string id)
    {
        if (Episode.VideoIdFromBrowseId(id) is { RawValue.Length: YouTubeVideoIdLength } videoId)
        {
            return new PlayLink(new WatchTarget(videoId));
        }

        if (id.StartsWith("MPED", StringComparison.Ordinal))
        {
            return null;
        }

        if (id == BrowseTarget.EpisodesForLater.BrowseId || id == BrowseRouting.LibraryPodcasts.BrowseId
            || id == BrowseTarget.PodcastChannels.BrowseId)
        {
            return new SectionLink(SidebarSection.Podcasts);
        }

        return new BrowseTarget(id).ToRoute() is var route and not Route.More ? new RouteLink(route) : null;
    }

    /// <summary>
    /// The <c>podcast/&lt;id&gt;</c> shape is unverified: a show, its <c>PL…</c> playlist id or an episode's video id;
    /// anything else opens in the browser.
    /// </summary>
    private static MusicLink Podcast(string id)
    {
        if (id.StartsWith("MPSP", StringComparison.Ordinal))
        {
            return new RouteLink(new Route.Podcast(id));
        }

        if (id.StartsWith("PL", StringComparison.Ordinal))
        {
            string showId = "MPSP" + id;
            return BrowseId.TryCreate(showId, out _) ? new RouteLink(new Route.Podcast(showId)) : InBrowser(id);
        }

        return id.Length == YouTubeVideoIdLength && VideoId.TryCreate(id, out VideoId videoId)
            ? new PlayLink(new WatchTarget(videoId))
            : InBrowser(id);

        static BrowserLink InBrowser(string id) => new(new Uri($"https://{WebHost}/podcast/{id}"));
    }

    private static RouteLink? Search(string? text)
    {
        // Format scalars (bidi overrides, zero-width) can disguise a query; scalar count bounds combining-mark runs.
        StringBuilder stripped = new();
        foreach (Rune rune in (text ?? "").EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format))
            {
                stripped.Append(rune);
            }
        }

        string cleaned = stripped.ToString().Trim();
        return cleaned.EnumerateRunes().Count() is >= 1 and <= MaxQueryLength
            ? new RouteLink(new Route.Search(cleaned, null))
            : null;
    }
}
