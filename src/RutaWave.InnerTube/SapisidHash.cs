using System.Security.Cryptography;
using System.Text;

namespace RutaWave.InnerTube;

/// <summary>
/// Computes the <c>SAPISIDHASH</c> authorization token expected by YouTube Music's InnerTube API.
/// </summary>
public static class SapisidHash
{
    public static string Make(string sapisid, long timestamp, string origin)
    {
        byte[] input = Encoding.UTF8.GetBytes($"{timestamp} {sapisid} {origin}");
#pragma warning disable CA5350 // SHA-1 is required by the YouTube SAPISIDHASH protocol.
        byte[] digest = SHA1.HashData(input);
#pragma warning restore CA5350
        return $"{timestamp}_{Convert.ToHexStringLower(digest)}";
    }
}
