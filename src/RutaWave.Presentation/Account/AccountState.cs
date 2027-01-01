using RutaWave.Auth;

namespace RutaWave.Presentation.Account;

public abstract record AccountState
{
    private AccountState()
    {
    }

    public sealed record Loading : AccountState;

    public sealed record Loaded(AccountInfo Info) : AccountState;

    public sealed record Failed : AccountState;
}
