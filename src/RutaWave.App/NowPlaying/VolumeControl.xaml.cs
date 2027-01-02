using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.App.NowPlaying;

/// <summary>The speaker button, its slider and the wheel over both.</summary>
public sealed partial class VolumeControl : UserControl
{
    private NowPlayingViewModel? _nowPlaying;
    private IStrings? _strings;
    private bool _isPointerOver;
    private bool _isDragging;
    private bool _isUpdating;
    private int _pendingWheel;

    public VolumeControl()
    {
        InitializeComponent();
        PointerEntered += (_, _) => SetPointerOver(true);
        PointerExited += (_, _) => SetPointerOver(false);
        PointerWheelChanged += OnPointerWheelChanged;
        // The keyboard has no hover, so focus on the speaker or the slider shows the slider too.
        GotFocus += (_, _) => UpdateSlider();
        LostFocus += (_, _) => UpdateSlider();
        LevelSlider.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => _isDragging = true), handledEventsToo: true);
        LevelSlider.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(OnSliderReleased), handledEventsToo: true);
        LevelSlider.AddHandler(PointerReleasedEvent, new PointerEventHandler(OnSliderReleased), handledEventsToo: true);
    }

    /// <summary>In a wide bar the slider has a place of its own; otherwise it appears on hover.</summary>
    public bool AlwaysShowsSlider
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                UpdateSlider();
            }
        }
    }

    private double Level => _nowPlaying is { IsMuted: false } model ? model.Volume : 0;

    internal void Attach(NowPlayingViewModel nowPlaying, IStrings strings)
    {
        _nowPlaying = nowPlaying;
        _strings = strings;
        AutomationProperties.SetName(LevelSlider, strings.GetString(StringKeys.Volume));
        MuteButton.Status = () => Level.ToString("P0", strings.Culture);
        Update();
        UpdateSlider();
    }

    internal void Update()
    {
        if (_nowPlaying is null || _strings is null)
        {
            return;
        }

        string label = _strings.GetString(_nowPlaying.IsMuted ? StringKeys.Unmute : StringKeys.Mute);
        AutomationProperties.SetName(MuteButton, label);
        ToolTipService.SetToolTip(MuteButton, label);

        VolumeLevel level = PlayerBarRules.LevelOf(Level);
        SilentIcon.Visibility = VisibleIf(level == VolumeLevel.Silent);
        LowIcon.Visibility = VisibleIf(level == VolumeLevel.Low);
        MediumIcon.Visibility = VisibleIf(level == VolumeLevel.Medium);
        HighIcon.Visibility = VisibleIf(level == VolumeLevel.High);

        // The page reports each step of a drag a moment later; following it would pull the thumb back under the pointer.
        if (!_isDragging)
        {
            _isUpdating = true;
            LevelSlider.Value = Level * 100;
            _isUpdating = false;
        }
    }

    private void SetPointerOver(bool isOver)
    {
        _isPointerOver = isOver;
        UpdateSlider();
    }

    private void UpdateSlider()
    {
        bool hasFocus = XamlRoot is not null && FocusManager.GetFocusedElement(XamlRoot) is Control { FocusState: FocusState.Keyboard } focused
            && (ReferenceEquals(focused, MuteButton) || ReferenceEquals(focused, LevelSlider));
        SliderPanel.Visibility = VisibleIf(AlwaysShowsSlider || _isPointerOver || _isDragging || hasFocus);
        SliderPanel.Background = AlwaysShowsSlider ? null : (Brush)Application.Current.Resources["ThemeBaseBrush"];
        SliderPanel.Padding = AlwaysShowsSlider ? default : AppResources.Get<Thickness>("VolumeCapsulePadding");
        SliderHost.Width = AlwaysShowsSlider ? LevelSlider.Width : 0;
        PlaceSlider();
    }

    private void PlaceSlider()
    {
        Canvas.SetTop(SliderPanel, -SliderPanel.Height / 2);
        Canvas.SetLeft(SliderPanel, AlwaysShowsSlider ? 0 : -SliderPanel.ActualWidth);
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void OnSliderPanelSizeChanged(object sender, SizeChangedEventArgs e) => PlaceSlider();

    private void OnSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isUpdating)
        {
            _nowPlaying?.SetVolume(e.NewValue / 100);
        }
    }

    private void OnSliderReleased(object sender, PointerRoutedEventArgs e)
    {
        _isDragging = false;
        UpdateSlider();
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int steps = PlayerBarRules.WheelSteps(e.GetCurrentPoint(this).Properties.MouseWheelDelta, ref _pendingWheel);
        if (steps != 0)
        {
            _nowPlaying?.AdjustVolume(steps);
        }

        e.Handled = true;
    }

    private void OnMuteClick(object sender, RoutedEventArgs e) => _nowPlaying?.ToggleMute();
}
