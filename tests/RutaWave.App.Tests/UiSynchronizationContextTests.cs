using System.Runtime.ExceptionServices;
using Microsoft.UI.Dispatching;
using RutaWave.App.Platform;
using Xunit;

namespace RutaWave.App.Tests;

public sealed class UiSynchronizationContextTests
{
    [Fact]
    public void AWaitOnTheUiThreadGoesThroughTheContext() => OnUiThread(() =>
    {
        using ManualResetEvent signal = new(initialState: false);
        Assert.True(SynchronizationContext.Current!.IsWaitNotificationRequired());
        Assert.False(signal.WaitOne(10));
        ThreadPool.QueueUserWorkItem(_ => signal.Set());
        Assert.True(signal.WaitOne(TimeSpan.FromSeconds(10)));
    });

    [Fact]
    public void AWaitDispatchesNothing() => OnUiThread(() =>
    {
        using ManualResetEvent signal = new(initialState: false);
        bool hasRun = false;
        Assert.True(DispatcherQueue.GetForCurrentThread().TryEnqueue(() => hasRun = true));
        Assert.False(signal.WaitOne(300));
        Assert.False(hasRun);
    });

    private static void OnUiThread(Action test)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            DispatcherQueueController controller = DispatcherQueueController.CreateOnCurrentThread();
            try
            {
                SynchronizationContext.SetSynchronizationContext(new UiSynchronizationContext(controller.DispatcherQueue));
                test();
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(null);
                controller.ShutdownQueue();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
