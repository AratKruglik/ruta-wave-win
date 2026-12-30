using System.Diagnostics;
using Windows.System.Power;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace RutaWave.App.Theme;

/// <summary>
/// Reports whether translucent acrylic surfaces are allowed versus the opaque <c>themeBase</c> fallback,
/// combining Transparency effects, battery saver, remote session, and Debug test overrides.
/// </summary>
public static class TransparencyState
{
    private static readonly UISettings? UiSettings = CreateUiSettings();
#if DEBUG
    private static bool _opaqueOverride;
#endif

    static TransparencyState()
    {
        if (UiSettings is not null)
        {
            UiSettings.AdvancedEffectsEnabledChanged += OnAdvancedEffectsEnabledChanged;
        }

        try
        {
            PowerManager.EnergySaverStatusChanged += OnEnergySaverStatusChanged;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"TransparencyState: PowerManager unavailable: {ex.Message}");
        }
    }

    public static event EventHandler? Changed;

    public static bool IsAcrylicAllowed
    {
        get
        {
#if DEBUG
            if (_opaqueOverride)
            {
                return false;
            }
#endif
            return IsAdvancedEffectsEnabled() && !IsEnergySaverOn() && !IsRemoteSession();
        }
    }

    public static bool IsOpaque => !IsAcrylicAllowed;

#if DEBUG
    internal static void SetOpaqueOverride(bool opaque)
    {
        if (_opaqueOverride == opaque)
        {
            return;
        }

        _opaqueOverride = opaque;
        Changed?.Invoke(null, EventArgs.Empty);
    }
#endif

    private static UISettings? CreateUiSettings()
    {
        try
        {
            return new UISettings();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"TransparencyState: UISettings unavailable: {ex.Message}");
            return null;
        }
    }

    private static bool IsAdvancedEffectsEnabled()
    {
        try
        {
            return UiSettings?.AdvancedEffectsEnabled ?? false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"TransparencyState: AdvancedEffectsEnabled read failed: {ex.Message}");
            return false;
        }
    }

    private static bool IsEnergySaverOn()
    {
        try
        {
            return PowerManager.EnergySaverStatus == EnergySaverStatus.On;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"TransparencyState: EnergySaverStatus read failed: {ex.Message}");
            return false;
        }
    }

    private static bool IsRemoteSession()
    {
        try
        {
            return PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_REMOTESESSION) != 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"TransparencyState: GetSystemMetrics failed: {ex.Message}");
            return false;
        }
    }

    private static void OnAdvancedEffectsEnabledChanged(UISettings sender, object args) =>
        Changed?.Invoke(null, EventArgs.Empty);

    private static void OnEnergySaverStatusChanged(object? sender, object e) =>
        Changed?.Invoke(null, EventArgs.Empty);
}
