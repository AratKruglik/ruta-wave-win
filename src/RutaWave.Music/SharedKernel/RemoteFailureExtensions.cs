namespace RutaWave.Music.SharedKernel;

public static class RemoteFailureExtensions
{
    /// <summary>
    /// A write that failed this way may still have reached the server, so it must not be resent.
    /// </summary>
    public static bool IsOutcomeUnknown(this RemoteFailure failure) =>
        failure is RemoteFailure.UnreadableResponse or RemoteFailure.Transient;

    public static RemoteFailure GetRemoteFailure(this Exception exception) =>
        exception is IClassifiedFailure classified ? classified.RemoteFailure : RemoteFailure.Failed;
}
