namespace RutaWave.App.Shell;

/// <summary>What the shell tells every page about the space it has.</summary>
/// <param name="WidthStep">The page width rounded down to a breakpoint, see <c>WindowLayout.PageWidthStep</c>.</param>
/// <param name="TopClearance">Covered by the title bar and a banner; content scrolls under it.</param>
/// <param name="BottomClearance">Covered by the player bar; content scrolls under it.</param>
internal readonly record struct PageLayout(double WidthStep, double TopClearance, double BottomClearance);
