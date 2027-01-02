using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>Filters in one line; a fade at the end and two arrows show when it overflows.</summary>
public sealed partial class ChipRow : UserControl
{
    private const double FadeShare = 0.06;

    public ChipRow() => InitializeComponent();

    private bool IsOverflowing => Chips.ActualWidth > ActualWidth + 1;

    internal void Show(IReadOnlyList<Chip> chips, IStrings strings, Action<Chip> onSelect)
    {
        ToolTipService.SetToolTip(LeftArrow, strings.GetString(StringKeys.ScrollLeft));
        ToolTipService.SetToolTip(RightArrow, strings.GetString(StringKeys.ScrollRight));
        bool isNewSet = Chips.Children.Count != chips.Count;
        Chips.Children.Clear();
        foreach (Chip chip in chips)
        {
            ToggleButton button = new()
            {
                Content = chip.Title,
                IsChecked = chip.IsSelected,
                Style = AppResources.Style("ChipStyle"),
                AllowFocusOnInteraction = false,
            };
            button.Click += (_, _) =>
            {
                // A click flips the button by itself; the page decides what is selected.
                button.IsChecked = chip.IsSelected;
                onSelect(chip);
            };
            Chips.Children.Add(button);
        }

        if (isNewSet)
        {
            _ = Scroller.ChangeView(0, null, null, disableAnimation: true);
        }
    }

    private void Update()
    {
        bool isOverflowing = IsOverflowing;
        Arrows.Visibility = isOverflowing ? Visibility.Visible : Visibility.Collapsed;
        LeftArrow.IsEnabled = Scroller.HorizontalOffset > 1;
        RightArrow.IsEnabled = Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1;
        Fade.Visibility = isOverflowing && RightArrow.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        Fade.Width = Scroller.ActualWidth * FadeShare;
    }

    /// <summary>A page of the line, with a chip at the leading edge.</summary>
    private void Scroll(int direction)
    {
        double target = Math.Clamp(Scroller.HorizontalOffset + (direction * Scroller.ViewportWidth), 0, Scroller.ScrollableWidth);
        double edge = 0;
        foreach (UIElement chip in Chips.Children)
        {
            if (chip.ActualOffset.X > target + 1)
            {
                break;
            }

            edge = chip.ActualOffset.X;
        }

        _ = Scroller.ChangeView(edge, null, null, !MotionHelper.AreAnimationsEnabled);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Update();

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e) => Update();

    private void OnWheel(object sender, PointerRoutedEventArgs e) => WheelPassThrough.Apply(Scroller, e);

    private void OnLeftClick(object sender, RoutedEventArgs e) => Scroll(-1);

    private void OnRightClick(object sender, RoutedEventArgs e) => Scroll(1);
}
