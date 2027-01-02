using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Auth;
using RutaWave.Presentation.Account;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Shell;

namespace RutaWave.App.Shell;

/// <summary>The content of the account flyout (macOS <c>AccountView</c>).</summary>
public sealed partial class AccountPanel : UserControl
{
    private readonly ShellViewModel _shell;
    private readonly IStrings _strings;
    private (IReadOnlyList<AccountIdentity> Rows, string? ActivePageId)? _shownRows;

    public AccountPanel(ShellViewModel shell, IStrings strings)
    {
        InitializeComponent();
        _shell = shell;
        _strings = strings;
        FailedText.Text = strings.GetString(StringKeys.CouldntLoadYourAccount);
        RetryButton.Content = strings.GetString(StringKeys.Retry);
        ErrorText.Text = strings.GetString(StringKeys.CouldntClearTheSavedSession);
        SetMenuRow(HistoryButton, StringKeys.History);
        SetMenuRow(SettingsButton, StringKeys.SettingsEllipsis);
        SetMenuRow(SignOutButton, StringKeys.SignOut);
        Update();
    }

    public void Update()
    {
        AccountState state = _shell.Account.State;
        LoadingRing.IsActive = state is AccountState.Loading;
        LoadingRing.Visibility = VisibleIf(state is AccountState.Loading);
        HeaderPanel.Visibility = VisibleIf(state is AccountState.Loaded);
        FailedPanel.Visibility = VisibleIf(state is AccountState.Failed);
        if (state is AccountState.Loaded { Info: var info })
        {
            Avatar.Show(HeaderPicture, info.AvatarUrl, AppResources.Get<double>("AvatarFlyoutSize"));
            NameText.Text = info.Name;
            HandleText.Text = info.Handle ?? "";
            HandleText.Visibility = VisibleIf(info.Handle is not null);
        }

        UpdateIdentities();
        SignOutButton.IsEnabled = !_shell.Session.IsSigningOut;
        ErrorRow.Visibility = VisibleIf(_shell.HasSignOutError);
    }

    private void UpdateIdentities()
    {
        IReadOnlyList<AccountIdentity> rows = _shell.Account.Rows(_shell.ActivePageId, _strings.GetString(StringKeys.PersonalProfile));
        // Rebuilt only when they differ, so a row keeps the keyboard focus through other updates.
        if (_shownRows is { } shown && shown.ActivePageId == _shell.ActivePageId && shown.Rows.SequenceEqual(rows))
        {
            return;
        }

        _shownRows = (rows, _shell.ActivePageId);
        IdentityRows.Children.Clear();
        foreach (AccountIdentity identity in rows)
        {
            IdentityRows.Children.Add(MakeIdentityRow(identity, identity.PageId == _shell.ActivePageId));
        }

        IdentitySection.Visibility = VisibleIf(rows.Count > 0);
    }

    private Button MakeIdentityRow(AccountIdentity identity, bool isActive)
    {
        double size = AppResources.Get<double>("AvatarIdentitySize");
        PersonPicture picture = new() { Width = size, Height = size };
        AutomationProperties.SetAccessibilityView(picture, AccessibilityView.Raw);
        Avatar.Show(picture, identity.AvatarUrl, size);

        TextBlock name = new()
        {
            Text = identity.Name,
            Style = AppResources.Style("BodyTextStyle"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(name, 1);

        Grid content = new() { ColumnSpacing = AppResources.Get<double>("Space8") };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.Children.Add(picture);
        content.Children.Add(name);
        if (isActive)
        {
            FontIcon checkMark = new()
            {
                Glyph = AppResources.Get<string>("IconCheckMarkGlyph"),
                FontSize = AppResources.Get<double>("IconRowSize"),
            };
            Grid.SetColumn(checkMark, 2);
            content.Children.Add(checkMark);
        }

        Button row = new() { Content = content };
        SetMenuRowLayout(row);
        AutomationProperties.SetName(row, identity.Name);
        if (isActive)
        {
            AutomationProperties.SetItemStatus(row, _strings.GetString(StringKeys.Selected));
        }

        row.Click += (_, _) => _shell.SelectIdentity(identity);
        return row;
    }

    private void SetMenuRow(Button button, string key)
    {
        button.Content = new TextBlock
        {
            Text = _strings.GetString(key),
            Style = AppResources.Style("BodyTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(button, _strings.GetString(key));
        SetMenuRowLayout(button);
    }

    private static void SetMenuRowLayout(Button button)
    {
        button.Style = AppResources.Style("IconButtonHighlightStyle");
        button.MinHeight = AppResources.Get<double>("HitTargetMinSize");
        double side = AppResources.Get<double>("Space8");
        button.Padding = new Thickness(side, 0, side, 0);
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void OnRetryClick(object sender, RoutedEventArgs e) => _shell.RetryAccount();

    private void OnHistoryClick(object sender, RoutedEventArgs e) => _shell.OpenHistory();

    private void OnSignOutClick(object sender, RoutedEventArgs e) => _ = _shell.SignOutAsync();
}
