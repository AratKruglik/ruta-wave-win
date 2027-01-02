using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace RutaWave.App.Platform;

/// <summary>
/// The UI thread's context, whose waits dispatch no window messages. By default a wait on an STA thread does, and WinUI ends the
/// process when a message reaches it in the middle of a layout. Such a wait is not ours to avoid: C#/WinRT takes a lock
/// whenever an event handler is added, and the finalizer may hold it. WPF's context waits the same way.
/// </summary>
internal sealed partial class UiSynchronizationContext : DispatcherQueueSynchronizationContext
{
    private readonly DispatcherQueue _queue;

    public UiSynchronizationContext(DispatcherQueue queue)
        : base(queue)
    {
        _queue = queue;
        SetWaitNotificationRequired();
    }

    public override SynchronizationContext CreateCopy() => new UiSynchronizationContext(_queue);

    public override int Wait(nint[] waitHandles, bool waitAll, int millisecondsTimeout)
    {
        ArgumentNullException.ThrowIfNull(waitHandles);
        WAIT_EVENT result = PInvoke.WaitForMultipleObjects(
            MemoryMarshal.Cast<nint, HANDLE>(waitHandles), waitAll, unchecked((uint)millisecondsTimeout));
        return result == WAIT_EVENT.WAIT_FAILED ? throw new Win32Exception() : (int)result;
    }
}
