using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using RutaWave.App.Theme;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Theme;
using Windows.System;

namespace RutaWave.App.NowPlaying;

/// <summary>The line on the top edge of the player bar: shows the position, seeks on a click, scrubs on a drag.</summary>
public sealed partial class ProgressLine : UserControl
{
    internal const double StepSeconds = PlayerBarRules.SkipSeconds;

    private readonly double _restingScale =
        AppResources.Get<double>("ProgressHeight") / AppResources.Get<double>("ProgressHoverHeight");

    private double? _pointerX;
    private double? _dragFraction;
    private bool _isActive;
    private bool _announcesNextValue;

    public ProgressLine()
    {
        InitializeComponent();
        Thickness.ScaleY = _restingScale;
        PointerEntered += OnPointerOver;
        PointerMoved += OnPointerOver;
        PointerExited += OnPointerExited;
        PointerPressed += OnPointerPressed;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
        KeyDown += OnKeyDown;
        // The bar behind the line opens the player page on a click.
        Tapped += (_, e) => e.Handled = true;
    }

    /// <summary>The position the user picked, in seconds.</summary>
    public event EventHandler<double>? SeekRequested;

    /// <summary>A step back or forward, in seconds.</summary>
    public event EventHandler<double>? SkipRequested;

    public double Elapsed { get; private set; }

    public double Duration { get; private set; }

    /// <summary>False during an ad and while the duration is unknown.</summary>
    public bool IsSeekable { get; private set; }

    /// <summary>Makes the text Narrator reads from the elapsed time and the duration.</summary>
    internal Func<string, string, string> DescribeValue { get; set; } = (elapsed, duration) => $"{elapsed} / {duration}";

    internal string ValueText => DescribeValue(TimeText.FormatTime(Elapsed), TimeText.FormatTime(Duration));

    public void Update(double elapsed, double duration, bool isAd)
    {
        string before = ValueText;
        Elapsed = elapsed;
        Duration = duration;
        IsSeekable = duration > 0 && !isAd;
        IsEnabled = IsSeekable;
        if (!IsSeekable)
        {
            _dragFraction = null;
        }

        Draw();
        if (_announcesNextValue)
        {
            _announcesNextValue = false;
            (FrameworkElementAutomationPeer.FromElement(this) as ProgressLinePeer)?.RaiseValueChanged(before, ValueText);
        }
    }

    internal void SeekTo(double seconds)
    {
        _announcesNextValue = true;
        SeekRequested?.Invoke(this, seconds);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ProgressLinePeer(this);

    private void Draw()
    {
        double width = Root.ActualWidth;
        double head = width * (_dragFraction ?? PlayerBarRules.PlayedFraction(Elapsed, Duration));
        Played.Width = head;
        Canvas.SetLeft(Knob, head - (Knob.Width / 2));
        Canvas.SetTop(Knob, (AppResources.Get<double>("ProgressHoverHeight") - Knob.Height) / 2);

        bool isActive = IsSeekable && (_pointerX is not null || _dragFraction is not null);
        if (isActive != _isActive)
        {
            _isActive = isActive;
            Animate(Thickness, "ScaleY", isActive ? 1 : _restingScale, value => Thickness.ScaleY = value);
            Animate(Knob, "Opacity", isActive ? 1 : 0, value => Knob.Opacity = value);
        }

        TimeTip.Visibility = isActive && _pointerX is not null ? Visibility.Visible : Visibility.Collapsed;
        if (_pointerX is { } x)
        {
            TimeTipText.Text = TimeText.FormatTime(Duration * PlayerBarRules.Fraction(x, width));
            PlaceTip();
        }
    }

    private void PlaceTip()
    {
        double left = (_pointerX ?? 0) - (TimeTip.ActualWidth / 2);
        Canvas.SetLeft(TimeTip, Math.Clamp(left, 0, Math.Max(Root.ActualWidth - TimeTip.ActualWidth, 0)));
        Canvas.SetTop(TimeTip, -TimeTip.ActualHeight - AppResources.Get<double>("Space4"));
    }

    private static void Animate(DependencyObject target, string property, double to, Action<double> set)
    {
        if (MotionHelper.CreateEaseOutDoubleAnimation(to, MotionTokens.HoverSeconds) is not { } animation)
        {
            set(to);
            return;
        }

        Storyboard storyboard = new();
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        storyboard.Children.Add(animation);
        // Left running it would hold its value over the local one, which a later change without animations sets.
        storyboard.Completed += (_, _) =>
        {
            set(to);
            storyboard.Stop();
        };
        storyboard.Begin();
    }

    private double PointerX(PointerRoutedEventArgs e) => e.GetCurrentPoint(Root).Position.X;

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private void OnTipSizeChanged(object sender, SizeChangedEventArgs e) => PlaceTip();

    private void OnPointerOver(object sender, PointerRoutedEventArgs e)
    {
        _pointerX = PointerX(e);
        if (_dragFraction is not null)
        {
            _dragFraction = PlayerBarRules.Fraction(_pointerX.Value, Root.ActualWidth);
        }

        Draw();
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        // A captured pointer leaves the line while it still drags the knob.
        if (_dragFraction is null)
        {
            _pointerX = null;
            Draw();
        }
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!IsSeekable || !e.GetCurrentPoint(Root).Properties.IsLeftButtonPressed || !CapturePointer(e.Pointer))
        {
            return;
        }

        _pointerX = PointerX(e);
        _dragFraction = PlayerBarRules.Fraction(_pointerX.Value, Root.ActualWidth);
        e.Handled = true;
        Draw();
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_dragFraction is null)
        {
            return;
        }

        double fraction = PlayerBarRules.Fraction(PointerX(e), Root.ActualWidth);
        _dragFraction = null;
        e.Handled = true;
        ReleasePointerCapture(e.Pointer);
        SeekTo(Duration * fraction);
        Draw();
    }

    // Also follows a release; then the drag is over already. Losing the pointer any other way seeks nowhere.
    private void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _dragFraction = null;
        double x = PointerX(e);
        _pointerX = x >= 0 && x <= Root.ActualWidth && e.GetCurrentPoint(Root).Position.Y is var y && y >= 0 && y <= Root.ActualHeight
            ? x
            : null;
        Draw();
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        double step = e.Key switch
        {
            VirtualKey.Right or VirtualKey.Up => StepSeconds,
            VirtualKey.Left or VirtualKey.Down => -StepSeconds,
            _ => 0,
        };
        if (step != 0 && IsSeekable)
        {
            _announcesNextValue = true;
            SkipRequested?.Invoke(this, step);
            e.Handled = true;
        }
    }
}
