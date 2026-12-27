namespace RutaWave.Music.SharedKernel;

/// <summary>
/// Adapters' exceptions implement this so contexts can react to a failure without referencing the adapter.
/// </summary>
public interface IClassifiedFailure
{
    RemoteFailure RemoteFailure { get; }
}
