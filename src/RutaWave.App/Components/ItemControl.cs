using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Theme;

namespace RutaWave.App.Components;

/// <summary>
/// The shared part of cards and rows: follows the host and the selection of its list while shown, and tells when the pointer or the keyboard is on the item.
/// Lists recycle these controls, so nothing of the previous item may stay.
/// </summary>
public abstract partial class ItemControl : UserControl
{
    private bool _isPointerOver;
    private bool _hasFocus;
    private bool _isLoaded;

    /// <summary>Whether the element, such as a focused button, is part of a row or a card.</summary>
    internal static bool IsInside(object? element)
    {
        for (DependencyObject? part = element as DependencyObject; part is not null; part = VisualTreeHelper.GetParent(part))
        {
            if (part is ItemControl)
            {
                return true;
            }
        }

        return false;
    }

    protected ItemControl()
    {
        IsTabStop = false;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        PointerEntered += (_, _) => SetActive(true, _hasFocus);
        PointerExited += (_, _) => SetActive(false, _hasFocus);
        PointerCanceled += (_, _) => SetActive(false, _hasFocus);
        GotFocus += (_, _) => SetActive(_isPointerOver, IsFocusWithin());
        LostFocus += (_, _) => SetActive(_isPointerOver, IsFocusWithin());
    }

    private protected IItemHost? Host { get; private set; }

    /// <summary>The selection of the list around the item.</summary>
    private protected TrackListSelection? Selection { get; private set; }

    private protected bool IsHovering => _isPointerOver;

    /// <summary>Controls that appear on hover appear for the keyboard too.</summary>
    private protected bool ShowsControls => _isPointerOver || _hasFocus;

    private protected void Attach(IItemHost host, TrackListSelection? selection = null)
    {
        if (ReferenceEquals(Host, host) && ReferenceEquals(Selection, selection))
        {
            return;
        }

        if (_isLoaded)
        {
            Unfollow();
        }

        Host = host;
        Selection = selection;
        if (_isLoaded)
        {
            Follow();
        }
    }

    /// <summary>Playback, ratings or the selection changed.</summary>
    private protected abstract void UpdateState();

    /// <summary>The pointer or the focus came or went.</summary>
    private protected abstract void UpdateControls();

    private protected static void Fade(UIElement element, bool isShown) =>
        MotionHelper.Fade(element, isShown ? 1 : 0, MotionTokens.HoverSeconds);

    private protected static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void SetActive(bool isPointerOver, bool hasFocus)
    {
        if (_isPointerOver != isPointerOver || _hasFocus != hasFocus)
        {
            _isPointerOver = isPointerOver;
            _hasFocus = hasFocus;
            UpdateControls();
        }
    }

    private void Follow()
    {
        Host?.Changed += OnHostChanged;
        Selection?.Changed += OnHostChanged;
    }

    private void Unfollow()
    {
        Host?.Changed -= OnHostChanged;
        Selection?.Changed -= OnHostChanged;
    }

    private bool IsFocusWithin()
    {
        if (XamlRoot is null)
        {
            return false;
        }

        for (DependencyObject? element = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
            element is not null;
            element = VisualTreeHelper.GetParent(element))
        {
            if (ReferenceEquals(element, this))
            {
                return true;
            }
        }

        return false;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isLoaded)
        {
            return;
        }

        _isLoaded = true;
        if (Host is not null)
        {
            Follow();
            UpdateState();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!_isLoaded)
        {
            return;
        }

        _isLoaded = false;
        Unfollow();
        SetActive(false, false);
    }

    private void OnHostChanged(object? sender, EventArgs e) => UpdateState();
}
