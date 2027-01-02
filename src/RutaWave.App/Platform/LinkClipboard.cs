using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Shell;
using Windows.ApplicationModel.DataTransfer;

namespace RutaWave.App.Platform;

internal static class LinkClipboard
{
    public static void Copy(Uri url, ToastCenter toasts, IStrings strings)
    {
        DataPackage data = new();
        data.SetText(url.AbsoluteUri);
        Clipboard.SetContent(data);
        toasts.Show(strings.GetString(StringKeys.LinkCopied));
    }
}
