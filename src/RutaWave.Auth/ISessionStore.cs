namespace RutaWave.Auth;

/// <summary>
/// Persistence port for the serialized session cookie payload.
/// Platform adapters (e.g., DPAPI on Windows) implement this interface.
/// </summary>
public interface ISessionStore
{
    /// <summary>
    /// Reads the stored session bytes, or <see langword="null"/> if no session is stored.
    /// Throws <see cref="SessionStoreException"/> when the store is unavailable.
    /// </summary>
    byte[]? Read();

    /// <summary>
    /// Writes the serialized session bytes.
    /// Throws <see cref="SessionStoreException"/> on failure.
    /// </summary>
    void Write(byte[] data);

    /// <summary>
    /// Deletes the stored session, if present.
    /// Throws <see cref="SessionStoreException"/> on failure.
    /// </summary>
    void Delete();
}
