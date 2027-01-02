using Microsoft.UI.Input;
using Windows.System;
using Windows.UI.Core;

namespace RutaWave.App.Components;

internal static class ModifierKeys
{
    public static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
}
