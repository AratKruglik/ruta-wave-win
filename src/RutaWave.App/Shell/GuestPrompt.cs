using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Shell;

namespace RutaWave.App.Shell;

/// <summary>
/// Account-only actions stay visible for a guest and explain themselves. A control asks first:
/// <c>if (prompt.Allows(button, StringKeys.SignInToLikeSongs)) { … }</c>
/// </summary>
internal sealed class GuestPrompt(ShellViewModel shell, IStrings strings)
{
    /// <summary>Returns <see langword="false"/> for a guest, after showing the reason and a "Sign in" button at <paramref name="target"/>.</summary>
    public bool Allows(FrameworkElement target, string reasonKey)
    {
        if (shell.IsSignedIn)
        {
            return true;
        }

        Button signIn = new()
        {
            Content = strings.GetString(StringKeys.SignIn),
            Style = AppResources.Style("ProminentPillButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        StackPanel stack = new() { Spacing = AppResources.Get<double>("Space12") };
        stack.Children.Add(new TextBlock
        {
            Text = strings.GetString(reasonKey),
            Style = AppResources.Style("BodyTextStyle"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });
        stack.Children.Add(signIn);

        Flyout flyout = new() { Content = stack };
        signIn.Click += (_, _) =>
        {
            flyout.Hide();
            shell.RequestSignIn();
        };
        flyout.ShowAt(target);
        return false;
    }
}
