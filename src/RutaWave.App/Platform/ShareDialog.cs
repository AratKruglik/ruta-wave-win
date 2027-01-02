using Windows.ApplicationModel.DataTransfer;

namespace RutaWave.App.Platform;

/// <summary>The Windows share dialog of one window.</summary>
internal static class ShareDialog
{
    public static void Show(nint window, string title, Uri url)
    {
        DataTransferManager manager = DataTransferManagerInterop.GetForWindow(window);
        manager.DataRequested += OnDataRequested;
        DataTransferManagerInterop.ShowShareUIForWindow(window);

        void OnDataRequested(DataTransferManager sender, DataRequestedEventArgs args)
        {
            sender.DataRequested -= OnDataRequested;
            args.Request.Data.Properties.Title = title;
            args.Request.Data.SetWebLink(url);
            args.Request.Data.SetText(url.AbsoluteUri);
        }
    }
}
