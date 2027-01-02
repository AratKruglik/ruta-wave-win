using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.NowPlaying;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace RutaWave.App.Entity;

/// <summary>
/// The rows of a playlist and, for the user's own, where dragged rows go: a red line shows the place, and the zone below the last row is the end.
/// Near the top and the bottom of the page a drag scrolls it.
/// </summary>
internal sealed partial class ReorderArea : Grid
{
    private const double ScrollStep = 12;

    private readonly ScrollViewer _scroller;
    private readonly Func<double> _rowHeight;
    private readonly Func<int, string> _keyAt;
    private readonly Func<int> _count;
    private readonly Action<TrackDrag, PlaylistDropTarget> _onDrop;
    private readonly Grid _line = MakeLine();
    private readonly DispatcherTimer _scrolling = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private double _scrollBy;
    private string? _playlistId;
    private bool _isComplete;

    public ReorderArea(
        ItemsRepeater rows,
        ScrollViewer scroller,
        Func<double> rowHeight,
        Func<int, string> keyAt,
        Func<int> count,
        Action<TrackDrag, PlaylistDropTarget> onDrop)
    {
        _scroller = scroller;
        _rowHeight = rowHeight;
        _keyAt = keyAt;
        _count = count;
        _onDrop = onDrop;
        // A drop needs a surface, also between and below the rows.
        Background = AppResources.Get<Brush>("TransparentBrush");
        Children.Add(rows);
        Children.Add(_line);
        DragOver += OnDragOver;
        DragLeave += (_, _) => Stop();
        Drop += OnDrop;
        Unloaded += (_, _) => Stop();
        _scrolling.Tick += (_, _) => _scroller.ChangeView(null, _scroller.VerticalOffset + _scrollBy, null, disableAnimation: true);
    }

    /// <summary>How near the top of the page a drag scrolls it. The title bar covers about half.</summary>
    public double TopScrollEdge { get; init; } = 128;

    /// <summary>The same for the bottom, where the player bar is.</summary>
    public double BottomScrollEdge { get; init; } = 256;

    /// <param name="playlistId">The browse id of the user's own playlist, or the mark of another list whose rows move; <see langword="null"/> where rows do not move.</param>
    /// <param name="isComplete">Every row is loaded, so the place after the last one is known.</param>
    public void Accept(string? playlistId, bool isComplete)
    {
        _playlistId = playlistId;
        _isComplete = isComplete;
        AllowDrop = playlistId is not null;
        Padding = new Thickness(0, 0, 0, playlistId is not null && isComplete && _count() > 0 ? AppResources.Get<double>("DropEndZoneHeight") : 0);
    }

    private static Grid MakeLine()
    {
        double height = AppResources.Get<double>("DropIndicatorHeight");
        double cap = AppResources.Get<double>("DropIndicatorCapSize");
        Brush brush = AppResources.Get<Brush>("BrandRedBrush");
        Grid line = new() { Height = cap, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        line.Children.Add(new Rectangle { Height = height, Fill = brush, VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new Ellipse { Width = cap, Height = cap, Fill = brush, HorizontalAlignment = HorizontalAlignment.Left });
        return line;
    }

    private bool Accepts(TrackDrag? drag) => drag is { SetVideoIds.Count: > 0 } && _playlistId is not null && drag.SourcePlaylistId == _playlistId;

    private PlaylistDropTarget? TargetAt(double y)
    {
        int count = _count();
        double height = _rowHeight();
        int index = (int)Math.Floor(Math.Max(y, 0) / height);
        return count == 0 ? null
            : index >= count ? _isComplete ? new PlaylistDropTarget.ListEnd() : null
            : PlaylistDropTarget.Resolve(_keyAt(index), y - (index * height), height, _isComplete || index < count - 1);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        // Songs from elsewhere have no place in the order of the playlist.
        if (!Accepts(ItemDrag.Hovering(e)))
        {
            return;
        }

        e.Handled = true;
        double y = e.GetPosition(this).Y;
        PlaylistDropTarget? target = TargetAt(y);
        e.AcceptedOperation = target is null ? DataPackageOperation.None : DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = false;
        ShowLine(target, y);
        ScrollNearEdge(e.GetPosition(_scroller).Y);
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        PlaylistDropTarget? target = TargetAt(e.GetPosition(this).Y);
        Stop();
        e.Handled = true;
        if (target is not null && await ItemDrag.ReadAsync(e) is { } drag && Accepts(drag))
        {
            _onDrop(drag, target);
        }
    }

    private void ShowLine(PlaylistDropTarget? target, double y)
    {
        double height = _rowHeight();
        double? top = target switch
        {
            PlaylistDropTarget.Before => Math.Floor(y / height) * height,
            PlaylistDropTarget.After => (Math.Floor(y / height) + 1) * height,
            PlaylistDropTarget.ListEnd => _count() * height,
            _ => null,
        };
        _line.Visibility = top is null ? Visibility.Collapsed : Visibility.Visible;
        _line.Margin = new Thickness(0, (top ?? 0) - (_line.Height / 2), 0, 0);
    }

    private void ScrollNearEdge(double y)
    {
        _scrollBy = y < TopScrollEdge ? -ScrollStep : y > _scroller.ViewportHeight - BottomScrollEdge ? ScrollStep : 0;
        if (_scrollBy == 0)
        {
            _scrolling.Stop();
        }
        else if (!_scrolling.IsEnabled)
        {
            _scrolling.Start();
        }
    }

    private void Stop()
    {
        _scrolling.Stop();
        _line.Visibility = Visibility.Collapsed;
    }
}
