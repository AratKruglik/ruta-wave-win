using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Library;

/// <param name="Reload">The section in another server order, by the <see cref="LibrarySort.Continuation"/> token.</param>
/// <param name="Feedback">Removes history entries by their feedback tokens, in one request, only while the session is still the given channel.</param>
public sealed record LibraryLoader(
    Func<BrowseTarget, CancellationToken, Task<LibraryPage>> Page,
    Func<string, CancellationToken, Task<LibraryPage>> Reload,
    Func<string, CancellationToken, Task<Page<MusicItem>>> More,
    Func<CancellationToken, Task<EquatableList<HistoryDay>>> History,
    Func<CancellationToken, Task<Page<Episode>>> EpisodesForLater,
    Func<string, CancellationToken, Task<Page<Episode>>> MoreEpisodesForLater,
    Func<CancellationToken, Task<Page<Artist>>> PodcastChannels,
    Func<string, CancellationToken, Task<Page<Artist>>> MorePodcastChannels,
    Func<IReadOnlyList<string>, string?, Task> Feedback)
{
    public static LibraryLoader Live(ILibraryRepository library, ILibraryEditing editing) => new(
        library.LibraryAsync,
        library.LibraryReloadAsync,
        library.LibraryContinuationAsync,
        library.HistoryAsync,
        library.EpisodesForLaterAsync,
        library.EpisodesForLaterContinuationAsync,
        library.PodcastChannelsAsync,
        library.PodcastChannelsContinuationAsync,
        (tokens, pageId) => editing.SendFeedbackAsync(tokens, pageId));
}
