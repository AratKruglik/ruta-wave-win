using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;

namespace RutaWave.Presentation.Library;

/// <summary>One section of the Podcasts page; each loads, fails and pages on its own.</summary>
public abstract record PodcastsSection<T>
{
    private PodcastsSection() { }

    public sealed record Loading : PodcastsSection<T>;
    public sealed record Loaded(EquatableList<T> Items, BrowsePaging Paging) : PodcastsSection<T>;
    public sealed record Failed : PodcastsSection<T>;
}
