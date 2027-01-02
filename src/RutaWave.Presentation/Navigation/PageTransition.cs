namespace RutaWave.Presentation.Navigation;

public enum PageTransition
{
    /// <summary>The page appears in place.</summary>
    None,

    /// <summary>The page slides in from the right.</summary>
    Push,

    /// <summary>The page under the closed one comes back.</summary>
    Pop,
}
