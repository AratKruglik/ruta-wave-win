namespace RutaWave.InnerTube;

/// <summary>
/// Persistence port for caching the scraped <c>INNERTUBE_CLIENT_VERSION</c>.
/// </summary>
public interface IClientVersionStore
{
    string? Read();

    void Write(string value);
}
