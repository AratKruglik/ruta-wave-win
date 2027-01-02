using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Animation;
using RutaWave.Presentation.Theme;
using Windows.UI.ViewManagement;

namespace RutaWave.App.Theme;

/// <summary>
/// Tracks Windows Animation effects (<see cref="UISettings.AnimationsEnabled"/>) and creates
/// eased animations matching <c>docs/01-porting-map.md</c> §3.4.
/// </summary>
public static class MotionHelper
{
    private static readonly DependencyProperty FadeStoryboardProperty =
        DependencyProperty.RegisterAttached("FadeStoryboard", typeof(Storyboard), typeof(MotionHelper), new PropertyMetadata(null));

    private static readonly UISettings? UiSettings = CreateUiSettings();
    private static bool _animationsEnabled = ReadAnimationsEnabled();

    static MotionHelper()
    {
        if (UiSettings is not null)
        {
            UiSettings.AnimationsEnabledChanged += OnAnimationsEnabledChanged;
        }
    }

    public static event EventHandler? AnimationsEnabledChanged;

    public static bool AreAnimationsEnabled => _animationsEnabled;

    public static TimeSpan HoverDuration => MotionTokens.ResolveDuration(MotionTokens.HoverSeconds, _animationsEnabled);

    public static TimeSpan PanelDuration => MotionTokens.ResolveDuration(MotionTokens.PanelSeconds, _animationsEnabled);

    public static TimeSpan PageDuration => MotionTokens.ResolveDuration(MotionTokens.PageSeconds, _animationsEnabled);

    public static TimeSpan PageSettledDuration => MotionTokens.ResolveDuration(MotionTokens.PageSettledSeconds, _animationsEnabled);

    public static TimeSpan PushDuration => MotionTokens.ResolveDuration(MotionTokens.PushSeconds, _animationsEnabled);

    public static TimeSpan ToastDuration => MotionTokens.ResolveDuration(MotionTokens.ToastSeconds, _animationsEnabled);

    public static TimeSpan ToastActionDuration => MotionTokens.ResolveDuration(MotionTokens.ToastActionSeconds, _animationsEnabled);

    public static DoubleAnimation? CreateEaseOutDoubleAnimation(double to, double durationSeconds, bool useCubic = false)
    {
        if (!_animationsEnabled)
        {
            return null;
        }

        EasingFunctionBase easing = useCubic
            ? new CubicEase { EasingMode = EasingMode.EaseOut }
            : new CircleEase { EasingMode = EasingMode.EaseOut };

        return new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromSeconds(durationSeconds)),
            EasingFunction = easing,
        };
    }

    /// <summary>Fades an element, or sets its opacity at once when animations are off or nobody sees it.</summary>
    public static void Fade(UIElement element, double opacity, double durationSeconds)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element is FrameworkElement { IsLoaded: true }
            && CreateEaseOutDoubleAnimation(opacity, durationSeconds) is { } animation)
        {
            Storyboard storyboard = new();
            Storyboard.SetTarget(animation, element);
            Storyboard.SetTargetProperty(animation, "Opacity");
            storyboard.Children.Add(animation);
            storyboard.Begin();
            element.SetValue(FadeStoryboardProperty, storyboard);
        }
        else
        {
            SetOpacity(element, opacity);
        }
    }

    /// <summary>A finished animation still holds its value over a local one until it is stopped.</summary>
    public static void SetOpacity(UIElement element, double opacity)
    {
        ArgumentNullException.ThrowIfNull(element);
        (element.GetValue(FadeStoryboardProperty) as Storyboard)?.Stop();
        element.ClearValue(FadeStoryboardProperty);
        element.Opacity = opacity;
    }

    private static UISettings? CreateUiSettings()
    {
        try
        {
            return new UISettings();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"MotionHelper: UISettings unavailable: {ex.Message}");
            return null;
        }
    }

    private static bool ReadAnimationsEnabled()
    {
        try
        {
            return UiSettings?.AnimationsEnabled ?? true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"MotionHelper: failed to read AnimationsEnabled: {ex.Message}");
            return true;
        }
    }

    private static void OnAnimationsEnabledChanged(UISettings sender, UISettingsAnimationsEnabledChangedEventArgs args)
    {
        _animationsEnabled = ReadAnimationsEnabled();
        AnimationsEnabledChanged?.Invoke(null, EventArgs.Empty);
    }
}
