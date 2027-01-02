using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Navigation;

/// <summary>
/// The pages of one section, following its path in <see cref="NavigationModel"/>. Covered pages are kept, so Back does not
/// reload them; pages that left the path are not. A page is built when it is first shown.
/// </summary>
/// <param name="create">Builds the page of a route; <see langword="null"/> is the section root.</param>
public sealed class SectionPages<TPage>(Func<Route?, TPage> create)
    where TPage : class
{
    /// <summary>The root first. Only shown pages are built.</summary>
    private readonly List<(Route? Route, TPage? Page)> _entries = [];

    /// <summary>The page to show for <paramref name="path"/> and how it comes in.</summary>
    public (TPage Page, PageTransition Transition) Show(EquatableList<Route> path)
    {
        int oldCount = _entries.Count;
        int newCount = path.Count + 1;
        int kept = 0;
        while (kept < oldCount && kept < newCount && _entries[kept].Route == (kept == 0 ? null : path[kept - 1]))
        {
            kept++;
        }

        _entries.RemoveRange(kept, oldCount - kept);
        for (int i = kept; i < newCount; i++)
        {
            _entries.Add((i == 0 ? null : path[i - 1], null));
        }

        (Route? route, TPage? page) = _entries[^1];
        if (page is null)
        {
            page = create(route);
            _entries[^1] = (route, page);
        }

        PageTransition transition = oldCount == 0 ? PageTransition.None
            : newCount > oldCount && kept == oldCount ? PageTransition.Push
            : newCount < oldCount && kept == newCount ? PageTransition.Pop
            : PageTransition.None;
        return (page, transition);
    }

    /// <summary>Forgets every page, so each is built again when it is next shown.</summary>
    public void Clear() => _entries.Clear();
}
