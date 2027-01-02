using System.Text.Json;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.AppSettings;

/// <summary>
/// Typed application preferences over <see cref="ISettingsStore"/>, keeping the macOS stored key names,
/// defaults, and validation rules so the two apps' documents stay comparable.
/// </summary>
public sealed class Preferences(ISettingsStore store) : IPlaybackSettings
{
    public const int MaxNavigationStateBytes = 64 * 1024;

    private const double MaxWindowLength = 100_000;

    public static IReadOnlyList<string> StartingPages { get; } = ["home", "explore", "library", "podcasts"];

    private static readonly HashSet<string> RepeatModes = new(StringComparer.Ordinal) { "off", "all", "one" };
    private static readonly HashSet<string> UpdateChannels = new(StringComparer.Ordinal) { "stable", "beta" };
    private static readonly HashSet<string> StartingPageSet = new(StartingPages, StringComparer.Ordinal);

    public static class Keys
    {
        public const string SidebarCollapsed = "sidebarCollapsed";
        public const string Volume = "volume";
        public const string IsMuted = "isMuted";
        public const string RepeatMode = "repeatMode";
        public const string Shuffle = "shuffle";
        public const string ChartCountry = "chartCountry";
        public const string LibrarySection = "librarySection";
        public const string LibrarySorts = "librarySorts";
        public const string AppLanguage = "appLanguage";
        public const string NavigationState = "navigationState";
        public const string UseArtworkColors = "useArtworkColors";
        public const string ResumeOnStart = "resumeOnStart";
        public const string LastVideoId = "lastVideoId";
        public const string LastPlaylistId = "lastPlaylistId";
        public const string LastElapsed = "lastElapsed";
        public const string StartingPage = "startingPage";
        public const string AlwaysOnTop = "alwaysOnTop";
        public const string ShowDislikeButton = "showDislikeButton";
        public const string SelectionTipDismissed = "selectionTipDismissed";
        public const string KaraokeEnabled = "karaokeEnabled";
        public const string UsePodcastParticipantAsArtist = "usePodcastParticipantAsArtist";
        public const string ShowMenuBarExtra = "showMenuBarExtra";
        public const string MenuBarClickTogglesPlay = "menuBarClickTogglesPlay";
        public const string HideDockIcon = "hideDockIcon";
        public const string UpdateChannel = "updateChannel";
        public const string UpdateNotifications = "updateNotifications";
        public const string PauseDuringCalls = "pauseDuringCalls";
        public const string ResumeAfterCall = "resumeAfterCall";
        public const string CallExceptionBundleIds = "callExceptionBundleIds";
        public const string SelectedChannel = "selectedChannel";
        public const string WindowPlacement = "windowPlacement";
        public const string PluginPrefix = "plugins.";
    }

    public event EventHandler<string>? Changed
    {
        add => store.Changed += value;
        remove => store.Changed -= value;
    }

    public bool SidebarCollapsed
    {
        get => GetBool(Keys.SidebarCollapsed, defaultValue: false);
        set => SetBool(Keys.SidebarCollapsed, value);
    }

    /// <summary>0…1, clamped.</summary>
    public double Volume
    {
        get => GetDouble(Keys.Volume) is { } value && double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : 1.0;
        set => SetDouble(Keys.Volume, double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : 0.0);
    }

    public bool IsMuted
    {
        get => GetBool(Keys.IsMuted, defaultValue: false);
        set => SetBool(Keys.IsMuted, value);
    }

    /// <summary><c>off</c>, <c>all</c>, or <c>one</c>.</summary>
    public string RepeatMode
    {
        get => GetString(Keys.RepeatMode) is { } value && RepeatModes.Contains(value) ? value : "off";
        set
        {
            if (RepeatModes.Contains(value))
            {
                SetString(Keys.RepeatMode, value);
            }
        }
    }

    public RepeatMode PlaybackRepeat
    {
        get => RepeatMode switch
        {
            "all" => Music.Playback.RepeatMode.All,
            "one" => Music.Playback.RepeatMode.One,
            _ => Music.Playback.RepeatMode.Off,
        };
        set => RepeatMode = value switch
        {
            Music.Playback.RepeatMode.All => "all",
            Music.Playback.RepeatMode.One => "one",
            _ => "off",
        };
    }

    public bool Shuffle
    {
        get => GetBool(Keys.Shuffle, defaultValue: false);
        set => SetBool(Keys.Shuffle, value);
    }

    /// <summary><see langword="null"/> follows the system language.</summary>
    public string? AppLanguage
    {
        get => GetString(Keys.AppLanguage);
        set => SetString(Keys.AppLanguage, value);
    }

    /// <summary>An explicit chart country pick (ISO alpha-2 or <c>ZZ</c>); <see langword="null"/> follows the system region. Anything but 1…8 uppercase ASCII letters is refused.</summary>
    public string? ChartCountry
    {
        get => GetString(Keys.ChartCountry) is { } value && IsCountryCode(value) ? value : null;
        set
        {
            if (value is null)
            {
                store.Set(Keys.ChartCountry, null);
            }
            else if (IsCountryCode(value))
            {
                SetString(Keys.ChartCountry, value);
            }
        }
    }

    /// <summary>The last Library section's browse id; anything but an <c>FEmusic_</c> id is refused.</summary>
    public string? LibrarySection
    {
        get => GetString(Keys.LibrarySection) is { } value && IsLibrarySection(value) ? value : null;
        set
        {
            if (value is null)
            {
                store.Set(Keys.LibrarySection, null);
            }
            else if (IsLibrarySection(value))
            {
                SetString(Keys.LibrarySection, value);
            }
        }
    }

    /// <summary>An opaque navigation snapshot, owned and validated by the app. Anything over <see cref="MaxNavigationStateBytes"/> is removed.</summary>
    public byte[]? NavigationState
    {
        get
        {
            if (store.Get(Keys.NavigationState) is not { ValueKind: JsonValueKind.String } element)
            {
                return null;
            }

            try
            {
                byte[] bytes = element.GetBytesFromBase64();
                return bytes.Length <= MaxNavigationStateBytes ? bytes : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }
        set
        {
            if (value is not null && value.Length <= MaxNavigationStateBytes)
            {
                store.Set(Keys.NavigationState, JsonSerializer.SerializeToElement(Convert.ToBase64String(value), AppSettingsJsonContext.Default.String));
            }
            else
            {
                store.Set(Keys.NavigationState, null);
            }
        }
    }

    /// <summary>The brand channel the user acts as, an opaque text owned and validated by the session.</summary>
    public string? SelectedChannel
    {
        get => GetString(Keys.SelectedChannel);
        set => SetString(Keys.SelectedChannel, value);
    }

    /// <summary><see langword="null"/> until the window was shown once, and for a stored value that is not a placement.</summary>
    public WindowPlacement? WindowPlacement
    {
        get
        {
            if (store.Get(Keys.WindowPlacement) is not { ValueKind: JsonValueKind.Object } element)
            {
                return null;
            }

            return element.TryGetProperty("x", out JsonElement x) && x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out int left)
                && element.TryGetProperty("y", out JsonElement y) && y.ValueKind == JsonValueKind.Number && y.TryGetInt32(out int top)
                && TryGetLength(element, "width", out double width)
                && TryGetLength(element, "height", out double height)
                ? new WindowPlacement(left, top, width, height, element.TryGetProperty("isMaximized", out JsonElement m) && m.ValueKind == JsonValueKind.True)
                : null;
        }
        set => store.Set(Keys.WindowPlacement, value is null ? null : JsonSerializer.SerializeToElement(value, AppSettingsJsonContext.Default.WindowPlacement));
    }

    /// <summary>Tints the window with the playing track's artwork. On unless switched off.</summary>
    public bool UseArtworkColors
    {
        get => GetBool(Keys.UseArtworkColors, defaultValue: true);
        set => SetBool(Keys.UseArtworkColors, value);
    }

    /// <summary>Brings back the last track, paused where it was, at launch. On unless switched off.</summary>
    public bool ResumeOnStart
    {
        get => GetBool(Keys.ResumeOnStart, defaultValue: true);
        set => SetBool(Keys.ResumeOnStart, value);
    }

    /// <summary>
    /// The track that was playing when the app last ran. The playlist id can be the account's own (<c>LM</c>, a private <c>PL…</c>),
    /// so this is cleared whenever the signed-in account changes.
    /// </summary>
    public LastPlayback? LastPlayback
    {
        get
        {
            if (GetString(Keys.LastVideoId) is not { } rawVideoId || !VideoId.TryCreate(rawVideoId, out VideoId videoId))
            {
                return null;
            }

            PlaylistId? playlistId = GetString(Keys.LastPlaylistId) is { } rawPlaylistId
                && PlaylistId.TryCreate(rawPlaylistId, out PlaylistId parsedPlaylistId)
                ? parsedPlaylistId
                : null;
            double? elapsed = GetDouble(Keys.LastElapsed);
            double validElapsed = elapsed is { } e && double.IsFinite(e) && e > 0 ? e : 0;
            return new LastPlayback(videoId, playlistId, validElapsed);
        }
        set
        {
            if (value is null)
            {
                store.Set(Keys.LastVideoId, null);
                store.Set(Keys.LastPlaylistId, null);
                store.Set(Keys.LastElapsed, null);
                return;
            }

            SetString(Keys.LastVideoId, value.VideoId.RawValue);
            SetString(Keys.LastPlaylistId, value.PlaylistId?.RawValue);
            SetDouble(Keys.LastElapsed, double.IsFinite(value.Elapsed) ? Math.Max(value.Elapsed, 0) : 0);
        }
    }

    /// <summary>The sidebar section the window opens on: <c>home</c>, <c>explore</c>, <c>library</c> or <c>podcasts</c>. <see langword="null"/> reopens the last one.</summary>
    public string? StartingPage
    {
        get => GetString(Keys.StartingPage) is { } value && StartingPageSet.Contains(value) ? value : null;
        set
        {
            if (value is null)
            {
                store.Set(Keys.StartingPage, null);
            }
            else if (StartingPageSet.Contains(value))
            {
                SetString(Keys.StartingPage, value);
            }
        }
    }

    /// <summary>Keeps the main window above other apps' windows.</summary>
    public bool AlwaysOnTop
    {
        get => GetBool(Keys.AlwaysOnTop, defaultValue: false);
        set => SetBool(Keys.AlwaysOnTop, value);
    }

    /// <summary>Shows the dislike button in the player bar. On unless switched off.</summary>
    public bool ShowDislikeButton
    {
        get => GetBool(Keys.ShowDislikeButton, defaultValue: true);
        set => SetBool(Keys.ShowDislikeButton, value);
    }

    /// <summary>The hint about selecting and dragging several tracks was closed.</summary>
    public bool SelectionTipDismissed
    {
        get => GetBool(Keys.SelectionTipDismissed, defaultValue: false);
        set => SetBool(Keys.SelectionTipDismissed, value);
    }

    /// <summary>Highlights the sung word in timed lyrics. Experimental, so off until switched on in Settings.</summary>
    public bool KaraokeEnabled
    {
        get => GetBool(Keys.KaraokeEnabled, defaultValue: false);
        set => SetBool(Keys.KaraokeEnabled, value);
    }

    /// <summary>Names the show instead of the channel owner as the artist of a podcast episode.</summary>
    public bool UsePodcastParticipantAsArtist
    {
        get => GetBool(Keys.UsePodcastParticipantAsArtist, defaultValue: false);
        set => SetBool(Keys.UsePodcastParticipantAsArtist, value);
    }

    /// <summary>
    /// Adds an icon to the system tray. Off unless switched on.
    /// Stored under macOS key <c>showMenuBarExtra</c>.
    /// </summary>
    public bool ShowTrayIcon
    {
        get => GetBool(Keys.ShowMenuBarExtra, defaultValue: false);
        set
        {
            SetBool(Keys.ShowMenuBarExtra, value);
            if (!value)
            {
                store.Set(Keys.HideDockIcon, null);
            }
        }
    }

    /// <summary>
    /// A left click on the tray icon plays or pauses instead of opening the menu.
    /// Stored under macOS key <c>menuBarClickTogglesPlay</c>.
    /// </summary>
    public bool TrayClickTogglesPlay
    {
        get => GetBool(Keys.MenuBarClickTogglesPlay, defaultValue: false);
        set => SetBool(Keys.MenuBarClickTogglesPlay, value);
    }

    /// <summary>
    /// Needs the tray icon, so the app can never end up with neither: the getter ignores a stored <see langword="true"/> without it.
    /// Stored under macOS key <c>hideDockIcon</c>.
    /// </summary>
    public bool KeepRunningInTray
    {
        get => GetBool(Keys.HideDockIcon, defaultValue: false) && ShowTrayIcon;
        set => SetBool(Keys.HideDockIcon, value);
    }

    /// <summary><c>stable</c> or <c>beta</c>; anything else is refused. <see langword="null"/> until the user picks one.</summary>
    public string? UpdateChannel
    {
        get => GetString(Keys.UpdateChannel) is { } value && UpdateChannels.Contains(value) ? value : null;
        set
        {
            if (value is null)
            {
                store.Set(Keys.UpdateChannel, null);
            }
            else if (UpdateChannels.Contains(value))
            {
                SetString(Keys.UpdateChannel, value);
            }
        }
    }

    /// <summary>Posts a notification for an update found while the app is in the background. On unless switched off.</summary>
    public bool UpdateNotifications
    {
        get => GetBool(Keys.UpdateNotifications, defaultValue: true);
        set => SetBool(Keys.UpdateNotifications, value);
    }

    /// <summary>Pauses playback while another app records from the microphone. On unless switched off.</summary>
    public bool PauseDuringCalls
    {
        get => GetBool(Keys.PauseDuringCalls, defaultValue: true);
        set => SetBool(Keys.PauseDuringCalls, value);
    }

    /// <summary>Plays again once the call ends, if the pause was ours. On unless switched off.</summary>
    public bool ResumeAfterCall
    {
        get => GetBool(Keys.ResumeAfterCall, defaultValue: true);
        set => SetBool(Keys.ResumeAfterCall, value);
    }

    /// <summary>
    /// Apps that never count as a call, by bundle/app id. Invalid ids and duplicates are dropped; order is kept.
    /// Stored under macOS key <c>callExceptionBundleIds</c>.
    /// </summary>
    public IReadOnlyList<string> CallExceptionApps
    {
        get
        {
            if (store.Get(Keys.CallExceptionBundleIds) is not { ValueKind: JsonValueKind.Array } element)
            {
                return [];
            }

            List<string> values = [];
            foreach (JsonElement item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { } s)
                {
                    values.Add(s);
                }
            }

            return FilterBundleIds(values);
        }
        set
        {
            List<string> filtered = FilterBundleIds(value);
            store.Set(Keys.CallExceptionBundleIds, JsonSerializer.SerializeToElement(filtered, AppSettingsJsonContext.Default.ListString));
        }
    }

    /// <summary>1…255 ASCII letters, digits, <c>.</c> and <c>-</c>, in at least two non-empty dot-separated parts.</summary>
    public static bool IsBundleId(string value)
    {
        if (value.Length is < 1 or > 255)
        {
            return false;
        }

        string[] parts = value.Split('.');
        if (parts.Length < 2)
        {
            return false;
        }

        foreach (string part in parts)
        {
            if (part.Length == 0)
            {
                return false;
            }
        }

        foreach (char c in value)
        {
            bool valid = char.IsAsciiLetterOrDigit(c) || c is '.' or '-';
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A sort option's label (or a local id), never the opaque request params.</summary>
    public string? GetLibrarySort(string section)
    {
        if (store.Get(Keys.LibrarySorts) is not { ValueKind: JsonValueKind.Object } element)
        {
            return null;
        }

        return element.TryGetProperty(section, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    public void SetLibrarySort(string? sort, string section)
    {
        if (!IsLibrarySection(section))
        {
            return;
        }

        Dictionary<string, string> sorts = ReadLibrarySorts();
        if (sort is null)
        {
            sorts.Remove(section);
        }
        else
        {
            sorts[section] = sort;
        }

        store.Set(Keys.LibrarySorts, JsonSerializer.SerializeToElement(sorts, AppSettingsJsonContext.Default.DictionaryStringString));
    }

    /// <summary>Reads a plugin preference stored under <c>plugins.&lt;pluginId&gt;.&lt;key&gt;</c>.</summary>
    public JsonElement? GetPluginValue(string pluginId, string key) =>
        store.Get(PluginKey(pluginId, key));

    /// <summary>Writes or removes a plugin preference stored under <c>plugins.&lt;pluginId&gt;.&lt;key&gt;</c>.</summary>
    public void SetPluginValue(string pluginId, string key, JsonElement? value) =>
        store.Set(PluginKey(pluginId, key), value);

    private static string PluginKey(string pluginId, string key) => $"{Keys.PluginPrefix}{pluginId}.{key}";

    private Dictionary<string, string> ReadLibrarySorts()
    {
        Dictionary<string, string> result = new(StringComparer.Ordinal);
        if (store.Get(Keys.LibrarySorts) is not { ValueKind: JsonValueKind.Object } element)
        {
            return result;
        }

        foreach (JsonProperty prop in element.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String && prop.Value.GetString() is { } s)
            {
                result[prop.Name] = s;
            }
        }

        return result;
    }

    private static List<string> FilterBundleIds(IEnumerable<string> values)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        List<string> result = [];
        foreach (string value in values)
        {
            if (IsBundleId(value) && seen.Add(value))
            {
                result.Add(value);
            }
        }

        return result;
    }

    private static bool IsLibrarySection(string value) =>
        value.StartsWith("FEmusic_", StringComparison.Ordinal);

    private static bool IsCountryCode(string value)
    {
        if (value.Length is < 1 or > 8)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!char.IsAsciiLetterUpper(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryGetLength(JsonElement element, string name, out double value)
    {
        value = 0;
        return element.TryGetProperty(name, out JsonElement length) && length.ValueKind == JsonValueKind.Number
            && length.TryGetDouble(out value) && value is > 0 and <= MaxWindowLength;
    }

    private bool GetBool(string key, bool defaultValue) =>
        store.Get(key) switch
        {
            { ValueKind: JsonValueKind.True } => true,
            { ValueKind: JsonValueKind.False } => false,
            _ => defaultValue,
        };

    private void SetBool(string key, bool value) =>
        store.Set(key, JsonSerializer.SerializeToElement(value, AppSettingsJsonContext.Default.Boolean));

    private double? GetDouble(string key) =>
        store.Get(key) is { ValueKind: JsonValueKind.Number } element && element.TryGetDouble(out double value)
            ? value
            : null;

    private void SetDouble(string key, double value) =>
        store.Set(key, double.IsFinite(value) ? JsonSerializer.SerializeToElement(value, AppSettingsJsonContext.Default.Double) : null);

    private string? GetString(string key) =>
        store.Get(key) is { ValueKind: JsonValueKind.String } element ? element.GetString() : null;

    private void SetString(string key, string? value) =>
        store.Set(key, value is null ? null : JsonSerializer.SerializeToElement(value, AppSettingsJsonContext.Default.String));
}
