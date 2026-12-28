#if DEBUG
using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Windows.Graphics;
using Player = RutaWave.PlayerEngine.PlayerEngine;

namespace RutaWave.App;

/// <summary>Drives the hidden player by hand (ported from macOS <c>PlayerDebugView.swift</c>). Never shows its page.</summary>
internal sealed class PlayerDebugWindow : Window
{
    private const int MaxLogLines = 500;
    private static readonly TimeSpan TimeLogInterval = TimeSpan.FromSeconds(10);

    private readonly Player _player;
    private readonly TextBlock _state = new() { IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _queue = new() { Spacing = 4 };
    private readonly ListView _log = new() { SelectionMode = ListViewSelectionMode.None };
    private long _lastTimeLogged;
    private bool _isClosed;
    private bool _isMainWindowClosing;

    public PlayerDebugWindow(Player player, AppWindow mainWindow)
    {
        _player = player;
        Title = "Player debug";
        AppWindow.Resize(new SizeInt32(1100, 800));

        TextBox videoId = Field("Video ID");
        TextBox playlistId = Field("Playlist ID");
        TextBox enqueueId = Field("Video ID to enqueue");
        NumberBox seek = Number("Seek to, s", 30, 0, 600);
        NumberBox skip = Number("Skip by, s", 10, -60, 60);
        NumberBox volume = Number("Volume, %", 50, 0, 100);

        StackPanel controls = new() { Spacing = 12, Padding = new Thickness(16) };
        controls.Children.Add(_state);
        controls.Children.Add(Row(videoId, playlistId, Command("Load", () => VideoId.TryCreate(videoId.Text, out VideoId id)
            ? new PlayerCommand.Load(id, PlaylistId.TryCreate(playlistId.Text, out PlaylistId list) ? list : null)
            : null)));
        controls.Children.Add(Row(
            Command("Play", () => new PlayerCommand.Play()),
            Command("Pause", () => new PlayerCommand.Pause()),
            Command("Toggle", () => new PlayerCommand.TogglePlay()),
            Command("Previous", () => new PlayerCommand.Previous()),
            Command("Next", () => new PlayerCommand.Next())));
        controls.Children.Add(Row(
            Command("Mute", () => new PlayerCommand.ToggleMute()),
            Command("Shuffle", () => new PlayerCommand.ToggleShuffle()),
            Command("Repeat", () => new PlayerCommand.CycleRepeat()),
            Command("Like", () => new PlayerCommand.SetLike(LikeStatus.Like)),
            Command("Dislike", () => new PlayerCommand.SetLike(LikeStatus.Dislike)),
            Command("Unlike", () => new PlayerCommand.SetLike(LikeStatus.Indifferent))));
        controls.Children.Add(Row(seek, Command("Seek", () => new PlayerCommand.Seek(seek.Value))));
        controls.Children.Add(Row(skip, Command("Skip", () => new PlayerCommand.Skip(skip.Value))));
        controls.Children.Add(Row(volume, Command("Set volume", () => new PlayerCommand.SetVolume(volume.Value / 100))));
        controls.Children.Add(Row(
            enqueueId,
            Command("Play next", () => Enqueue(enqueueId.Text, playNext: true)),
            Command("Add to end", () => Enqueue(enqueueId.Text, playNext: false))));
        controls.Children.Add(Row(
            Button("Hide main window", mainWindow.Hide),
            Button("Show main window", mainWindow.Show)));
        controls.Children.Add(_queue);

        AutomationProperties.SetName(_log, "Event log");
        ScrollViewer left = new() { Content = controls };
        Grid root = new() { Background = Application.Current.Resources["ApplicationPageBackgroundThemeBrush"] as Brush };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        Grid.SetColumn(_log, 1);
        root.Children.Add(left);
        root.Children.Add(_log);
        Content = root;

        Closed += (_, _) =>
        {
            _isClosed = true;
            if (!_isMainWindowClosing && !mainWindow.IsVisible)
            {
                mainWindow.Show();
            }
        };
        ShowState();
        ShowQueue();
        _ = ReadEventsAsync();
    }

    public void CloseWithMainWindow()
    {
        _isMainWindowClosing = true;
        Close();
    }

    public void AppendLog(string line)
    {
        _log.Items.Add(string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm:ss.fff} {line}"));
        if (_log.Items.Count > MaxLogLines)
        {
            _log.Items.RemoveAt(0);
        }

        _log.ScrollIntoView(_log.Items[^1]);
    }

    private async Task ReadEventsAsync()
    {
        await foreach (PlaybackEvent playbackEvent in _player.Events())
        {
            if (_isClosed)
            {
                return;
            }

            ShowState();
            if (playbackEvent is PlaybackEvent.QueueChanged or PlaybackEvent.Stopped)
            {
                ShowQueue();
            }

            // The page reports time about four times a second, which would flood the log.
            if (playbackEvent is PlaybackEvent.TimeChanged)
            {
                if (Stopwatch.GetElapsedTime(_lastTimeLogged) < TimeLogInterval)
                {
                    continue;
                }

                _lastTimeLogged = Stopwatch.GetTimestamp();
            }

            AppendLog(playbackEvent is PlaybackEvent.QueueChanged queue
                ? $"QueueChanged ({queue.Queue.Count})"
                : playbackEvent.ToString());
        }
    }

    private void ShowState() => _state.Text = string.Create(CultureInfo.InvariantCulture, $"""
        Song: {_player.Song?.Title ?? "none"} - {_player.Song?.Artist}
        Ready / paused / ad / buffering: {_player.IsReady} / {_player.IsPaused} / {_player.IsAd} / {_player.IsBuffering}
        Elapsed: {_player.Elapsed:F1}
        Volume / muted: {_player.Volume:F2} / {_player.IsMuted}
        Like / repeat / shuffle: {_player.Like} / {_player.RepeatMode} / {_player.IsShuffled}
        """);

    private void ShowQueue()
    {
        _queue.Children.Clear();
        _queue.Children.Add(new TextBlock { Text = $"Queue ({_player.Queue.Count})" });
        for (int i = 0; i < _player.Queue.Count; i++)
        {
            int index = i;
            QueueEntry entry = _player.Queue[i];
            Button up = Command("Up", () => new PlayerCommand.MoveQueueItem(index, index - 1));
            up.IsEnabled = index > 0;
            Button down = Command("Down", () => new PlayerCommand.MoveQueueItem(index, index + 1));
            down.IsEnabled = index < _player.Queue.Count - 1;
            Button remove = Command("Remove", () => new PlayerCommand.RemoveQueueItem(index));
            remove.IsEnabled = !entry.IsCurrent;
            _queue.Children.Add(Row(
                Command("Play", () => new PlayerCommand.PlayQueueItem(index)),
                up,
                down,
                remove,
                new TextBlock { Text = entry.IsCurrent ? $"▶ {entry.Title}" : entry.Title, VerticalAlignment = VerticalAlignment.Center }));
        }
    }

    // A typed id that fails the format check sends nothing.
    private Button Command(string title, Func<PlayerCommand?> command) =>
        Button(title, () =>
        {
            if (command() is { } value)
            {
                _player.Send(value);
            }
        });

    private static PlayerCommand.Enqueue? Enqueue(string id, bool playNext) =>
        VideoId.TryCreate(id, out VideoId videoId) ? new PlayerCommand.Enqueue(new EquatableList<VideoId>([videoId]), playNext) : null;

    private static Button Button(string title, Action onClick)
    {
        Button button = new() { Content = title };
        button.Click += (_, _) => onClick();
        return button;
    }

    private static TextBox Field(string header) => new() { Header = header, Width = 200 };

    private static NumberBox Number(string header, double value, double min, double max) =>
        new() { Header = header, Value = value, Minimum = min, Maximum = max, Width = 200 };

    private static StackPanel Row(params UIElement[] children)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (UIElement child in children)
        {
            row.Children.Add(child);
        }

        return row;
    }
}
#endif
