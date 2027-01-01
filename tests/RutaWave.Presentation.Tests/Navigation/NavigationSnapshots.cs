using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Tests.Navigation;

internal static class NavigationSnapshots
{
    public static byte[] Saved(Action<NavigationModel> build, bool signedIn = true)
    {
        NavigationModel model = new();
        build(model);
        return model.Snapshot(signedIn).ToJson();
    }
}
