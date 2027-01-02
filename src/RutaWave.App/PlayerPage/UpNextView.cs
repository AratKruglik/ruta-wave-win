using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Entity;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using Windows.ApplicationModel.DataTransfer;

namespace RutaWave.App.PlayerPage;

/// <summary>The queue with what it plays from, the radio filters and "Save" (macOS <c>UpNextView</c>).</summary>
internal sealed partial class UpNextView : UserControl
{
    private const int SkeletonRows = 6;
    private const double ScrollEdge = 48;

    private readonly UpNextViewModel _model;
    private readonly NavigationModel _navigation;
    private readonly IItemHost _items;
    private readonly Border _source = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _save;
    private readonly ChipRow _chips = new() { Margin = new Thickness(0, AppResources.Get<double>("Space12"), 0, 0) };
    private readonly Grid _area;
    private readonly ScrollViewer _scroller;
    private readonly ItemsRepeater _repeater;
    private readonly RepeaterItems _rows;
    private readonly ReorderArea _reorder;
    private FrameworkElement? _message;
    private UpNextState? _shownState;

    public UpNextView(UpNextViewModel model, NavigationModel navigation, IItemHost items)
    {
        _model = model;
        _navigation = navigation;
        _items = items;
        IsTabStop = false;
        _save = MakeSaveButton();

        _repeater = new ItemsRepeater
        {
            Layout = new StackLayout(),
            ItemTemplate = new ItemViewFactory(ShowRow),
            TabFocusNavigation = Microsoft.UI.Xaml.Input.KeyboardNavigationMode.Local,
            XYFocusKeyboardNavigation = Microsoft.UI.Xaml.Input.XYFocusKeyboardNavigationMode.Enabled,
        };
        AutomationProperties.SetName(_repeater, Strings.GetString(StringKeys.UpNext));
        _rows = new RepeaterItems(_repeater) { IsShown = true };
        Tracks = new TrackListControls(items, model.Selection, RowOf)
        {
            RemoveKey = StringKeys.RemoveFromQueue,
            CanRemove = () => _model.CanEdit,
        };
        Tracks.SetRemove(model.Remove);
        _scroller = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _reorder = new ReorderArea(
            _repeater, _scroller, () => RowHeight, index => _model.Rows[index].Key, () => _rows.Count, (_, target) => _model.DropRow(target))
        {
            TopScrollEdge = ScrollEdge,
            BottomScrollEdge = ScrollEdge,
        };
        _scroller.Content = _reorder;

        // A drop needs a surface, also below the last row.
        _area = new Grid
        {
            Margin = new Thickness(0, AppResources.Get<double>("Space12"), 0, 0),
            Background = AppResources.Get<Brush>("TransparentBrush"),
            AllowDrop = true,
        };
        _area.Children.Add(_scroller);
        _area.DragOver += OnDragOver;
        _area.Drop += OnDrop;

        Grid page = new();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(_chips, 1);
        Grid.SetRow(Tracks.Bar, 2);
        Grid.SetRow(_area, 3);
        page.Children.Add(MakeHeader());
        page.Children.Add(_chips);
        page.Children.Add(Tracks.Bar);
        page.Children.Add(_area);
        Content = page;

        model.PropertyChanged += OnModelChanged;
        model.CenterRequested += OnCenterRequested;
        ShowSource();
        ShowChips();
        ShowRows();
        ShowState();
        ShowCanEdit();
    }

    public TrackListControls Tracks { get; }

    private static double RowHeight => AppResources.Get<double>("RowHeightCompact");

    private IStrings Strings => _items.Strings;

    public void Close()
    {
        _model.PropertyChanged -= OnModelChanged;
        _model.CenterRequested -= OnCenterRequested;
    }

    // ---- The model ----

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(UpNextViewModel.Rows):
                ShowRows();
                break;
            case nameof(UpNextViewModel.State):
                ShowState();
                break;
            case nameof(UpNextViewModel.PlayingFrom) or nameof(UpNextViewModel.HasSourcePage) or nameof(UpNextViewModel.IsSourceLoading):
                ShowSource();
                break;
            case nameof(UpNextViewModel.Chips):
                ShowChips();
                break;
            case nameof(UpNextViewModel.CanEdit):
                ShowCanEdit();
                break;
        }
    }

    private void ShowRows()
    {
        Tracks.KeepFocus(() => _rows.Show([.. _model.Rows.Select(row => new TrackEntry(row.Key, row.Song))]));
        _save.IsEnabled = _model.CanSave;
    }

    private void ShowState()
    {
        if (_shownState == _model.State)
        {
            return;
        }

        _shownState = _model.State;
        if (_message is not null)
        {
            _ = _area.Children.Remove(_message);
        }

        _message = _model.State switch
        {
            UpNextState.Loading => MakeSkeleton(),
            UpNextState.Empty => new PanelMessage(
                Strings.GetString(StringKeys.YourQueueIsEmpty), Strings.GetString(StringKeys.PlayASongOrUsePlayNextOrAddToQueue)),
            _ => null,
        };
        if (_message is not null)
        {
            _area.Children.Add(_message);
        }

        _scroller.Visibility = _message is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowCanEdit()
    {
        _chips.IsEnabled = _model.CanEdit;
        Tracks.OnMove = _model.CanEdit ? _model.Step : null;
        _reorder.Accept(_model.CanEdit ? UpNextViewModel.DragSource : null, isComplete: true);
    }

    private void ShowChips()
    {
        _chips.Visibility = _model.Chips.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        QueueChip[] chips = [.. _model.Chips];
        Chip[] shown = [.. chips.Select(chip => new Chip(chip.Title, IsSelected: chip.IsSelected, WatchTarget: chip.Target))];
        _chips.Show(shown, Strings, chip =>
        {
            if (chips.FirstOrDefault(match => match.Target == chip.WatchTarget) is { } match)
            {
                _model.SelectChip(match);
            }
        });
    }

    private void OnCenterRequested(object? sender, bool isAnimated) =>
        // The page or the tab may become visible only after this event.
        _ = DispatcherQueue.TryEnqueue(() => Center(isAnimated));

    private void Center(bool isAnimated)
    {
        if (_model.CurrentIndex is not { } index || !_model.IsPageVisible || Visibility == Visibility.Collapsed)
        {
            return;
        }

        _scroller.UpdateLayout();
        double top = (index * RowHeight) - ((_scroller.ViewportHeight - RowHeight) / 2);
        _ = _scroller.ChangeView(null, Math.Max(top, 0), null, disableAnimation: !isAnimated || !MotionHelper.AreAnimationsEnabled);
    }

    // ---- The header ----

    private Grid MakeHeader()
    {
        StackPanel from = new() { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        from.Children.Add(new TextBlock
        {
            Text = Strings.GetString(StringKeys.PlayingFrom),
            Style = AppResources.Style("CaptionTextStyle"),
            Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
        });
        from.Children.Add(_source);

        Grid header = new() { ColumnSpacing = AppResources.Get<double>("Space12") };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_save, 1);
        header.Children.Add(from);
        header.Children.Add(_save);
        return header;
    }

    private void ShowSource()
    {
        if (_model.PlayingFrom is not { } name)
        {
            _source.Child = new Border
            {
                Width = AppResources.Get<double>("SourcePlaceholderWidth"),
                Height = AppResources.Get<double>("Space16"),
                Background = AppResources.Get<Brush>("SurfaceFillBrush"),
                CornerRadius = new CornerRadius(AppResources.Get<double>("Space8")),
                Opacity = _model.IsSourceLoading ? 1 : 0,
            };
            return;
        }

        TextBlock title = new()
        {
            Text = name,
            Style = AppResources.Style("TitleTextStyle"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };
        if (!_model.HasSourcePage)
        {
            _source.Child = title;
            return;
        }

        title.Foreground = AppResources.Get<Brush>("AccentLinkBrush");
        Button link = new() { Content = title, Style = AppResources.Style("LinkButtonStyle") };
        AutomationProperties.SetName(link, name);
        link.Click += (_, _) => _model.OpenSource();
        _source.Child = link;
    }

    private Button MakeSaveButton()
    {
        MenuFlyoutItem create = new() { Text = Strings.GetString(StringKeys.NewPlaylistEllipsis) };
        create.Click += (_, _) => Save(isNew: true);
        MenuFlyoutItem add = new() { Text = Strings.GetString(StringKeys.AddToPlaylistEllipsis) };
        add.Click += (_, _) => Save(isNew: false);
        string help = Strings.GetString(StringKeys.SaveTheQueueAsAPlaylist);
        Button save = new()
        {
            Content = Strings.GetString(StringKeys.Save),
            Style = AppResources.Style("PillButtonStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            Flyout = new MenuFlyout
            {
                Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight,
                Items = { create, add },
            },
        };
        AutomationProperties.SetName(save, help);
        ToolTipService.SetToolTip(save, help);
        return save;
    }

    private void Save(bool isNew)
    {
        IReadOnlyList<VideoId> songs = _model.SongsToSave;
        if (songs.Count == 0 || !_items.AllowsAccountAction(_save, StringKeys.SignInToAddSongsToPlaylists))
        {
            return;
        }

        if (isNew)
        {
            _navigation.RequestNewPlaylist(songs);
        }
        else
        {
            _items.AddToPlaylist(_save, songs);
        }
    }

    // ---- Rows ----

    private static StackPanel MakeSkeleton()
    {
        StackPanel rows = new();
        for (int i = 0; i < SkeletonRows; i++)
        {
            rows.Children.Add(Skeleton.TrackRow(TrackRowDensity.Compact));
        }

        AutomationProperties.SetAccessibilityView(rows, AccessibilityView.Raw);
        return rows;
    }

    private TrackRow ShowRow(object data, ItemViewPool pool)
    {
        (string key, Track song, _) = (TrackEntry)data;
        TrackRow row = pool.Take<TrackRow>();
        row.Show(
            song,
            new TrackRowOptions(
                TrackRowDensity.Compact,
                // The same song can be in the queue twice.
                IsCurrent: _ => key == _model.CurrentKey,
                List: _model.Selection,
                Key: key,
                Place: new ItemPlace.QueueRow(),
                OnAction: action => Perform(action, key),
                SourcePlaylistId: UpNextViewModel.DragSource,
                OnPlay: () => _model.Jump(key)),
            _items);
        return row;
    }

    private void Perform(ItemAction action, string key)
    {
        switch (action)
        {
            case ItemAction.PlayNext:
                _model.PlayNext(key);
                break;
            case ItemAction.RemoveFromQueue:
                _model.Remove([key]);
                break;
        }
    }

    private TrackRow? RowOf(string key) =>
        _model.Rows.ToList().FindIndex(row => row.Key == key) is >= 0 and var index ? _repeater.GetOrCreateElement(index) as TrackRow : null;

    // ---- Songs dropped on the list go to its end; its own rows move (see ReorderArea) ----

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.Handled || ItemDrag.Hovering(e) is not { } drag || !_model.CanEdit)
        {
            return;
        }

        e.Handled = true;
        bool isOwn = drag.SourcePlaylistId == UpNextViewModel.DragSource;
        e.AcceptedOperation = isOwn ? DataPackageOperation.Move : DataPackageOperation.Copy;
        e.DragUIOverride.IsCaptionVisible = !isOwn;
        if (!isOwn)
        {
            e.DragUIOverride.Caption = Strings.GetString(StringKeys.AddToQueue);
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        e.Handled = true;
        if (await ItemDrag.ReadAsync(e) is not { } drag)
        {
            return;
        }

        if (drag.SourcePlaylistId == UpNextViewModel.DragSource)
        {
            _model.DropRow(new Presentation.Entity.PlaylistDropTarget.ListEnd());
        }
        else
        {
            _ = _model.Append(drag);
        }
    }
}
