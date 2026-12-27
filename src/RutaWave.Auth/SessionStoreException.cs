namespace RutaWave.Auth;

/// <summary>
/// Typed error thrown when the session store cannot be read, written, or deleted
/// (maps to macOS <c>KeychainError</c>).
/// </summary>
public sealed class SessionStoreException : Exception
{
    public SessionStoreException()
    {
    }

    public SessionStoreException(string message)
        : base(message)
    {
    }

    public SessionStoreException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SessionStoreException(int errorCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Optional platform-specific status or error code.</summary>
    public int? ErrorCode { get; }
}
