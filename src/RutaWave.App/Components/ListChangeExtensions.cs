using System.Collections.ObjectModel;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

internal static class ListChangeExtensions
{
    /// <summary>Turns <paramref name="items"/> into <paramref name="wanted"/>.</summary>
    public static void Apply<T>(this ObservableCollection<T> items, ListChange change, IReadOnlyList<T> wanted)
    {
        for (int i = 0; i < change.Removed; i++)
        {
            items.RemoveAt(change.Start);
        }

        for (int i = 0; i < change.Added; i++)
        {
            items.Insert(change.Start + i, wanted[change.Start + i]);
        }
    }
}
