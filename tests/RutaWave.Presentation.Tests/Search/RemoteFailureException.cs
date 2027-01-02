using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Tests.Search;

internal sealed class RemoteFailureException(RemoteFailure failure) : Exception, IClassifiedFailure
{
    public RemoteFailure RemoteFailure => failure;
}
