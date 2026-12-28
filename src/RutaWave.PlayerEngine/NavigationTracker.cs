namespace RutaWave.PlayerEngine;

/// <summary>Maps browser navigation ids to the token the engine got for the navigation it asked for.</summary>
public sealed class NavigationTracker
{
    private Uri? _url;
    private object? _token;
    private ulong? _id;
    private bool _isLoading;

    public object Request(Uri url)
    {
        _url = url;
        _token = new object();
        _id = null;
        _isLoading = true;
        return _token;
    }

    // Two requests for one URL start twice, so the last start wins instead of the first being consumed.
    public bool Started(ulong id, Uri? url)
    {
        if (url is null || url != _url)
        {
            return false;
        }

        _id = id;
        return true;
    }

    /// <summary><c>null</c> for a navigation the page started itself.</summary>
    public object? TokenOf(ulong id) => id == _id ? _token : null;

    /// <summary>
    /// <c>false</c> when the navigation is not the requested one, which is still under way:
    /// a superseded page or the error page of a crashed renderer must not restart the engine's retry.
    /// </summary>
    public bool Finished(ulong id)
    {
        if (id == _id)
        {
            _isLoading = false;
        }

        return !_isLoading;
    }
}
