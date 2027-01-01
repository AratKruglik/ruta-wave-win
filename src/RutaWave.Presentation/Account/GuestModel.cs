using CommunityToolkit.Mvvm.ComponentModel;

namespace RutaWave.Presentation.Account;

/// <summary>Whether YouTube Music answers a guest. Used on the UI thread.</summary>
public sealed class GuestModel(Func<CancellationToken, Task> connect) : ObservableObject
{
    public GuestState State
    {
        get;
        private set => SetProperty(ref field, value);
    } = GuestState.Connecting;

    public void Reset() => State = GuestState.Connecting;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        State = GuestState.Connecting;
        GuestState result;
        try
        {
            await connect(cancellationToken);
            result = GuestState.Connected;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            result = GuestState.Failed;
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            State = result;
        }
    }
}
