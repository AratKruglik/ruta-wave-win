using Microsoft.UI;
using Microsoft.UI.Windowing;
using RutaWave.AppSettings;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Theme;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace RutaWave.App.Platform;

/// <summary>Restores the main window's size, position and maximised state, keeps its minimum size, and saves what changes.</summary>
internal sealed class MainWindowPlacement
{
    private const double DefaultDpi = 96;

    private readonly AppWindow _window;
    private readonly Preferences _preferences;

    /// <summary>The window as it is when neither maximised nor minimised.</summary>
    private WindowPlacement _normal;
    private bool _opensMaximized;

    public MainWindowPlacement(AppWindow window, Preferences preferences)
    {
        _window = window;
        _preferences = preferences;
        _normal = Restore();
        window.Changed += OnWindowChanged;
    }

    private double Scale => PInvoke.GetDpiForWindow((HWND)Win32Interop.GetWindowFromWindowId(_window.Id)) / DefaultDpi;

    public void MaximizeIfSaved()
    {
        if (_opensMaximized && _window.Presenter is OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }
    }

    /// <summary>Call when the window's scale changed: the presenter counts physical pixels.</summary>
    public void UpdateMinimumSize()
    {
        if (_window.Presenter is OverlappedPresenter presenter)
        {
            double scale = Scale;
            presenter.PreferredMinimumWidth = (int)Math.Round(Metrics.MinWindowWidth * scale);
            presenter.PreferredMinimumHeight = (int)Math.Round(Metrics.MinWindowHeight * scale);
        }
    }

    public void Close() => _window.Changed -= OnWindowChanged;

    private WindowPlacement Restore()
    {
        WindowPlacement? saved = _preferences.WindowPlacement;
        // Without a saved place the system's choice of position stays.
        PointInt32 corner = saved is null ? _window.Position : new PointInt32(saved.X, saved.Y);
        WindowPlacement placement = saved
            ?? new WindowPlacement(corner.X, corner.Y, Metrics.DefaultWindowWidth, Metrics.DefaultWindowHeight, IsMaximized: false);

        // The corner alone can lie just outside the monitor: a snapped window's frame starts past its edge.
        RectInt32 rect = new(corner.X, corner.Y, (int)placement.Width, (int)placement.Height);
        RectInt32 area = DisplayArea.GetFromRect(rect, DisplayAreaFallback.Nearest).WorkArea;
        // Moved first, because the scale is the one of the monitor the window is on.
        _window.Move(new PointInt32(area.X, area.Y));
        WindowFrame frame = WindowLayout.RestoredFrame(placement, Scale, new WindowFrame(area.X, area.Y, area.Width, area.Height));
        UpdateMinimumSize();
        _window.MoveAndResize(new RectInt32(
            (int)Math.Round(frame.X), (int)Math.Round(frame.Y), (int)Math.Round(frame.Width), (int)Math.Round(frame.Height)));
        _opensMaximized = placement.IsMaximized;
        return placement with { X = (int)Math.Round(frame.X), Y = (int)Math.Round(frame.Y), IsMaximized = false };
    }

    private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if ((args.DidPositionChange || args.DidSizeChange || args.DidPresenterChange) && sender.Presenter is OverlappedPresenter presenter)
        {
            Save(presenter.State);
        }
    }

    private void Save(OverlappedPresenterState state)
    {
        switch (state)
        {
            case OverlappedPresenterState.Restored:
                double scale = Scale;
                _normal = new WindowPlacement(
                    _window.Position.X, _window.Position.Y, _window.Size.Width / scale, _window.Size.Height / scale, IsMaximized: false);
                _preferences.WindowPlacement = _normal;
                break;
            case OverlappedPresenterState.Maximized:
                // Win+Shift+arrow moves a maximised window to another monitor; it opens there again.
                RectInt32 current = DisplayArea.GetFromWindowId(_window.Id, DisplayAreaFallback.Nearest).WorkArea;
                RectInt32 normal = DisplayArea.GetFromRect(
                    new RectInt32(_normal.X, _normal.Y, (int)_normal.Width, (int)_normal.Height), DisplayAreaFallback.Nearest).WorkArea;
                if (current != normal)
                {
                    _normal = _normal with { X = current.X, Y = current.Y };
                }

                _preferences.WindowPlacement = _normal with { IsMaximized = true };
                break;
        }
    }
}
