using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace RutaWave.App.Shell;

internal static class Avatar
{
    /// <summary>A <see langword="null"/> address, or one that fails to load, leaves the control's person symbol.</summary>
    public static void Show(PersonPicture picture, Uri? url, double size)
    {
        // The same picture is not loaded again: updates come for other reasons too.
        if ((picture.ProfilePicture as BitmapImage)?.UriSource != url)
        {
            picture.ProfilePicture = url is null
                ? null
                : new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = (int)size, UriSource = url };
        }
    }
}
