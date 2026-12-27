namespace RutaWave.Auth;

/// <summary>
/// Settings accessor port for persisting the selected brand channel JSON.
/// </summary>
public interface ISelectedChannelStore
{
    string? Read();

    void Write(string value);

    void Delete();
}
