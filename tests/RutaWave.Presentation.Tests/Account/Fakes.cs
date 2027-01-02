using RutaWave.Auth;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Tests.Account;

internal static class Fakes
{
    public static SessionCookie Cookie(string name) =>
        new(name, "v", ".youtube.com", "/", Expires: null, IsSecure: true, IsHttpOnly: false);

    public static IReadOnlyList<SessionCookie> SessionCookieSet => [.. SessionCookies.RequiredNames.Select(Cookie)];
}

internal sealed class RemoteException(RemoteFailure failure) : Exception, IClassifiedFailure
{
    public RemoteFailure RemoteFailure => failure;
}

internal sealed class FakeSessionStore : ISessionStore
{
    public byte[]? Data { get; set; }

    public bool FailsToRead { get; set; }

    public bool FailsToDelete { get; set; }

    public byte[]? Read() => FailsToRead ? throw new SessionStoreException("read") : Data;

    public void Write(byte[] data) => Data = data;

    public void Delete()
    {
        if (FailsToDelete)
        {
            throw new SessionStoreException("delete");
        }

        Data = null;
    }
}

internal sealed class FakeSessionCleaner : IWebSessionCleaner
{
    public int Count { get; private set; }

    public Func<Task> Clear { get; set; } = () => Task.CompletedTask;

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        Count++;
        return Clear();
    }
}
