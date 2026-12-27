using System.Text.RegularExpressions;

namespace RutaWave.InnerTube;

/// <summary>
/// Manages the <c>WEB_REMIX</c> client version sent in InnerTube request contexts.
/// </summary>
public sealed partial class ClientVersion
{
    public const string BuiltIn = "1.20261115.14.00";
    public const string StoreKey = "innerTubeClientVersion";

    public static ClientVersion Shared { get; } = new(new InMemoryClientVersionStore());

    private readonly IClientVersionStore _store;
    private readonly Lock _lock = new();
    private string _current;

    public ClientVersion(IClientVersionStore store)
    {
        _store = store;
        _current = Validated(store.Read()) ?? BuiltIn;
    }

    public string Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    public void Accept(string? raw)
    {
        string? value = Validated(raw);
        if (value is null)
        {
            return;
        }

        lock (_lock)
        {
            _current = value;
        }

        _store.Write(value);
    }

    public static string? Validated(string? raw) =>
        raw is not null && raw.Length <= 32 && VersionPattern().IsMatch(raw) ? raw : null;

    public static string? ExtractFromPage(string html)
    {
        Match match = PagePattern().Match(html);
        return match.Success ? Validated(match.Groups[1].Value) : null;
    }

    [GeneratedRegex(@"\A[0-9]+\.[0-9]{8}\.[0-9]{2}\.[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"""INNERTUBE_CLIENT_VERSION"":""([^""]{1,64})""", RegexOptions.CultureInvariant)]
    private static partial Regex PagePattern();

    private sealed class InMemoryClientVersionStore : IClientVersionStore
    {
        private string? _value;

        public string? Read() => _value;

        public void Write(string value) => _value = value;
    }
}
