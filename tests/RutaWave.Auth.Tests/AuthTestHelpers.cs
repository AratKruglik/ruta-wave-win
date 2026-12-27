using RutaWave.Music.SharedKernel;

namespace RutaWave.Auth.Tests;

internal static class AuthTestHelpers
{
    public static SessionCookie MakeCookie(
        string name,
        string domain = ".youtube.com",
        DateTimeOffset? expires = null,
        bool httpOnly = false,
        string value = "test-value",
        string path = "/") =>
        new(
            Name: name,
            Value: value,
            Domain: domain,
            Path: path,
            Expires: expires,
            IsSecure: true,
            IsHttpOnly: httpOnly);

    public static byte[] ValidSessionData() =>
        SessionCookies.Encode(SessionCookies.RequiredNames.Select(name => MakeCookie(name)).ToList());
}

internal sealed class SessionStoreSpy : ISessionStore
{
    private readonly List<string>? _events;

    public SessionStoreSpy(List<string>? events = null) => _events = events;

    public byte[]? Stored { get; set; }
    public SessionStoreException? ReadError { get; set; }
    public SessionStoreException? WriteError { get; set; }
    public SessionStoreException? DeleteError { get; set; }
    public int DeleteCount { get; private set; }

    public byte[]? Read()
    {
        if (ReadError is not null)
        {
            throw ReadError;
        }

        return Stored;
    }

    public void Write(byte[] data)
    {
        if (WriteError is not null)
        {
            throw WriteError;
        }

        Stored = data;
    }

    public void Delete()
    {
        _events?.Add("store.delete");
        DeleteCount++;
        if (DeleteError is not null)
        {
            throw DeleteError;
        }

        Stored = null;
    }
}

internal sealed class WebSessionCleanerSpy : IWebSessionCleaner
{
    private readonly List<string>? _events;
    private readonly Func<CancellationToken, Task>? _onClear;

    public WebSessionCleanerSpy(List<string>? events = null, Func<CancellationToken, Task>? onClear = null)
    {
        _events = events;
        _onClear = onClear;
    }

    public int ClearCount { get; private set; }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        _events?.Add("web.clear");
        ClearCount++;
        return _onClear is not null ? _onClear(cancellationToken) : Task.CompletedTask;
    }
}

internal sealed class InMemoryChannelStore : ISelectedChannelStore
{
    public string? Value { get; set; }

    public string? Read() => Value;

    public void Write(string value) => Value = value;

    public void Delete() => Value = null;
}
