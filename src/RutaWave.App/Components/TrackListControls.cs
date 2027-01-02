using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using Windows.Foundation;
using Windows.System;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;
using DispatcherQueuePriority = Microsoft.UI.Dispatching.DispatcherQueuePriority;

namespace RutaWave.App.Components;

/// <summary>
/// The selection of one list with its keyboard and its bar (macOS <c>.trackSelection</c>): ↑/↓, Shift+↑/↓, Ctrl+A, Esc, Delete and Alt+Shift+↑/↓.
/// The focused row is the cursor, so Enter plays it and Narrator reads it.
/// </summary>
internal sealed class TrackListControls
{
    private readonly IItemHost _host;
    private readonly Func<string, TrackRow?> _rowOf;

    /// <param name="scope">One for a page.</param>
    /// <param name="rowOf">Makes the row of a key, also one that is not on screen.</param>
    public TrackListControls(IItemHost host, SelectionScope scope, Func<string, TrackRow?> rowOf)
        : this(host, new TrackListSelection(scope), rowOf)
    {
    }

    /// <param name="selection">One that a model keeps.</param>
    /// <param name="rowOf">Makes the row of a key, also one that is not on screen.</param>
    public TrackListControls(IItemHost host, TrackListSelection selection, Func<string, TrackRow?> rowOf)
    {
        _host = host;
        _rowOf = rowOf;
        Selection = selection;
    }

    public TrackListSelection Selection { get; }

    /// <summary>For the page to place above the rows.</summary>
    public SelectionBar Bar => field ??= new SelectionBar(_host, this);

    /// <summary>Gets the keys in the order of the list; <see langword="null"/> where nothing can be removed.</summary>
    public Action<IReadOnlyList<string>>? OnRemove { get; private set; }

    /// <summary>A <see cref="StringKeys"/> key.</summary>
    public string RemoveKey { get; init; } = StringKeys.RemoveFromPlaylist;

    /// <summary>Whether the selected rows can be removed.</summary>
    public Func<bool> CanRemove { get; init; } = () => true;

    /// <summary>Moves one row over the selected block, see <see cref="TrackListSelection.BlockMove"/>.</summary>
    public Action<int, int>? OnMove { get; set; }

    public void SetRemove(Action<IReadOnlyList<string>>? onRemove)
    {
        if (OnRemove is null != onRemove is null)
        {
            OnRemove = onRemove;
            Bar.Update();
        }
    }

    /// <summary>Takes the keys pressed inside the part.</summary>
    /// <param name="isPage">Ctrl+A selects this list wherever the focus is in the part.</param>
    public void Listen(UIElement part, bool isPage) => Listen(part, () => this, isPage);

    /// <inheritdoc cref="Listen(UIElement, bool)"/>
    /// <param name="list">The list the part shows now.</param>
    public static void Listen(UIElement part, Func<TrackListControls?> list, bool isPage)
    {
        part.PreviewKeyDown += (_, e) => list()?.OnPreviewKeyDown(e);
        part.KeyDown += (_, e) => list()?.OnKeyDown(e, isPage);
    }

    /// <summary>Rows that get the focus stop short of what covers the edges of the page.</summary>
    /// <param name="content">Inside the scroll viewer: its own handler runs before one of the page.</param>
    public static void KeepClear(UIElement content, Func<(double Top, double Bottom)> covered) =>
        content.BringIntoViewRequested += (_, e) =>
        {
            if (double.IsNaN(e.VerticalAlignmentRatio) && TrackRow.Around(e.OriginalSource) is not null)
            {
                (double top, double bottom) = covered();
                Rect rect = e.TargetRect;
                e.TargetRect = new Rect(rect.X, rect.Y - top, rect.Width, rect.Height + top + bottom);
            }
        };

    public void Remove()
    {
        if (OnRemove is not { } onRemove || Selection.Count == 0 || !CanRemove())
        {
            return;
        }

        IReadOnlyList<string> keys = Selection.SelectedKeys;
        string? next = Selection.Keys.SkipWhile(key => key != keys[0]).FirstOrDefault(key => !Selection.IsSelected(key))
            ?? Selection.Keys.LastOrDefault(key => !Selection.IsSelected(key));
        bool hadFocus = FocusedKey is not null;
        onRemove(keys);
        Selection.Clear();
        if (hadFocus && next is not null)
        {
            FocusLater(next);
        }
    }

    /// <summary>Changes the rows. A focused row that is made anew, as after a move, gets the focus back.</summary>
    public void KeepFocus(Action change)
    {
        string? key = FocusedKey;
        change();
        if (key is not null)
        {
            FocusLater(key);
        }
    }

    private string? FocusedKey =>
        Bar.XamlRoot is { } root ? TrackRow.Around(FocusManager.GetFocusedElement(root))?.KeyIn(Selection) : null;

    /// <summary>The rows change only after the list was laid out again.</summary>
    private void FocusLater(string key) => _ = DispatcherQueue.GetForCurrentThread().TryEnqueue(DispatcherQueuePriority.Low, () =>
    {
        if (FocusedKey != key && Selection.Keys.Contains(key))
        {
            FocusRow(key);
        }
    });

    private void FocusRow(string key)
    {
        if (_rowOf(key) is { } row)
        {
            row.UpdateLayout();
            row.FocusRow();
        }
    }

    /// <summary>The arrows come first here: the repeater around the rows would only move the focus.</summary>
    private void OnPreviewKeyDown(KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Up or VirtualKey.Down && TrackRow.Around(e.OriginalSource)?.KeyIn(Selection) is not null)
        {
            OnKeyDown(e, isPage: false);
        }
    }

    private void OnKeyDown(KeyRoutedEventArgs e, bool isPage)
    {
        // The filter of a page is inside it.
        if (e.Handled || e.OriginalSource is TextBox)
        {
            return;
        }

        bool isCtrl = ModifierKeys.IsDown(VirtualKey.Control);
        bool isShift = ModifierKeys.IsDown(VirtualKey.Shift);
        bool isAlt = ModifierKeys.IsDown(VirtualKey.Menu);
        string? row = TrackRow.Around(e.OriginalSource)?.KeyIn(Selection);
        switch (e.Key)
        {
            case VirtualKey.Up or VirtualKey.Down when isAlt && isShift && !isCtrl && OnMove is not null && Selection.Count > 0:
                if (Selection.BlockMove(isUp: e.Key == VirtualKey.Up) is { } move)
                {
                    OnMove(move.From, move.To);
                    if (row is not null)
                    {
                        FocusLater(row);
                    }
                }

                e.Handled = true;
                break;
            case VirtualKey.Up or VirtualKey.Down when !isAlt && !isCtrl && row is not null:
                Step(row, isUp: e.Key == VirtualKey.Up, isShift);
                e.Handled = true;
                break;
            case VirtualKey.A when isCtrl && !isShift && !isAlt && (row is not null || isPage) && Selection.Keys.Count > 0:
                Selection.SelectAll();
                e.Handled = true;
                break;
            case VirtualKey.Escape when Selection.Count > 0:
                Selection.Clear();
                e.Handled = true;
                break;
            case VirtualKey.Delete or VirtualKey.Back when !isCtrl && !isShift && !isAlt && OnRemove is not null && Selection.Count > 0:
                Remove();
                e.Handled = true;
                break;
        }
    }

    private void Step(string focused, bool isUp, bool isExtending)
    {
        if (Selection.Count == 0)
        {
            // Tab brought the focus to the row, and the step starts from there.
            _ = Selection.Click(focused, isCtrl: false, isShift: false, isMouse: true, clickCount: 1);
        }

        if (Selection.Move(isUp, isExtending) is { } cursor)
        {
            FocusRow(cursor);
        }
    }
}
