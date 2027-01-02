using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Theme;

namespace RutaWave.App.Shell;

/// <summary>Shows the one toast of <see cref="ToastCenter"/>; the pointer or the focus on it keeps it open.</summary>
public sealed partial class ToastView : UserControl
{
    private ToastCenter? _toasts;
    private bool _isPointerOver;
    private bool _hasFocus;

    public ToastView()
    {
        InitializeComponent();
        PointerEntered += (_, _) => Hold(pointer: true, _hasFocus);
        PointerExited += (_, _) => Hold(pointer: false, _hasFocus);
        GotFocus += (_, _) => Hold(_isPointerOver, focus: true);
        LostFocus += (_, _) => Hold(_isPointerOver, focus: false);
    }

    internal void Attach(ToastCenter toasts, IStrings strings)
    {
        _toasts = toasts;
        string undo = strings.GetString(StringKeys.Undo);
        UndoButton.Content = undo;
        ToolTipService.SetToolTip(UndoButton, undo);
        toasts.PropertyChanged += OnToastsChanged;
        Update();
    }

    internal void Close()
    {
        if (_toasts is not null)
        {
            _toasts.PropertyChanged -= OnToastsChanged;
        }
    }

    private void OnToastsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ToastCenter.Toast))
        {
            Update();
        }
    }

    private void Update()
    {
        if (_toasts?.Toast is not { } toast)
        {
            _ = HideAsync();
            // A view that is gone reports no leaving pointer, and the next toast must not stay open for it.
            Hold(pointer: false, focus: false);
            return;
        }

        MessageText.Text = toast.Message;
        UndoButton.Visibility = toast.HasUndo ? Visibility.Visible : Visibility.Collapsed;
        if (Visibility == Visibility.Collapsed)
        {
            MotionHelper.SetOpacity(this, 0);
            Visibility = Visibility.Visible;
        }

        IsHitTestVisible = true;
        UndoButton.IsEnabled = true;
        MotionHelper.Fade(this, 1, MotionTokens.HoverSeconds);
        FrameworkElementAutomationPeer.CreatePeerForElement(MessageText)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, toast.Message, nameof(ToastView));
    }

    private async Task HideAsync()
    {
        IsHitTestVisible = false;
        UndoButton.IsEnabled = false;
        MotionHelper.Fade(this, 0, MotionTokens.HoverSeconds);
        await Task.Delay(MotionHelper.HoverDuration);
        if (_toasts?.Toast is null)
        {
            Visibility = Visibility.Collapsed;
        }
    }

    private void Hold(bool pointer, bool focus)
    {
        bool wasHeld = _isPointerOver || _hasFocus;
        _isPointerOver = pointer;
        _hasFocus = focus;
        if (wasHeld != (pointer || focus))
        {
            _toasts?.SetHeld(pointer || focus);
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Capsule.CornerRadius = new CornerRadius(e.NewSize.Height / 2);

    private void OnUndoClick(object sender, RoutedEventArgs e) => _toasts?.Undo();
}
