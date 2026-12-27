using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.Web.WebView2.Core;
using RutaWave.App.WebView;
using RutaWave.Auth;

namespace RutaWave.App.Auth;

/// <summary>
/// Clears the default WebView2 profile's browsing data on sign-out or cancelled sign-in (ADR 0004).
/// If no default-profile WebView2 is currently open, creates a temporary headless controller on a
/// message-only window (<c>HWND_MESSAGE</c>) so sign-out still wipes cookies after a cold relaunch.
/// </summary>
public sealed class WebView2SessionCleaner : IWebSessionCleaner
{
    private const nint HwndMessage = -3;
    private const uint WsExNoActivate = 0x08000000;
    private const uint WsPopup = 0x80000000;

    private readonly WebView2EnvironmentProvider _environmentProvider;
    private readonly DispatcherQueue _dispatcherQueue;

    public WebView2SessionCleaner(
        WebView2EnvironmentProvider environmentProvider,
        DispatcherQueue dispatcherQueue)
    {
        ArgumentNullException.ThrowIfNull(environmentProvider);
        ArgumentNullException.ThrowIfNull(dispatcherQueue);

        _environmentProvider = environmentProvider;
        _dispatcherQueue = dispatcherQueue;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_dispatcherQueue.HasThreadAccess)
        {
            return ClearOnUiThreadAsync();
        }

        TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool enqueued = _dispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                await ClearOnUiThreadAsync();
                tcs.SetResult();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                tcs.SetException(ex);
            }
        });

        if (!enqueued)
        {
            tcs.SetException(new InvalidOperationException("UI dispatcher queue is unavailable."));
        }

        return tcs.Task;
    }

    private async Task ClearOnUiThreadAsync()
    {
        if (_environmentProvider.ActiveProfileProvider?.Invoke() is { } activeProfile)
        {
            await activeProfile.ClearBrowsingDataAsync();
            return;
        }

        CoreWebView2Environment environment = await _environmentProvider.GetEnvironmentAsync();
        nint hwnd = CreateWindowExW(
            WsExNoActivate,
            "STATIC",
            "RutaWaveWebView2Cleaner",
            WsPopup,
            0,
            0,
            0,
            0,
            HwndMessage,
            0,
            0,
            0);

        if (hwnd == 0)
        {
            int error = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"Failed to create message-only window (Win32 error {error}).");
        }

        CoreWebView2Controller? controller = null;
        try
        {
            CoreWebView2ControllerWindowReference windowRef =
                CoreWebView2ControllerWindowReference.CreateFromWindowHandle((ulong)(nuint)hwnd);
            controller = await environment.CreateCoreWebView2ControllerAsync(windowRef);
            await controller.CoreWebView2.Profile.ClearBrowsingDataAsync();
        }
        finally
        {
            controller?.Close();
            _ = DestroyWindow(hwnd);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x,
        int y,
        int nWidth,
        int nHeight,
        nint hWndParent,
        nint hMenu,
        nint hInstance,
        nint lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hWnd);
}
