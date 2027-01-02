using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Search;

namespace RutaWave.Presentation.Tests.Search;

internal static class SearchTestLoader
{
    /// <summary>Empty answers, for tests that do not look at the search.</summary>
    public static SearchLoader Stub { get; } = new(
        (_, _) => Task.FromResult(new SearchSuggestions()),
        (_, _, _) => Task.FromResult(new SearchResults([], null, new Page<MusicItem>([], null), null)),
        (_, _) => Task.FromResult(new Page<MusicItem>([], null)),
        (_, _) => Task.CompletedTask,
        (_, _) => Task.CompletedTask);
}
