using System.Text;
using System.Text.Json;
using Xunit;

namespace RutaWave.AppSettings.Tests;

public sealed class JsonFileSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"RutaWave.SettingsTests.{Guid.NewGuid():N}");

    private string FilePath => Path.Combine(_directory, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void AMissingFileMeansDefaults()
    {
        using JsonFileSettingsStore store = new(FilePath);

        Assert.Null(store.Get("volume"));
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void ValuesComeBackAfterReopening()
    {
        using (JsonFileSettingsStore store = new(FilePath))
        {
            Preferences preferences = new(store) { Volume = 0.4, SidebarCollapsed = true, LibrarySection = "FEmusic_liked_playlists" };
            preferences.SetLibrarySort("Нещодавні", "FEmusic_liked_playlists");
        }

        using JsonFileSettingsStore reopened = new(FilePath);
        Preferences restored = new(reopened);
        Assert.Equal(0.4, restored.Volume);
        Assert.True(restored.SidebarCollapsed);
        Assert.Equal("Нещодавні", restored.GetLibrarySort("FEmusic_liked_playlists"));
    }

    [Fact]
    public void TheFileIsOneFlatObjectWithTheKeyNames()
    {
        using JsonFileSettingsStore store = new(FilePath);
        Preferences preferences = new(store) { Volume = 0.5 };
        preferences.SetPluginValue("notifications", "enabled", JsonSerializer.SerializeToElement(true));
        store.Flush();

        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(FilePath));
        Assert.Equal(0.5, document.RootElement.GetProperty("volume").GetDouble());
        Assert.True(document.RootElement.GetProperty("plugins.notifications.enabled").GetBoolean());
    }

    [Fact]
    public void ARemovedKeyLeavesTheFile()
    {
        using (JsonFileSettingsStore store = new(FilePath))
        {
            _ = new Preferences(store) { StartingPage = "library" };
            store.Flush();
            _ = new Preferences(store) { StartingPage = null };
        }

        Assert.Equal("{}", string.Concat(File.ReadAllText(FilePath).Where(c => !char.IsWhiteSpace(c))));
    }

    [Theory]
    [InlineData("{\"volume\": 0.")]
    [InlineData("[1, 2]")]
    [InlineData("")]
    public void AnUnreadableFileMeansDefaultsAndIsKeptBeside(string content)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, content);

        using JsonFileSettingsStore store = new(FilePath);

        Assert.Equal(1.0, new Preferences(store).Volume);
        Assert.Equal(content, File.ReadAllText(FilePath + ".bad"));
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void WritesAreDebounced()
    {
        StepTimeProvider time = new();
        using JsonFileSettingsStore store = new(FilePath, time);
        Preferences preferences = new(store) { Volume = 0.1 };
        preferences.Volume = 0.2;
        Assert.False(File.Exists(FilePath));
        Assert.Equal(1, time.TimersStarted);

        time.Fire();

        Assert.Contains("0.2", File.ReadAllText(FilePath), StringComparison.Ordinal);
        preferences.Volume = 0.3;
        Assert.Equal(2, time.TimersStarted);
    }

    [Fact]
    public void AFailedWriteIsTriedAgainWithTheNextChange()
    {
        Directory.CreateDirectory(_directory);
        // A directory in the file's place makes the final move fail.
        Directory.CreateDirectory(FilePath);
        using JsonFileSettingsStore store = new(FilePath);
        Preferences preferences = new(store) { Volume = 0.1 };
        store.Flush();
        Directory.Delete(FilePath);

        store.Flush();

        Assert.Contains("0.1", File.ReadAllText(FilePath), StringComparison.Ordinal);
        Assert.Equal([FilePath], Directory.GetFileSystemEntries(_directory));
        Assert.Equal(0.1, preferences.Volume);
    }

    [Fact]
    public void ChangedNamesTheKey()
    {
        using JsonFileSettingsStore store = new(FilePath);
        List<string> keys = [];
        store.Changed += (_, key) => keys.Add(key);

        store.Set("volume", JsonSerializer.SerializeToElement(1.0));
        store.Set("volume", null);
        store.Set("volume", null);

        Assert.Equal(["volume", "volume"], keys);
    }

    [Fact]
    public void WindowPlacementRoundTrips()
    {
        WindowPlacement placement = new(-1900, 40, 1280.5, 800, IsMaximized: true);
        using (JsonFileSettingsStore store = new(FilePath))
        {
            _ = new Preferences(store) { WindowPlacement = placement };
        }

        using JsonFileSettingsStore reopened = new(FilePath);
        Assert.Equal(placement, new Preferences(reopened).WindowPlacement);
    }

    [Theory]
    [InlineData("""{"windowPlacement": "1 2 3 4"}""")]
    [InlineData("""{"windowPlacement": {"x": 1, "y": 2, "width": 900}}""")]
    [InlineData("""{"windowPlacement": {"x": 1.5, "y": 2, "width": 900, "height": 700}}""")]
    [InlineData("""{"windowPlacement": {"x": 1, "y": 2, "width": -5, "height": 700}}""")]
    [InlineData("""{"windowPlacement": {"x": 1, "y": 2, "width": 1e300, "height": 700}}""")]
    public void AnInvalidWindowPlacementIsIgnored(string json)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, json, new UTF8Encoding(false));

        using JsonFileSettingsStore store = new(FilePath);

        Assert.Null(new Preferences(store).WindowPlacement);
    }

    /// <summary>Runs the timers only when told to.</summary>
    private sealed class StepTimeProvider : TimeProvider
    {
        private readonly List<Action> _pending = [];

        public int TimersStarted { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Timer timer = new(() => Start(() => callback(state)));
            timer.Change(dueTime, period);
            return timer;
        }

        public void Fire()
        {
            Action[] due = [.. _pending];
            _pending.Clear();
            foreach (Action action in due)
            {
                action();
            }
        }

        private void Start(Action action)
        {
            TimersStarted++;
            _pending.Add(action);
        }

        private sealed class Timer(Action start) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    start();
                }

                return true;
            }

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
