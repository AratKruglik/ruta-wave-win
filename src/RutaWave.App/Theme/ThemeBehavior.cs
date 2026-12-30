using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using RutaWave.Presentation.Theme;

namespace RutaWave.App.Theme;

/// <summary>
/// Attached behaviors centralizing shared button hover/press/disabled feedback, pointing hand cursor
/// lifecycle, and bar button active state.
/// </summary>
public static class ThemeBehavior
{
    private const double UnavailableOpacity = 0.4;
    private const double PressedOpacity = 0.7;
    private const double PressedScale = 0.97;

    [ThreadStatic]
    private static InputSystemCursor? s_handCursor;

    public static readonly DependencyProperty EnableFeedbackProperty =
        DependencyProperty.RegisterAttached(
            "EnableFeedback",
            typeof(bool),
            typeof(ThemeBehavior),
            new PropertyMetadata(false, OnEnableFeedbackChanged));

    public static readonly DependencyProperty UseHandCursorProperty =
        DependencyProperty.RegisterAttached(
            "UseHandCursor",
            typeof(bool),
            typeof(ThemeBehavior),
            new PropertyMetadata(false, OnUseHandCursorChanged));

    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.RegisterAttached(
            "IsActive",
            typeof(bool),
            typeof(ThemeBehavior),
            new PropertyMetadata(false, OnBarStatePropertyChanged));

    public static readonly DependencyProperty IsBarButtonProperty =
        DependencyProperty.RegisterAttached(
            "IsBarButton",
            typeof(bool),
            typeof(ThemeBehavior),
            new PropertyMetadata(false, OnBarStatePropertyChanged));

    private static readonly DependencyProperty IsPressedTokenProperty =
        DependencyProperty.RegisterAttached(
            "IsPressedToken",
            typeof(long),
            typeof(ThemeBehavior),
            new PropertyMetadata(0L));

    private static readonly DependencyProperty HoverStoryboardProperty =
        DependencyProperty.RegisterAttached(
            "HoverStoryboard",
            typeof(Storyboard),
            typeof(ThemeBehavior),
            new PropertyMetadata(null));

    public static bool GetEnableFeedback(DependencyObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return (bool)obj.GetValue(EnableFeedbackProperty);
    }

    public static void SetEnableFeedback(DependencyObject obj, bool value)
    {
        ArgumentNullException.ThrowIfNull(obj);
        obj.SetValue(EnableFeedbackProperty, value);
    }

    public static bool GetUseHandCursor(DependencyObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return (bool)obj.GetValue(UseHandCursorProperty);
    }

    public static void SetUseHandCursor(DependencyObject obj, bool value)
    {
        ArgumentNullException.ThrowIfNull(obj);
        obj.SetValue(UseHandCursorProperty, value);
    }

    public static bool GetIsActive(DependencyObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return (bool)obj.GetValue(IsActiveProperty);
    }

    public static void SetIsActive(DependencyObject obj, bool value)
    {
        ArgumentNullException.ThrowIfNull(obj);
        obj.SetValue(IsActiveProperty, value);
    }

    public static bool GetIsBarButton(DependencyObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return (bool)obj.GetValue(IsBarButtonProperty);
    }

    public static void SetIsBarButton(DependencyObject obj, bool value)
    {
        ArgumentNullException.ThrowIfNull(obj);
        obj.SetValue(IsBarButtonProperty, value);
    }

    private static void OnEnableFeedbackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Control control)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            control.Loaded += OnControlLoaded;
            control.Unloaded += OnControlUnloaded;
            control.IsEnabledChanged += OnControlIsEnabledChanged;
            control.PointerEntered += OnControlPointerEntered;
            control.PointerExited += OnControlPointerExited;
            control.PointerCanceled += OnControlPointerCanceled;

            // ButtonBase marks PointerPressed as handled; IsPressed also covers the keyboard.
            if (control is ButtonBase button)
            {
                button.SetValue(
                    IsPressedTokenProperty,
                    button.RegisterPropertyChangedCallback(ButtonBase.IsPressedProperty, OnIsPressedChanged));
            }

            if (control is ToggleButton toggle)
            {
                toggle.Checked += OnToggleStateChanged;
                toggle.Unchecked += OnToggleStateChanged;
            }
        }
        else
        {
            control.Loaded -= OnControlLoaded;
            control.Unloaded -= OnControlUnloaded;
            control.IsEnabledChanged -= OnControlIsEnabledChanged;
            control.PointerEntered -= OnControlPointerEntered;
            control.PointerExited -= OnControlPointerExited;
            control.PointerCanceled -= OnControlPointerCanceled;

            if (control is ButtonBase button)
            {
                button.UnregisterPropertyChangedCallback(
                    ButtonBase.IsPressedProperty,
                    (long)button.GetValue(IsPressedTokenProperty));
            }

            if (control is ToggleButton toggle)
            {
                toggle.Checked -= OnToggleStateChanged;
                toggle.Unchecked -= OnToggleStateChanged;
            }
        }
    }

    private static void OnUseHandCursorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Control control)
        {
            UpdateCursor(control, isHovering: false);
        }
    }

    private static void OnBarStatePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Control control)
        {
            UpdateBarState(control);
        }
    }

    private static void OnControlLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Control control)
        {
            ApplyEnabledOpacity(control);
            UpdateBarState(control);
        }
    }

    private static void OnControlUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is Control control)
        {
            ResetPressState(control);
            SetHoverOpacity(control, isHovering: false, animate: false);
            UpdateCursor(control, isHovering: false);
        }
    }

    private static void OnControlIsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }

        ApplyEnabledOpacity(control);
        if (!control.IsEnabled)
        {
            ResetPressState(control);
            SetHoverOpacity(control, isHovering: false, animate: false);
            UpdateCursor(control, isHovering: false);
        }
    }

    private static void OnControlPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Control control || !control.IsEnabled)
        {
            return;
        }

        SetHoverOpacity(control, isHovering: true, animate: true);
        UpdateCursor(control, isHovering: true);
    }

    private static void OnControlPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }

        SetHoverOpacity(control, isHovering: false, animate: true);
        UpdateCursor(control, isHovering: false);
    }

    private static void OnIsPressedChanged(DependencyObject sender, DependencyProperty property)
    {
        if (sender is not ButtonBase button)
        {
            return;
        }

        if (!button.IsPressed || !button.IsEnabled)
        {
            ResetPressState(button);
            return;
        }

        if (GetTemplateRoot(button) is not FrameworkElement root)
        {
            return;
        }

        root.Opacity = PressedOpacity;
        if (MotionHelper.AreAnimationsEnabled && root.FindName("PressScale") is ScaleTransform scale)
        {
            scale.ScaleX = PressedScale;
            scale.ScaleY = PressedScale;
        }
    }

    private static void OnControlPointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Control control)
        {
            UpdateCursor(control, isHovering: false);
        }
    }

    private static void OnToggleStateChanged(object sender, RoutedEventArgs e)
    {
        if (sender is Control control)
        {
            UpdateBarState(control);
        }
    }

    private static void ApplyEnabledOpacity(Control control)
    {
        if (GetTemplateRoot(control) is FrameworkElement root)
        {
            root.Opacity = control.IsEnabled ? 1.0 : UnavailableOpacity;
        }
    }

    private static void ResetPressState(Control control)
    {
        if (GetTemplateRoot(control) is not FrameworkElement root)
        {
            return;
        }

        root.Opacity = control.IsEnabled ? 1.0 : UnavailableOpacity;
        if (root.FindName("PressScale") is ScaleTransform scale)
        {
            scale.ScaleX = 1.0;
            scale.ScaleY = 1.0;
        }
    }

    private static void SetHoverOpacity(Control control, bool isHovering, bool animate)
    {
        if (GetTemplateRoot(control) is not FrameworkElement root)
        {
            return;
        }

        double targetOpacity = isHovering ? 1.0 : 0.0;
        ApplyOpacityTarget(root.FindName("HoverTarget") as UIElement, targetOpacity, animate);
        ApplyOpacityTarget(root.FindName("UnderlineBar") as UIElement, targetOpacity, animate);
    }

    private static void ApplyOpacityTarget(UIElement? element, double targetOpacity, bool animate)
    {
        if (element is null)
        {
            return;
        }

        if (animate && MotionHelper.CreateEaseOutDoubleAnimation(targetOpacity, MotionTokens.HoverSeconds) is { } animation)
        {
            Storyboard storyboard = new();
            Storyboard.SetTarget(animation, element);
            Storyboard.SetTargetProperty(animation, "Opacity");
            storyboard.Children.Add(animation);
            storyboard.Begin();
            element.SetValue(HoverStoryboardProperty, storyboard);
        }
        else
        {
            // A finished animation still holds its value over a local one until it is stopped.
            (element.GetValue(HoverStoryboardProperty) as Storyboard)?.Stop();
            element.ClearValue(HoverStoryboardProperty);
            element.Opacity = targetOpacity;
        }
    }

    private static void UpdateCursor(Control control, bool isHovering)
    {
        if (GetTemplateRoot(control) is not CursorGrid cursorGrid)
        {
            return;
        }

        if (isHovering && control.IsEnabled && GetUseHandCursor(control))
        {
            s_handCursor ??= InputSystemCursor.Create(InputSystemCursorShape.Hand);
            cursorGrid.Cursor = s_handCursor;
        }
        else
        {
            cursorGrid.Cursor = null;
        }
    }

    private static void UpdateBarState(Control control)
    {
        if (!GetIsBarButton(control) || GetTemplateRoot(control) is not FrameworkElement root)
        {
            return;
        }

        bool isActive = GetIsActive(control) || (control is ToggleButton { IsChecked: true });
        double opacity = isActive ? 1.0 : 0.0;

        // Both carry theme brushes, so a contrast theme swaps the fill for the ring without a state update.
        if (root.FindName("ActiveBackground") is UIElement activeBackground)
        {
            activeBackground.Opacity = opacity;
        }

        if (root.FindName("ActiveRing") is UIElement activeRing)
        {
            activeRing.Opacity = opacity;
        }
    }

    private static FrameworkElement? GetTemplateRoot(Control control) =>
        VisualTreeHelper.GetChildrenCount(control) > 0
            ? VisualTreeHelper.GetChild(control, 0) as FrameworkElement
            : null;
}
