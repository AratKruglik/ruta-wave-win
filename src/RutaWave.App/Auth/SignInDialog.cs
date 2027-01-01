using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using RutaWave.App.WebView;
using RutaWave.Auth;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Auth;

/// <summary>
/// Modal dialog hosting Google's sign-in page inside a WebView2 on the shared default profile
/// (ported from macOS <c>SignInView.swift</c> and <c>RootView.swift</c>).
/// </summary>
public sealed class SignInDialog : ContentDialog
{
    private const string MusicUriString = "https://music.youtube.com";
    private const double MinContentWidth = 520;
    private const double MinContentHeight = 640;

    private readonly AuthSession _session;
    private readonly WebView2EnvironmentProvider _environmentProvider;
    private readonly IStrings _strings;
    private readonly WebView2 _webView;
    private readonly Border _errorOverlay;
    private readonly TextBlock _errorMessage;
    private readonly Button _errorActionButton;

    private bool _loadFailed;
    private bool _isCheckingCookies;
    private bool _cookieCheckPending;
    private bool _eventsAttached;
    private bool _closed;
    private Func<CoreWebView2Profile?>? _profileProvider;

    public SignInDialog(
        AuthSession session,
        WebView2EnvironmentProvider environmentProvider,
        IStrings strings,
        XamlRoot xamlRoot)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(environmentProvider);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(xamlRoot);

        _session = session;
        _environmentProvider = environmentProvider;
        _strings = strings;

        XamlRoot = xamlRoot;
        Title = strings.GetString(StringKeys.SignIn);
        CloseButtonText = strings.GetString(StringKeys.Cancel);
        DefaultButton = ContentDialogButton.None;

        // Default ContentDialogMaxWidth in WinUI 3 is 548, which clips the 520×640 sign-in sheet.
        Resources["ContentDialogMaxWidth"] = 720d;
        Resources["ContentDialogMaxHeight"] = 900d;

        Grid root = new()
        {
            Width = MinContentWidth,
            Height = MinContentHeight,
            MinWidth = MinContentWidth,
            MinHeight = MinContentHeight,
        };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        if (_session.IsSessionExpired)
        {
            TextBlock expiredText = new()
            {
                Text = strings.GetString(StringKeys.YourSessionExpiredSignInAgain),
                Style = Application.Current.Resources["BodyTextStyle"] as Style,
                Margin = Application.Current.Resources["ErrorTextBottomMargin"] is Thickness margin ? margin : default,
                TextWrapping = TextWrapping.Wrap,
            };
            Grid.SetRow(expiredText, 0);
            root.Children.Add(expiredText);
        }

        _webView = new WebView2
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Grid.SetRow(_webView, 1);
        root.Children.Add(_webView);

        _errorMessage = new TextBlock
        {
            Style = Application.Current.Resources["TitleTextStyle"] as Style,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };

        _errorActionButton = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _errorActionButton.Click += OnErrorActionClick;

        StackPanel errorStack = new()
        {
            Spacing = Application.Current.Resources["Space12"] is double spacing ? spacing : 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        errorStack.Children.Add(_errorMessage);
        errorStack.Children.Add(_errorActionButton);

        _errorOverlay = new Border
        {
            Padding = Application.Current.Resources["DialogOverlayPadding"] is Thickness padding ? padding : default,
            CornerRadius = Application.Current.Resources["CornerRadiusCover"] is CornerRadius cornerRadius ? cornerRadius : default,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Application.Current.Resources["ThemeBaseBrush"] as Brush,
            Child = errorStack,
            Visibility = Visibility.Collapsed,
        };
        Grid.SetRow(_errorOverlay, 1);
        root.Children.Add(_errorOverlay);

        Content = root;

        Opened += OnOpened;
        Closed += OnClosed;
    }

    public bool DidComplete { get; private set; }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        _ = InitializeWebViewAsync();
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            CoreWebView2Environment environment = await _environmentProvider.GetEnvironmentAsync();
            if (_closed)
            {
                return;
            }

            await _webView.EnsureCoreWebView2Async(environment);
            if (_closed || _webView.CoreWebView2 is null)
            {
                return;
            }

            CoreWebView2 core = _webView.CoreWebView2;
            core.NavigationStarting += OnNavigationStarting;
            core.NewWindowRequested += OnNewWindowRequested;
            core.NavigationCompleted += OnNavigationCompleted;
            core.SourceChanged += OnSourceChanged;
            core.PermissionRequested += OnPermissionRequested;
            _eventsAttached = true;

            Func<CoreWebView2Profile?> profileProvider = () => _closed ? null : _webView.CoreWebView2?.Profile;
            _profileProvider = profileProvider;
            _environmentProvider.ActiveProfileProvider = profileProvider;

            _webView.Focus(FocusState.Programmatic);
            core.Navigate(SignInRules.SignInUri.AbsoluteUri);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _loadFailed = true;
            UpdateOverlay();
        }
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        _closed = true;
        Opened -= OnOpened;
        Closed -= OnClosed;
        _errorActionButton.Click -= OnErrorActionClick;

        if (_eventsAttached && _webView.CoreWebView2 is { } core)
        {
            core.NavigationStarting -= OnNavigationStarting;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.NavigationCompleted -= OnNavigationCompleted;
            core.SourceChanged -= OnSourceChanged;
            core.PermissionRequested -= OnPermissionRequested;
            _eventsAttached = false;
        }

        if (_profileProvider is not null && ReferenceEquals(_environmentProvider.ActiveProfileProvider, _profileProvider))
        {
            _environmentProvider.ActiveProfileProvider = null;
        }

        _profileProvider = null;
        _webView.Close();
    }

    private void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? target) ||
            !SignInRules.IsAllowedMainFrameNavigation(target))
        {
            args.Cancel = true;
        }
    }

    private void OnNewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        args.Handled = true;
    }

    // The player shares this profile, so a grant made here must not be remembered.
    private static void OnPermissionRequested(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs args) =>
        args.SavesInProfile = false;

    private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (!args.IsSuccess &&
            args.WebErrorStatus is not CoreWebView2WebErrorStatus.OperationCanceled
                and not CoreWebView2WebErrorStatus.ConnectionAborted)
        {
            _loadFailed = true;
            UpdateOverlay();
            return;
        }

        if (args.IsSuccess && _loadFailed)
        {
            _loadFailed = false;
            UpdateOverlay();
        }

        _ = CheckSignInAsync();
    }

    private void OnSourceChanged(CoreWebView2 sender, CoreWebView2SourceChangedEventArgs args)
    {
        _ = CheckSignInAsync();
    }

    private async Task CheckSignInAsync()
    {
        if (DidComplete || _closed || _webView.CoreWebView2 is not { } core)
        {
            return;
        }

        if (_isCheckingCookies)
        {
            _cookieCheckPending = true;
            return;
        }

        _isCheckingCookies = true;
        try
        {
            do
            {
                _cookieCheckPending = false;

                if (!Uri.TryCreate(core.Source, UriKind.Absolute, out Uri? currentUri) ||
                    !string.Equals(currentUri.Host, "music.youtube.com", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                IReadOnlyList<CoreWebView2Cookie> rawCookies = await core.CookieManager.GetCookiesAsync(MusicUriString);
                if (DidComplete || _closed || _session.State is not AuthState.SignedOut)
                {
                    return;
                }

                List<SessionCookie> cookies = new(rawCookies.Count);
                foreach (CoreWebView2Cookie cookie in rawCookies)
                {
                    cookies.Add(ToSessionCookie(cookie));
                }

                if (!SignInRules.IsSignInComplete(currentUri, cookies))
                {
                    continue;
                }

                if (_session.CompleteSignIn(SignInRules.MusicCookies(cookies)))
                {
                    if (_session.SignInError is not null)
                    {
                        UpdateOverlay();
                    }
                    else
                    {
                        DidComplete = true;
                        Hide();
                    }

                    return;
                }
            }
            while (_cookieCheckPending && !DidComplete && !_closed);
        }
        finally
        {
            _isCheckingCookies = false;
        }
    }

    private void OnErrorActionClick(object sender, RoutedEventArgs e)
    {
        _session.ClearSignInError();
        _loadFailed = false;
        UpdateOverlay();

        if (_webView.CoreWebView2 is { } core)
        {
            core.Navigate(SignInRules.SignInUri.AbsoluteUri);
        }
        else
        {
            _ = InitializeWebViewAsync();
        }
    }

    private void UpdateOverlay()
    {
        if (_session.SignInError is not null)
        {
            _errorMessage.Text = _strings.GetString(StringKeys.CouldntSaveYourSession);
            _errorActionButton.Content = _strings.GetString(StringKeys.TryAgain);
            _errorOverlay.Visibility = Visibility.Visible;
        }
        else if (_loadFailed)
        {
            _errorMessage.Text = _strings.GetString(StringKeys.CouldntLoadTheSignInPage);
            _errorActionButton.Content = _strings.GetString(StringKeys.Reload);
            _errorOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            _errorOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private static SessionCookie ToSessionCookie(CoreWebView2Cookie cookie)
    {
        DateTimeOffset? expires = null;
        if (!cookie.IsSession &&
            !double.IsNaN(cookie.Expires) &&
            !double.IsInfinity(cookie.Expires) &&
            cookie.Expires > 0)
        {
            double clamped = Math.Clamp(
                cookie.Expires,
                DateTimeOffset.MinValue.ToUnixTimeSeconds(),
                DateTimeOffset.MaxValue.ToUnixTimeSeconds());
            expires = DateTimeOffset.FromUnixTimeSeconds((long)clamped);
        }

        return new SessionCookie(
            Name: cookie.Name,
            Value: cookie.Value,
            Domain: cookie.Domain,
            Path: cookie.Path,
            Expires: expires,
            IsSecure: cookie.IsSecure,
            IsHttpOnly: cookie.IsHttpOnly);
    }
}
