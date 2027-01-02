using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Library;

/// <summary>The New playlist and Edit playlist dialogs (macOS <c>NewPlaylistSheet</c>).</summary>
internal static class PlaylistDialog
{
    private const int MinDescriptionLines = 3;
    private const int MaxDescriptionLines = 6;

    private static readonly (PlaylistPrivacy Privacy, string TitleKey)[] Privacies =
    [
        (PlaylistPrivacy.Public, StringKeys.Public),
        (PlaylistPrivacy.Unlisted, StringKeys.Unlisted),
        (PlaylistPrivacy.Private, StringKeys.Private),
    ];

    public static ContentDialog Make(PlaylistEditorViewModel model, IStrings strings)
    {
        TextBox title = new() { Header = strings.GetString(StringKeys.Title), Text = model.Title };
        title.TextChanged += (_, _) => model.Title = title.Text;
        TextBlock limit = MakeCaption(model.TitleLimitText);
        TextBlock counter = MakeCaption("");
        AutomationProperties.SetLiveSetting(limit, AutomationLiveSetting.Polite);
        Grid hint = new() { ColumnSpacing = AppResources.Get<double>("Space8") };
        hint.ColumnDefinitions.Add(new ColumnDefinition());
        hint.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(counter, 1);
        hint.Children.Add(limit);
        hint.Children.Add(counter);
        StackPanel titleField = new() { Spacing = AppResources.Get<double>("Space4") };
        titleField.Children.Add(title);
        titleField.Children.Add(hint);

        StackPanel fields = new()
        {
            // The dialog adds its own padding on both sides.
            Width = AppResources.Get<double>("PlaylistDialogWidth") - (2 * AppResources.Get<double>("Space24")),
            Spacing = AppResources.Get<double>("Space16"),
        };
        fields.Children.Add(titleField);
        fields.Children.Add(MakeDescription(model, strings));
        if (model.ShowsPrivacy)
        {
            fields.Children.Add(MakePrivacy(model, strings));
        }

        ContentDialog dialog = new()
        {
            Title = model.Heading,
            Content = fields,
            PrimaryButtonText = model.ConfirmLabel,
            CloseButtonText = strings.GetString(StringKeys.Cancel),
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Opened += (_, _) =>
        {
            _ = title.Focus(FocusState.Programmatic);
            title.Select(title.Text.Length, 0);
        };
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            // It closes once the server took the playlist.
            e.Cancel = true;
            await model.ConfirmAsync();
        };
        model.PropertyChanged += Update;
        dialog.Closed += (_, _) => model.PropertyChanged -= Update;
        Show();
        return dialog;

        void Update(object? sender, PropertyChangedEventArgs e)
        {
            if (model.IsClosed)
            {
                dialog.Hide();
            }

            Show();
        }

        void Show()
        {
            dialog.IsPrimaryButtonEnabled = model.CanConfirm;
            hint.Visibility = model.TitleCounter is null ? Visibility.Collapsed : Visibility.Visible;
            counter.Text = model.TitleCounter ?? "";
            limit.Visibility = model.IsTitleTooLong ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private static TextBlock MakeCaption(string text) => new()
    {
        Text = text,
        Style = AppResources.Style("CaptionTextStyle"),
        Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
        TextWrapping = TextWrapping.Wrap,
    };

    private static TextBox MakeDescription(PlaylistEditorViewModel model, IStrings strings)
    {
        double line = AppResources.Get<double>("DialogLineHeight");
        TextBox description = new()
        {
            Header = strings.GetString(StringKeys.Description),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = model.Description,
        };
        // The heights are of the whole control: the header and the padding take the rest.
        description.MinHeight = ((MinDescriptionLines + 2) * line) + AppResources.Get<double>("Space4");
        description.MaxHeight = ((MaxDescriptionLines + 2) * line) + AppResources.Get<double>("Space4");
        // The control ends its lines with a carriage return, which the server would take for a change.
        description.TextChanged += (_, _) => model.Description = description.Text.ReplaceLineEndings("\n");
        return description;
    }

    private static ComboBox MakePrivacy(PlaylistEditorViewModel model, IStrings strings)
    {
        ComboBox privacy = new() { Header = strings.GetString(StringKeys.Privacy), MinWidth = AppResources.Get<double>("CardSize") };
        foreach ((_, string key) in Privacies)
        {
            privacy.Items.Add(strings.GetString(key));
        }

        privacy.SelectedIndex = Array.FindIndex(Privacies, choice => choice.Privacy == model.Privacy);
        privacy.SelectionChanged += (_, _) => model.Privacy = Privacies[privacy.SelectedIndex].Privacy;
        return privacy;
    }
}
