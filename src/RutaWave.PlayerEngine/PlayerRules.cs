using RutaWave.Auth;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.PlayerEngine;

public static class PlayerRules
{
    public const string PlayerHost = "music.youtube.com";
    public const int MaxReloadAttempts = 2;
    public static readonly TimeSpan PlayerTimeout = TimeSpan.FromSeconds(15);

    // A failed load fails again within milliseconds while offline; the pause gives a short outage time to clear.
    public static readonly TimeSpan FailedLoadRetryDelay = TimeSpan.FromSeconds(5);

    // Playback this long after a commit ends a failure streak; a track that crashes sooner keeps counting toward the cap.
    public static readonly TimeSpan StablePlayback = TimeSpan.FromSeconds(30);
    public const int MaxQueueItems = 500;
    public const int MaxQueueOffset = 100_000;

    // shortcut: one get_queue request for the whole restored tail; split it if the endpoint caps the id count.
    public const int MaxRestoredQueueItems = PlaybackRules.MaxEnqueueBatch;

    public static readonly TimeSpan SelfPauseWindow = TimeSpan.FromSeconds(2);

    private static readonly string[] AllowedArtworkHostSuffixes =
    [
        ".googleusercontent.com",
        ".ggpht.com",
        ".gstatic.com",
    ];

    /// <summary>
    /// Whom the player plays as, or <c>null</c> when it must be off: the wipe of the shared profile may already be running during a sign-out.
    /// </summary>
    public static SessionIdentity? WantedIdentity(AuthState state, bool isSigningOut, SessionIdentity identity) =>
        state switch
        {
            AuthState.StoreUnavailable => null,
            AuthState.SignedIn when isSigningOut => null,
            _ => identity,
        };

    /// <summary>A pause the page issued without our asking, and not the natural end of the track.</summary>
    public static bool IsSelfPause(double time, double duration, TimeSpan? sinceRequest)
    {
        if (duration > 0 && time >= duration - 1)
        {
            return false;
        }

        if (sinceRequest is null)
        {
            return true;
        }

        return sinceRequest.Value > SelfPauseWindow;
    }

    public static bool IsAllowedMainFrameNavigation(Uri? url)
    {
        if (url is null || !url.IsAbsoluteUri)
        {
            return false;
        }

        if (!string.Equals(url.Scheme, "https", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(url.Host, PlayerHost, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(url.UserInfo))
        {
            return false;
        }

        return url.IsDefaultPort || url.Port == 443;
    }

    public static bool IsTrustedMessage(bool isMainFrame, string scheme, string host, int port) =>
        isMainFrame
        && string.Equals(scheme, "https", StringComparison.OrdinalIgnoreCase)
        && string.Equals(host, PlayerHost, StringComparison.OrdinalIgnoreCase)
        && port is 0 or 443;

    public static Uri WatchUrl(VideoId videoId, PlaylistId? playlistId = null)
    {
        string query = playlistId is { } list
            ? $"v={Uri.EscapeDataString(videoId.RawValue)}&list={Uri.EscapeDataString(list.RawValue)}"
            : $"v={Uri.EscapeDataString(videoId.RawValue)}";
        return new Uri($"https://{PlayerHost}/watch?{query}", UriKind.Absolute);
    }

    /// <summary>
    /// The site ignores <c>authuser</c> on <c>/watch</c> and keeps the last account it switched to,
    /// so signed-in playback always goes through <c>/signin</c>, the site's own account switch, even for index 0.
    /// A <paramref name="pageId"/> signs in as that brand account (channel); it must be ASCII digits or <c>null</c> is returned.
    /// </summary>
    public static Uri? LoadUrl(VideoId videoId, PlaylistId? playlistId, bool signedIn, string? pageId = null)
    {
        Uri watch = WatchUrl(videoId, playlistId);
        if (!signedIn)
        {
            return watch;
        }

        string query = watch.Query.TrimStart('?');
        // Keep '/' unencoded to match Swift URLQueryAllowed minus "&=?+".
        string next = Uri.EscapeDataString($"/watch?{query}")
            .Replace("%2F", "/", StringComparison.OrdinalIgnoreCase);

        // An account with channels otherwise lands on /signin_prompt (a chooser) and never reaches /watch.
        string identity = "authuser=0&skip_identity_prompt=true";
        if (pageId is not null)
        {
            if (!SelectedChannel.IsValid(pageId))
            {
                return null;
            }

            identity += $"&pageid={pageId}";
        }

        return new Uri($"https://{PlayerHost}/signin?action_handle_signin=true&{identity}&next={next}", UriKind.Absolute);
    }

    /// <summary>"m:ss" or "h:mm:ss" as the page prints <c>lengthText</c>.</summary>
    public static double? ParseDuration(string text)
    {
        string[] parts = text.Split(':');
        if (parts.Length is < 2 or > 3)
        {
            return null;
        }

        int total = 0;
        foreach (string part in parts)
        {
            if (part.Length == 0 || !part.All(char.IsAsciiDigit))
            {
                return null;
            }

            if (!int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value)
                || value >= 100_000)
            {
                return null;
            }

            total = (total * 60) + value;
        }

        return total;
    }

    public static bool IsRefusedDuringAd(PlayerCommand command) =>
        command is PlayerCommand.Next or PlayerCommand.Seek or PlayerCommand.Skip;

    /// <summary>Cancelled navigations come from a superseding <c>load</c> or the navigation lock, not from a failed page.</summary>
    public static bool IsIgnorableNavigationError(WebViewNavigationFailedEventArgs error) =>
        error.IsCancelled;

    /// <summary>The page reads buffering while its video is paused, so a toggle follows the state the app shows.</summary>
    public static PlayerCommand PageCommand(PlayerCommand command, bool isPaused) =>
        command is PlayerCommand.TogglePlay
            ? (isPaused ? new PlayerCommand.Play() : new PlayerCommand.Pause())
            : command;

    /// <summary>
    /// The named page operation for a command, or <c>null</c> when the command is not a page operation or is refused.
    /// A queue index travels with the identity of the row it was read from, so the page can refuse a stale index.
    /// <paramref name="offset"/> is the page index of <c>queue[0]</c>, so a window into a long page queue still addresses the right row.
    /// </summary>
    public static (string Action, string ArgsJson)? BridgeCall(
        PlayerCommand command,
        IReadOnlyList<QueueEntry> queue,
        int offset = 0)
    {
        string? RowJson(int index)
        {
            if (index < 0 || index >= queue.Count)
            {
                return null;
            }

            QueueEntry entry = queue[index];
            return BridgeJson.Row(offset + index, entry.VideoId.RawValue, entry.PlaylistSetVideoId);
        }

        return command switch
        {
            PlayerCommand.Play => ("play", "[]"),
            PlayerCommand.Pause => ("pause", "[]"),
            PlayerCommand.Next => ("next", "[]"),
            PlayerCommand.Previous => ("previous", "[]"),
            PlayerCommand.Seek seek when double.IsFinite(seek.To) && seek.To >= 0 =>
                ("seekTo", BridgeJson.SingleNumber(seek.To)),
            PlayerCommand.Skip skip when double.IsFinite(skip.By) =>
                ("seekBy", BridgeJson.SingleNumber(skip.By)),
            PlayerCommand.SetVolume vol when double.IsFinite(vol.Level) =>
                ("setVolume", BridgeJson.SingleNumber(Math.Round(Math.Clamp(vol.Level, 0, 1) * 100, MidpointRounding.AwayFromZero))),
            PlayerCommand.ToggleMute => ("toggleMute", "[]"),
            PlayerCommand.Mute => ("mute", "[]"),
            PlayerCommand.Unmute => ("unmute", "[]"),
            PlayerCommand.ToggleShuffle => ("toggleShuffle", "[]"),
            PlayerCommand.CycleRepeat => ("cycleRepeat", "[]"),
            PlayerCommand.PlayQueueItem playItem when RowJson(playItem.Index) is { } args =>
                ("jump", args),
            PlayerCommand.Enqueue enqueue when enqueue.VideoIds.Count > 0 && enqueue.VideoIds.Count <= MaxRestoredQueueItems =>
                ("enqueue", BridgeJson.Enqueue(enqueue.VideoIds, enqueue.PlayNext)),
            PlayerCommand.RemoveQueueItem remove when (remove.Index < 0 || remove.Index >= queue.Count || !queue[remove.Index].IsCurrent)
                && RowJson(remove.Index) is { } args =>
                ("remove", args),
            PlayerCommand.MoveQueueItem move when move.To >= 0 && move.To < queue.Count
                && move.From >= 0 && move.From < queue.Count =>
                ("move", BridgeJson.Move(offset + move.From, queue[move.From].VideoId.RawValue, queue[move.From].PlaylistSetVideoId, offset + move.To)),
            _ => null,
        };
    }

    /// <summary>The rows after the current one, which a reload would replace with the page's own queue.</summary>
    public static IReadOnlyList<VideoId> UpcomingVideoIds(IReadOnlyList<QueueEntry> queue)
    {
        int current = -1;
        for (int i = 0; i < queue.Count; i++)
        {
            if (queue[i].IsCurrent)
            {
                current = i;
                break;
            }
        }

        if (current < 0 || current + 1 >= queue.Count)
        {
            return [];
        }

        int count = Math.Min(queue.Count - current - 1, MaxRestoredQueueItems);
        VideoId[] result = new VideoId[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = queue[current + 1 + i].VideoId;
        }

        return result;
    }

    public static bool IsAllowedArtworkHost(Uri url)
    {
        if (!url.IsAbsoluteUri || !string.Equals(url.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string host = url.Host.ToLowerInvariant();
        if (host is "i.ytimg.com" or "gstatic.com")
        {
            return true;
        }

        foreach (string suffix in AllowedArtworkHostSuffixes)
        {
            if (host.EndsWith(suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static Uri? ArtworkUrl(string raw)
    {
        string upgraded = raw.StartsWith("//", StringComparison.Ordinal) ? "https:" + raw : raw;
        return Uri.TryCreate(upgraded, UriKind.Absolute, out Uri? uri) && IsAllowedArtworkHost(uri) ? uri : null;
    }

    public static async Task<Uri?> ResolveArtworkAsync(
        Uri? stripped,
        Uri? original,
        Func<Uri, Task<bool>> isReachable)
    {
        if (stripped is null)
        {
            return original;
        }

        return await isReachable(stripped).ConfigureAwait(false) ? stripped : original;
    }
}
