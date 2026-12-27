using System.Security.Cryptography;
using RutaWave.Auth;

namespace RutaWave.App.Auth;

/// <summary>
/// Stores the serialized session cookie payload encrypted with DPAPI for the current Windows user
/// (ADR 0004). Writes are atomic via a temporary file in the same directory.
/// </summary>
public sealed class DpapiSessionStore : ISessionStore
{
    private readonly string _filePath;

    public DpapiSessionStore()
        : this(AppPaths.SessionFilePath)
    {
    }

    public DpapiSessionStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    public string FilePath => _filePath;

    public byte[]? Read()
    {
        byte[] encrypted;
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            encrypted = File.ReadAllBytes(_filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SessionStoreException("Couldn't read the saved session.", ex);
        }

        try
        {
            return ProtectedData.Unprotect(encrypted, optionalEntropy: null, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            // A decrypt failure means the file is corrupt or belongs to another user/machine:
            // delete it and let AuthSession treat the user as signed out.
            TryDeleteCorruptFile();
            return null;
        }
    }

    public void Write(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        byte[] encrypted;
        try
        {
            encrypted = ProtectedData.Protect(data, optionalEntropy: null, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            throw new SessionStoreException("Couldn't encrypt the session.", ex);
        }

        string? directory = Path.GetDirectoryName(_filePath);
        string tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";

        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(tempPath, encrypted);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteTempFile(tempPath);
            throw new SessionStoreException("Couldn't save the session.", ex);
        }
    }

    public void Delete()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SessionStoreException("Couldn't delete the saved session.", ex);
        }
    }

    private void TryDeleteCorruptFile()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Deleting the unreadable file is best-effort; if it fails we still report signed out
            // rather than leaving the user stuck on a corrupt payload.
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup after a failed atomic write.
        }
    }
}
