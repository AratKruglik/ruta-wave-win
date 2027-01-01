using RutaWave.Presentation.Localization;

namespace RutaWave.Presentation.Navigation;

/// <summary>A page pushed on a section's stack.</summary>
public abstract record Route
{
    public const string LikedMusicBrowseId = "VLLM";

    private Route() { }

    public sealed record Explore(ExploreRoute Page) : Route;
    public sealed record Library(string? Section) : Route;
    public sealed record Search(string Query, string? Filter) : Route;
    public sealed record Album(string BrowseId, string? Params = null) : Route;
    public sealed record Artist(string ChannelId) : Route;
    public sealed record Playlist(string BrowseId) : Route;
    public sealed record Podcast(string BrowseId) : Route;
    public sealed record More(string BrowseId, string? Params) : Route;
    public sealed record History : Route;

    /// <summary>
    /// Dropped on sign-out; every playlist counts because an unlisted one loads for anyone holding its ID,
    /// and a search carries the account's own results.
    /// </summary>
    public bool RequiresAccount => this is Library or History or Playlist or More or Search;

    /// <summary>A <see cref="StringKeys"/> key.</summary>
    public string TitleKey => this switch
    {
        Explore { Page: ExploreRoute.NewReleases } => StringKeys.NewReleases,
        Explore { Page: ExploreRoute.Charts } => StringKeys.Charts,
        Explore => StringKeys.MoodsGenres,
        Library => StringKeys.Library,
        Search => StringKeys.Search,
        Album => StringKeys.Album,
        Artist => StringKeys.Artist,
        Playlist => StringKeys.Playlist,
        Podcast => StringKeys.Podcast,
        More => StringKeys.More,
        History => StringKeys.History,
        _ => throw new InvalidOperationException($"No title for {GetType().Name}."),
    };
}
