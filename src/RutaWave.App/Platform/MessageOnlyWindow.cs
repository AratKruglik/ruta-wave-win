using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace RutaWave.App.Platform;

/// <summary>A window that is never shown: the parent of a headless WebView2 controller (<c>HWND_MESSAGE</c>, ADR 0002).</summary>
internal sealed class MessageOnlyWindow : IDisposable
{
    private const nint HwndMessage = -3;
    private const uint WsExNoActivate = 0x08000000;
    private const uint WsPopup = 0x80000000;

    private nint _hwnd;

    public MessageOnlyWindow(string name)
    {
        _hwnd = CreateWindowExW(WsExNoActivate, "STATIC", name, WsPopup, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
        if (_hwnd == 0)
        {
            int error = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"Failed to create message-only window (Win32 error {error}).");
        }
    }

    public CoreWebView2ControllerWindowReference Reference =>
        CoreWebView2ControllerWindowReference.CreateFromWindowHandle((ulong)(nuint)_hwnd);

    public void Dispose()
    {
        if (_hwnd != 0)
        {
            _ = DestroyWindow(_hwnd);
            _hwnd = 0;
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
