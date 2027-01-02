using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RutaWave.Presentation.Localization;
using Windows.System;

namespace RutaWave.App.Components;

/// <summary>The "Filter" field of the library, playlist and album pages.</summary>
public sealed partial class FilterField : UserControl
{
    public FilterField() => InitializeComponent();

    public event EventHandler? TextChanged;

    public string Text
    {
        get => Box.Text;
        set => Box.Text = value;
    }

    /// <summary>The rest of a list is loading, so matches may still come.</summary>
    public bool IsLoading
    {
        get;
        set
        {
            field = value;
            Update();
        }
    }

    public void FocusText() => Box.Focus(FocusState.Programmatic);

    internal void ApplyStrings(IStrings strings)
    {
        string filter = strings.GetString(StringKeys.Filter);
        Box.PlaceholderText = filter;
        AutomationProperties.SetName(Box, filter);
        AutomationProperties.SetName(Ring, strings.GetString(StringKeys.Loading));
        string clear = strings.GetString(StringKeys.ClearFilter);
        AutomationProperties.SetName(ClearButton, clear);
        ToolTipService.SetToolTip(ClearButton, clear);
    }

    private void Update()
    {
        Ring.IsActive = IsLoading;
        Ring.Visibility = IsLoading ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.Visibility = !IsLoading && Box.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        Update();
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Esc clears the text first and leaves the field on the next press.</summary>
    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape)
        {
            return;
        }

        e.Handled = true;
        if (Box.Text.Length > 0)
        {
            Box.Text = "";
        }
        else
        {
            _ = FocusManager.TryMoveFocus(
                FocusNavigationDirection.Next, new FindNextElementOptions { SearchRoot = XamlRoot.Content });
        }
    }

    private void OnBackgroundPressed(object sender, PointerRoutedEventArgs e)
    {
        FocusText();
        e.Handled = true;
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        Box.Text = "";
        FocusText();
    }
}
