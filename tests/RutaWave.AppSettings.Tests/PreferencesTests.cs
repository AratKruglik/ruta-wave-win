using System.Text.Json;
using RutaWave.AppSettings;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.AppSettings.Tests;

public sealed class PreferencesTests
{
    private static (Preferences Preferences, InMemorySettingsStore Store) MakePreferences()
    {
        InMemorySettingsStore store = new();
        return (new Preferences(store), store);
    }

    [Fact]
    public void Defaults()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.False(preferences.SidebarCollapsed);
        Assert.Equal(1.0, preferences.Volume);
        Assert.False(preferences.IsMuted);
        Assert.Equal("off", preferences.RepeatMode);
        Assert.False(preferences.Shuffle);
        Assert.Null(preferences.AppLanguage);
    }

    [Fact]
    public void NavigationStateRoundTripsAndRefusesOversize()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.Null(preferences.NavigationState);
        preferences.NavigationState = [1, 2, 3];
        Assert.Equal([1, 2, 3], preferences.NavigationState);
        preferences.NavigationState = new byte[Preferences.MaxNavigationStateBytes + 1];
        Assert.Null(preferences.NavigationState);
        preferences.NavigationState = null;
        Assert.Null(preferences.NavigationState);
    }

    [Fact]
    public void ArtworkColoursDefaultOn()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.True(preferences.UseArtworkColors);
        preferences.UseArtworkColors = false;
        Assert.False(preferences.UseArtworkColors);
    }

    [Fact]
    public void ArtworkColoursOffSurvivesANewInstance()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        preferences.UseArtworkColors = false;
        Assert.False(new Preferences(store).UseArtworkColors);
        preferences.UseArtworkColors = true;
        Assert.True(new Preferences(store).UseArtworkColors);
    }

    [Fact]
    public void UpdateChannelAcceptsOnlyStableAndBeta()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        Assert.Null(preferences.UpdateChannel);
        preferences.UpdateChannel = "beta";
        Assert.Equal("beta", preferences.UpdateChannel);
        preferences.UpdateChannel = "nightly";
        Assert.Equal("beta", preferences.UpdateChannel);
        store.Set(Preferences.Keys.UpdateChannel, JsonSerializer.SerializeToElement("nightly"));
        Assert.Null(preferences.UpdateChannel);
        preferences.UpdateChannel = "stable";
        preferences.UpdateChannel = null;
        Assert.Null(preferences.UpdateChannel);
    }

    [Fact]
    public void UpdateNotificationsDefaultOn()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        Assert.True(preferences.UpdateNotifications);
        preferences.UpdateNotifications = false;
        Assert.False(new Preferences(store).UpdateNotifications);
    }

    [Fact]
    public void NavigationStateAtTheCapIsAccepted()
    {
        (Preferences preferences, _) = MakePreferences();
        byte[] atCap = new byte[Preferences.MaxNavigationStateBytes];
        preferences.NavigationState = atCap;
        Assert.Equal(atCap, preferences.NavigationState);
    }

    [Fact]
    public void ChartCountryAcceptsOnlyUppercaseLetters()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.Null(preferences.ChartCountry);
        preferences.ChartCountry = "de";
        Assert.Null(preferences.ChartCountry);
        preferences.ChartCountry = "DE";
        Assert.Equal("DE", preferences.ChartCountry);
        preferences.ChartCountry = "D3";
        Assert.Equal("DE", preferences.ChartCountry);
        preferences.ChartCountry = null;
        Assert.Null(preferences.ChartCountry);
    }

    [Fact]
    public void RoundTrips()
    {
        (Preferences preferences, _) = MakePreferences();
        preferences.SidebarCollapsed = true;
        preferences.Volume = 0.4;
        preferences.IsMuted = true;
        preferences.RepeatMode = "one";
        preferences.Shuffle = true;
        Assert.True(preferences.SidebarCollapsed);
        Assert.Equal(0.4, preferences.Volume);
        Assert.True(preferences.IsMuted);
        Assert.Equal("one", preferences.RepeatMode);
        Assert.True(preferences.Shuffle);
    }

    [Fact]
    public void ClampsVolume()
    {
        (Preferences preferences, _) = MakePreferences();
        preferences.Volume = 3;
        Assert.Equal(1.0, preferences.Volume);
        preferences.Volume = -1;
        Assert.Equal(0.0, preferences.Volume);
    }

    [Fact]
    public void IgnoresUnknownRepeatMode()
    {
        (Preferences preferences, _) = MakePreferences();
        preferences.RepeatMode = "all";
        preferences.RepeatMode = "bogus";
        Assert.Equal("all", preferences.RepeatMode);
    }

    [Fact]
    public void LanguageRoundTripsAndClears()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        preferences.AppLanguage = "uk";
        Assert.Equal("uk", preferences.AppLanguage);
        Assert.Equal("uk", store.Get(Preferences.Keys.AppLanguage)?.GetString());
        preferences.AppLanguage = null;
        Assert.Null(preferences.AppLanguage);
        Assert.Null(store.Get(Preferences.Keys.AppLanguage));
    }

    [Fact]
    public void LibrarySectionAcceptsOnlyMusicBrowseIds()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.Null(preferences.LibrarySection);
        preferences.LibrarySection = "VLLM";
        Assert.Null(preferences.LibrarySection);
        preferences.LibrarySection = "FEmusic_liked_albums";
        Assert.Equal("FEmusic_liked_albums", preferences.LibrarySection);
        preferences.LibrarySection = null;
        Assert.Null(preferences.LibrarySection);
    }

    [Fact]
    public void LibrarySortIsStoredPerSection()
    {
        (Preferences preferences, _) = MakePreferences();
        preferences.SetLibrarySort("A to Z", "FEmusic_liked_albums");
        preferences.SetLibrarySort("local.za", "FEmusic_liked_videos");
        Assert.Equal("A to Z", preferences.GetLibrarySort("FEmusic_liked_albums"));
        Assert.Equal("local.za", preferences.GetLibrarySort("FEmusic_liked_videos"));
        Assert.Null(preferences.GetLibrarySort("FEmusic_liked_playlists"));
        preferences.SetLibrarySort(null, "FEmusic_liked_albums");
        Assert.Null(preferences.GetLibrarySort("FEmusic_liked_albums"));
        preferences.SetLibrarySort("x", "bogus");
        Assert.Null(preferences.GetLibrarySort("bogus"));
    }

    [Fact]
    public void SettingsDefaults()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.True(preferences.ResumeOnStart);
        Assert.Null(preferences.LastPlayback);
        Assert.Null(preferences.StartingPage);
        Assert.False(preferences.AlwaysOnTop);
        Assert.True(preferences.ShowDislikeButton);
        Assert.False(preferences.SelectionTipDismissed);
        Assert.False(preferences.KaraokeEnabled);
        Assert.False(preferences.UsePodcastParticipantAsArtist);
    }

    [Fact]
    public void PlaybackRepeatIsStoredAsItsPreferenceString()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        foreach ((RepeatMode mode, string text) in new[] { (RepeatMode.All, "all"), (RepeatMode.One, "one"), (RepeatMode.Off, "off") })
        {
            preferences.PlaybackRepeat = mode;
            Assert.Equal(text, preferences.RepeatMode);
            Assert.Equal(mode, preferences.PlaybackRepeat);
        }

        store.Set(Preferences.Keys.RepeatMode, JsonSerializer.SerializeToElement("bogus"));
        Assert.Equal(RepeatMode.Off, preferences.PlaybackRepeat);
    }

    [Fact]
    public void LastPlaybackRoundTripsThroughItsThreeKeys()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        LastPlayback expected = new(VideoId.Create("dQw4w9WgXcQ"), PlaylistId.Create("RDAMVM_x-1"), 42.5);
        preferences.LastPlayback = expected;
        Assert.Equal(expected, preferences.LastPlayback);
        Assert.Equal("dQw4w9WgXcQ", store.Get(Preferences.Keys.LastVideoId)?.GetString());
        Assert.Equal("RDAMVM_x-1", store.Get(Preferences.Keys.LastPlaylistId)?.GetString());
        Assert.Equal(42.5, store.Get(Preferences.Keys.LastElapsed)?.GetDouble());
        preferences.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, 1);
        Assert.Null(store.Get(Preferences.Keys.LastPlaylistId));
        preferences.LastPlayback = null;
        foreach (string key in new[] { Preferences.Keys.LastVideoId, Preferences.Keys.LastPlaylistId, Preferences.Keys.LastElapsed })
        {
            Assert.Null(store.Get(key));
        }
    }

    [Fact]
    public void LastPlaybackRefusesInvalidIdsAndPositions()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        store.Set(Preferences.Keys.LastVideoId, JsonSerializer.SerializeToElement("a b"));
        Assert.Null(preferences.LastPlayback);
        preferences.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, -5);
        store.Set(Preferences.Keys.LastPlaylistId, JsonSerializer.SerializeToElement("PL/../x"));
        Assert.Equal(new LastPlayback(VideoId.Create("abc"), null, 0), preferences.LastPlayback);
        preferences.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, double.NaN);
        Assert.Equal(0, preferences.LastPlayback?.Elapsed);
        store.Set(Preferences.Keys.LastVideoId, JsonSerializer.SerializeToElement(new string('a', 65)));
        Assert.Null(preferences.LastPlayback);
        store.Set(Preferences.Keys.LastVideoId, JsonSerializer.SerializeToElement("abc"));
        store.Set(Preferences.Keys.LastPlaylistId, JsonSerializer.SerializeToElement("<script>"));
        store.Set(Preferences.Keys.LastElapsed, JsonSerializer.SerializeToElement("not-a-number"));
        Assert.Equal(new LastPlayback(VideoId.Create("abc"), null, 0), preferences.LastPlayback);
    }

    [Fact]
    public void StartingPageAcceptsOnlySections()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        foreach (string page in Preferences.StartingPages)
        {
            preferences.StartingPage = page;
            Assert.Equal(page, preferences.StartingPage);
        }

        preferences.StartingPage = "settings";
        Assert.Equal("podcasts", preferences.StartingPage);
        store.Set(Preferences.Keys.StartingPage, JsonSerializer.SerializeToElement("settings"));
        Assert.Null(preferences.StartingPage);
        preferences.StartingPage = null;
        Assert.Null(store.Get(Preferences.Keys.StartingPage));
    }

    [Fact]
    public void TogglesRoundTrip()
    {
        (Preferences preferences, _) = MakePreferences();
        preferences.ResumeOnStart = false;
        preferences.AlwaysOnTop = true;
        preferences.ShowDislikeButton = false;
        preferences.SelectionTipDismissed = true;
        preferences.KaraokeEnabled = true;
        preferences.UsePodcastParticipantAsArtist = true;
        Assert.True(preferences.KaraokeEnabled);
        Assert.True(preferences.UsePodcastParticipantAsArtist);
        Assert.False(preferences.ResumeOnStart);
        Assert.True(preferences.AlwaysOnTop);
        Assert.False(preferences.ShowDislikeButton);
        Assert.True(preferences.SelectionTipDismissed);
    }

    [Fact]
    public void MenuBarAndNotificationDefaults()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.False(preferences.ShowTrayIcon);
        Assert.False(preferences.TrayClickTogglesPlay);
        Assert.False(preferences.KeepRunningInTray);
    }

    [Fact]
    public void DockIconStaysVisibleWithoutTheMenuBarItem()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        store.Set(Preferences.Keys.HideDockIcon, JsonSerializer.SerializeToElement(true));
        Assert.False(preferences.KeepRunningInTray);
        preferences.ShowTrayIcon = true;
        preferences.KeepRunningInTray = true;
        Assert.True(preferences.KeepRunningInTray);
        preferences.ShowTrayIcon = false;
        Assert.False(preferences.KeepRunningInTray);
        Assert.Null(store.Get(Preferences.Keys.HideDockIcon));
    }

    [Fact]
    public void CallDefaultsAreOnWithNoExceptions()
    {
        (Preferences preferences, _) = MakePreferences();
        Assert.True(preferences.PauseDuringCalls);
        Assert.True(preferences.ResumeAfterCall);
        Assert.Empty(preferences.CallExceptionApps);
        preferences.PauseDuringCalls = false;
        preferences.ResumeAfterCall = false;
        Assert.False(preferences.PauseDuringCalls);
        Assert.False(preferences.ResumeAfterCall);
    }

    [Fact]
    public void CallExceptionsDropInvalidAndDuplicateIds()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        preferences.CallExceptionApps = ["com.a.B", "", "com.a.B", "com.ex.ä", "a/b", "a b", "com", new string('a', 256), "x-y.z"];
        Assert.Equal(["com.a.B", "x-y.z"], preferences.CallExceptionApps);
        string[] storedIds = ["bad id", "ok.id", "ok.id", "ok"];
        store.Set(Preferences.Keys.CallExceptionBundleIds, JsonSerializer.SerializeToElement(storedIds));
        Assert.Equal(["ok.id"], preferences.CallExceptionApps);
    }

    [Theory]
    [InlineData("a.b", true)]
    [InlineData("", false)]
    [InlineData("com", false)]
    [InlineData("com.", false)]
    [InlineData(".com", false)]
    [InlineData("a..b", false)]
    [InlineData("com.ex.ä", false)]
    [InlineData("a/b", false)]
    [InlineData("a b", false)]
    [InlineData("A-1.b", true)]
    public void BundleIdValidation(string value, bool expected) =>
        Assert.Equal(expected, Preferences.IsBundleId(value));

    [Fact]
    public void BundleIdBoundaryLengthValidation()
    {
        Assert.True(Preferences.IsBundleId(new string('a', 253) + ".b"));
        Assert.False(Preferences.IsBundleId(new string('a', 254) + ".b"));
    }

    [Fact]
    public void PluginValuesUsePluginsNamespaceAndRaiseChanged()
    {
        (Preferences preferences, InMemorySettingsStore store) = MakePreferences();
        List<string> changed = [];
        preferences.Changed += (_, key) => changed.Add(key);
        preferences.SetPluginValue("discord", "enabled", JsonSerializer.SerializeToElement(true));
        Assert.True(preferences.GetPluginValue("discord", "enabled")?.GetBoolean());
        Assert.True(store.Get("plugins.discord.enabled")?.GetBoolean());
        preferences.SetPluginValue("discord", "enabled", null);
        Assert.Null(preferences.GetPluginValue("discord", "enabled"));
        Assert.Equal(["plugins.discord.enabled", "plugins.discord.enabled"], changed);
    }
}
