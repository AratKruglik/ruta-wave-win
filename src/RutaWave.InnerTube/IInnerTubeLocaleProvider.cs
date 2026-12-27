namespace RutaWave.InnerTube;

/// <summary>
/// Supplies the active language and region for InnerTube request contexts.
/// </summary>
public interface IInnerTubeLocaleProvider
{
    InnerTubeLocale GetCurrent();
}
