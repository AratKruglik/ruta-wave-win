using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.Playback;
using RutaWave.Presentation.Localization;

namespace RutaWave.Presentation.NowPlaying;

/// <content>The words of what playback and the library report.</content>
public sealed partial class NowPlayingViewModel
{
    private void Show(PlaybackNotice notice)
    {
        switch (notice)
        {
            case PlaybackNotice.CannotPlay:
                ClearPending();
                Publish();
                _toasts.Show(_strings.GetString(StringKeys.CouldntPlayThis));
                break;

            case PlaybackNotice.CannotEnqueue:
                _toasts.Show(_strings.GetString(StringKeys.CouldntAddToTheQueue));
                break;

            case PlaybackNotice.Enqueued enqueued:
                string message = (enqueued.PlayNext, enqueued.Added == enqueued.Total) switch
                {
                    (true, true) => _strings.GetString(StringKeys.PlayingNext),
                    (false, true) => _strings.GetString(StringKeys.AddedToQueue),
                    (true, false) => _strings.Plural(
                        StringKeys.PlayingTheFirstCountOfCountSongsNext, enqueued.Total, enqueued.Added, enqueued.Total),
                    (false, false) => _strings.Plural(
                        StringKeys.AddedTheFirstCountOfCountSongsToTheQueue, enqueued.Total, enqueued.Added, enqueued.Total),
                };
                string undoName = enqueued.PlayNext ? StringKeys.PlayNextTitle : StringKeys.AddToQueueTitle;
                _toasts.Show(message, _strings.GetString(undoName), this, enqueued.Undo);
                break;

            case PlaybackNotice.Removed { Count: var count }:
                _toasts.Show(_strings.Plural(StringKeys.RemovedCountSongs, count, count));
                break;

            case PlaybackNotice.RemovedOne { Undo: var undo }:
                _toasts.Show(
                    _strings.GetString(StringKeys.RemovedFromQueue), _strings.GetString(StringKeys.RemoveFromQueueTitle), this, undo);
                break;

            case PlaybackNotice.Moved { Undo: var undo }:
                _toasts.Show(_strings.GetString(StringKeys.MovedInQueue), _strings.GetString(StringKeys.MoveInQueue), this, undo);
                break;
        }
    }

    private void Show(LibraryNotice notice)
    {
        switch (notice)
        {
            case LibraryNotice.RatingFailed:
                _toasts.Show(_strings.GetString(StringKeys.CouldntUpdateTheRating));
                break;

            case LibraryNotice.RatedAll ratedAll:
                _toasts.Show(RatedAllMessage(ratedAll));
                break;
        }
    }

    // With an incomplete list the total is only what was loaded, so those messages never say "of".
    private string RatedAllMessage(LibraryNotice.RatedAll notice)
    {
        bool liked = notice.Rating == Rating.Like;
        (int done, int total) = (notice.Done, notice.Total);
        return notice.Shortfall switch
        {
            RateAllShortfall.RateLimited => OfTotal(liked
                ? StringKeys.LikedCountOfCountSongsYouTubeMusicIsLimitingRequestsTryAgainLater
                : StringKeys.DislikedCountOfCountSongsYouTubeMusicIsLimitingRequestsTryAgainLater),
            RateAllShortfall.RateLimitedIncompleteList => Counted(liked
                ? StringKeys.LikedCountSongsYouTubeMusicIsLimitingRequestsTryAgainLater
                : StringKeys.DislikedCountSongsYouTubeMusicIsLimitingRequestsTryAgainLater),
            RateAllShortfall.IncompleteList => Counted(liked
                ? StringKeys.LikedCountSongsTheRestCouldntBeLoaded
                : StringKeys.DislikedCountSongsTheRestCouldntBeLoaded),
            _ when done == total => Counted(liked ? StringKeys.LikedCountSongs : StringKeys.DislikedCountSongs),
            _ => OfTotal(liked ? StringKeys.LikedCountOfCountSongs : StringKeys.DislikedCountOfCountSongs),
        };

        string Counted(string key) => _strings.Plural(key, done, done);
        string OfTotal(string key) => _strings.Plural(key, total, done, total);
    }
}
