using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Exception thrown by <see cref="InnerTubeClient"/> and request builders, classified as <see cref="RemoteFailure"/>.
/// </summary>
public sealed class InnerTubeException : Exception, IClassifiedFailure
{
    public InnerTubeException(
        InnerTubeErrorKind kind,
        string? message = null,
        int? statusCode = null,
        Exception? innerException = null)
        : base(message ?? FormatDefaultMessage(kind, statusCode), innerException)
    {
        Kind = kind;
        StatusCode = statusCode;
    }

    public InnerTubeErrorKind Kind { get; }

    public int? StatusCode { get; }

    public bool IsTransient =>
        Kind == InnerTubeErrorKind.Network
        || (Kind == InnerTubeErrorKind.HttpStatus && StatusCode is >= 500 and <= 599);

    public RemoteFailure RemoteFailure => Kind switch
    {
        InnerTubeErrorKind.NotAvailable => RemoteFailure.NotAvailable,
        InnerTubeErrorKind.Unauthorized => RemoteFailure.Unauthorized,
        InnerTubeErrorKind.SessionEnded => RemoteFailure.SessionEnded,
        InnerTubeErrorKind.HttpStatus when StatusCode == 429 => RemoteFailure.RateLimited,
        InnerTubeErrorKind.UnexpectedResponse => RemoteFailure.UnreadableResponse,
        InnerTubeErrorKind.IdentityChanged => RemoteFailure.IdentityChanged,
        InnerTubeErrorKind.Network => RemoteFailure.Transient,
        InnerTubeErrorKind.HttpStatus when StatusCode >= 500 => RemoteFailure.Transient,
        _ => RemoteFailure.Failed,
    };

    public static InnerTubeException MissingSapisid() => new(InnerTubeErrorKind.MissingSapisid);

    public static InnerTubeException Unauthorized() => new(InnerTubeErrorKind.Unauthorized);

    public static InnerTubeException SessionEnded() => new(InnerTubeErrorKind.SessionEnded);

    public static InnerTubeException Network(Exception? innerException = null) =>
        new(InnerTubeErrorKind.Network, innerException?.Message, innerException: innerException);

    public static InnerTubeException HttpStatus(int statusCode) =>
        new(InnerTubeErrorKind.HttpStatus, statusCode: statusCode);

    public static InnerTubeException UnexpectedResponse(Exception? innerException = null) =>
        new(InnerTubeErrorKind.UnexpectedResponse, innerException: innerException);

    public static InnerTubeException NotAvailable() => new(InnerTubeErrorKind.NotAvailable);

    public static InnerTubeException SignInRequired() => new(InnerTubeErrorKind.SignInRequired);

    public static InnerTubeException InvalidArgument() => new(InnerTubeErrorKind.InvalidArgument);

    public static InnerTubeException IdentityChanged() => new(InnerTubeErrorKind.IdentityChanged);

    private static string FormatDefaultMessage(InnerTubeErrorKind kind, int? statusCode) => kind switch
    {
        InnerTubeErrorKind.HttpStatus => $"HTTP status {statusCode}",
        _ => $"InnerTube error: {kind}",
    };
}
