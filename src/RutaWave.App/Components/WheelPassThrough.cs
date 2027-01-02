using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace RutaWave.App.Components;

/// <summary>Lets a plain mouse wheel scroll the page: a viewer that only scrolls sideways would take it for itself.</summary>
internal static class WheelPassThrough
{
    /// <summary>Call from the wheel event of the viewer's content, before the viewer sees it.</summary>
    public static void Apply(ScrollViewer scroller, PointerRoutedEventArgs e)
    {
        bool isShiftDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        if (isShiftDown || e.GetCurrentPoint(scroller).Properties.IsHorizontalMouseWheel)
        {
            return;
        }

        scroller.HorizontalScrollMode = ScrollMode.Disabled;
        scroller.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, () => scroller.HorizontalScrollMode = ScrollMode.Enabled);
    }
}
