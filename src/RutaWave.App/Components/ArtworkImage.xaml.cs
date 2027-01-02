using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using RutaWave.App.Theme;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Theme;

namespace RutaWave.App.Components;

/// <summary>A cover in its final frame from the start, so a loading one never shifts the page.</summary>
public sealed partial class ArtworkImage : UserControl
{
    private const double PlaceholderShare = 0.35;
    private const int MaxSeen = 2000;

    /// <summary>Addresses that have loaded before: WinUI keeps their pictures, so they show without the fade.</summary>
    private static readonly HashSet<Uri> Seen = [];

    private readonly DispatcherTimer _retry = new() { Interval = TimeSpan.FromSeconds(1) };
    private Uri? _url;
    private string? _placeholderKey;
    private double _decodeHeight;
    private bool _hasRetried;

    public ArtworkImage()
    {
        InitializeComponent();
        _retry.Tick += OnRetry;
        Unloaded += (_, _) => _retry.Stop();
    }

    /// <param name="decodeHeight">For a picture that may be less wide than the frame: the height to decode it at, instead of the frame's.</param>
    internal void Show(
        Uri? url,
        double width,
        double height,
        double cornerRadius,
        bool isCircle = false,
        string placeholderKey = "IconMusicNotePathData",
        double? decodeHeight = null)
    {
        Width = width;
        Height = height;
        Root.CornerRadius = new CornerRadius(isCircle ? Math.Min(width, height) / 2 : cornerRadius);
        PlaceholderBox.Width = PlaceholderBox.Height = Math.Min(width, height) * PlaceholderShare;
        if (_placeholderKey != placeholderKey)
        {
            _placeholderKey = placeholderKey;
            PathIcon icon = AppResources.PathIcon(placeholderKey);
            icon.Foreground = AppResources.Get<Brush>("TextTertiaryBrush");
            PlaceholderBox.Child = icon;
        }

        Uri? allowed = url is not null && ImageHosts.IsAllowed(url) ? url : null;
        // A cover that only grows a little, as on a window resize, keeps its picture.
        if (allowed == _url && height <= _decodeHeight)
        {
            return;
        }

        _url = allowed;
        // A wide cover is cropped to the frame, so the height decides how sharp it is.
        _decodeHeight = decodeHeight ?? Math.Ceiling(height * 1.25);
        _hasRetried = false;
        _retry.Stop();
        Load(ignoreCache: false);
    }

    private void Load(bool ignoreCache)
    {
        PlaceholderBox.Visibility = _url is null ? Visibility.Visible : Visibility.Collapsed;
        if (_url is not { } url)
        {
            Picture.Source = null;
            return;
        }

        BitmapImage bitmap = new()
        {
            DecodePixelType = DecodePixelType.Logical,
            DecodePixelHeight = (int)_decodeHeight,
            CreateOptions = ignoreCache ? BitmapCreateOptions.IgnoreImageCache : BitmapCreateOptions.None,
        };
        bitmap.ImageOpened += OnOpened;
        bitmap.ImageFailed += OnFailed;
        MotionHelper.SetOpacity(Picture, Seen.Contains(url) ? 1 : 0);
        bitmap.UriSource = url;
        Picture.Source = bitmap;
    }

    private void OnOpened(object sender, RoutedEventArgs e)
    {
        // A recycled row may already show another cover.
        if (!ReferenceEquals(sender, Picture.Source) || _url is not { } url)
        {
            return;
        }

        if (Seen.Count >= MaxSeen)
        {
            Seen.Clear();
        }

        if (Seen.Add(url))
        {
            MotionHelper.Fade(Picture, 1, MotionTokens.PanelSeconds);
        }
        else
        {
            MotionHelper.SetOpacity(Picture, 1);
        }
    }

    private void OnFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (!ReferenceEquals(sender, Picture.Source))
        {
            return;
        }

        if (_hasRetried)
        {
            Picture.Source = null;
            PlaceholderBox.Visibility = Visibility.Visible;
            return;
        }

        _hasRetried = true;
        _retry.Start();
    }

    private void OnRetry(object? sender, object e)
    {
        _retry.Stop();
        Load(ignoreCache: true);
    }
}
