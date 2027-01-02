using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Search;

/// <param name="Suggestions">For the text in the field; the history when it is empty.</param>
/// <param name="Search">The query and the params of a filter.</param>
/// <param name="More">The part behind a continuation token.</param>
/// <param name="Feedback">One token per call, so a partial failure cannot leave an ambiguous batch. Sent only while the session is still the given channel.</param>
/// <param name="Subscribe">The channel id, never the card's browse id, then subscribe or unsubscribe.</param>
public sealed record SearchLoader(
    Func<string, CancellationToken, Task<SearchSuggestions>> Suggestions,
    Func<string, string?, CancellationToken, Task<SearchResults>> Search,
    Func<string, CancellationToken, Task<Page<MusicItem>>> More,
    Func<string, string?, Task> Feedback,
    Func<ChannelId, bool, Task> Subscribe)
{
    public static SearchLoader Live(ICatalogRepository catalog, ILibraryEditing editing) => new(
        catalog.SearchSuggestionsAsync,
        catalog.SearchAsync,
        catalog.SearchContinuationAsync,
        (token, pageId) => editing.SendFeedbackAsync([token], pageId),
        (channelId, isSubscribed) => editing.SetSubscribedAsync(isSubscribed, channelId));
}
