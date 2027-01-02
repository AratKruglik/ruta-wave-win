using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using RutaWave.Presentation.NowPlaying;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace RutaWave.App.Components;

/// <summary>
/// Songs and lists dragged inside the app. The drag carries a token and the public link, so another app gets only the link
/// (see <see cref="TrackDragBox"/>).
/// </summary>
internal static class ItemDrag
{
    private const string Format = "RutaWave.Tracks";
    private const double Threshold = 6;

    private static readonly TrackDragBox Box = new();

    /// <summary>For the look of a target under the pointer: reading the token takes a wait.</summary>
    private static TrackDrag? _running;
    private static IAsyncOperation<DataPackageOperation>? _operation;

    /// <param name="payload">What a drag from here carries; <see langword="null"/> for an item that does not drag.</param>
    // CanDrag would do nothing here: the buttons inside the rows and cards capture the pointer first.
    public static void SetSource(UIElement source, Func<TrackDrag?> payload)
    {
        Point? start = null;
        source.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            PointerPoint point = e.GetCurrentPoint(source);
            // A finger scrolls the list.
            start = e.Pointer.PointerDeviceType != PointerDeviceType.Touch && point.Properties.IsLeftButtonPressed ? point.Position : null;
        }), handledEventsToo: true);
        source.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) =>
        {
            PointerPoint point = e.GetCurrentPoint(source);
            if (start is not { } from)
            {
                return;
            }

            if (!point.Properties.IsLeftButtonPressed)
            {
                start = null;
            }
            else if (Math.Abs(point.Position.X - from.X) > Threshold || Math.Abs(point.Position.Y - from.Y) > Threshold)
            {
                start = null;
                if (payload() is { IsValid: true } drag)
                {
                    _ = StartAsync(source, point, drag);
                }
            }
        }), handledEventsToo: true);
        source.DragStarting += (_, e) =>
        {
            if (_running is not { } drag)
            {
                e.Cancel = true;
                return;
            }

            e.Data.SetData(Format, Box.Put(drag));
            e.Data.SetWebLink(drag.ExternalUrl);
            e.Data.SetText(drag.ExternalUrl.AbsoluteUri);
            e.AllowedOperations = DataPackageOperation.Copy | DataPackageOperation.Move | DataPackageOperation.Link;
        };
    }

    /// <summary>For Esc, which goes to the window during a drag and does not end it by itself. False when nothing is dragged.</summary>
    public static bool Cancel()
    {
        if (_operation is not { } operation)
        {
            return false;
        }

        operation.Cancel();
        return true;
    }

    /// <summary>What hovers over a target; <see langword="null"/> for a drag from another app.</summary>
    public static TrackDrag? Hovering(DragEventArgs e) => e.DataView.Contains(Format) ? _running : null;

    /// <summary>What was dropped, checked.</summary>
    public static async Task<TrackDrag?> ReadAsync(DragEventArgs e)
    {
        DataPackageView data = e.DataView;
        if (!data.Contains(Format))
        {
            return null;
        }

        DragOperationDeferral deferral = e.GetDeferral();
        try
        {
            return Box.Get(await data.GetDataAsync(Format) as string);
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            deferral.Complete();
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "A drag that Windows refuses to start is no reason to close the app.")]
    private static async Task StartAsync(UIElement source, PointerPoint point, TrackDrag drag)
    {
        _running = drag;
        try
        {
            _operation = source.StartDragAsync(point);
            _ = await _operation;
        }
        catch (Exception)
        {
        }
        finally
        {
            if (ReferenceEquals(_running, drag))
            {
                _running = null;
                _operation = null;
            }
        }
    }
}
