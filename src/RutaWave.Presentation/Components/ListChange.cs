namespace RutaWave.Presentation.Components;

/// <summary>The one run of items by which two versions of a list differ, so that a shown list keeps the rows around it.</summary>
/// <param name="Start">The first index that differs.</param>
/// <param name="Removed">How many items of the old list go from there.</param>
/// <param name="Added">How many items of the new list come from there.</param>
public readonly record struct ListChange(int Start, int Removed, int Added)
{
    public static ListChange Between<T>(IReadOnlyList<T> before, IReadOnlyList<T> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        EqualityComparer<T> comparer = EqualityComparer<T>.Default;
        int shorter = Math.Min(before.Count, after.Count);
        int start = 0;
        while (start < shorter && comparer.Equals(before[start], after[start]))
        {
            start++;
        }

        int end = 0;
        while (end < shorter - start && comparer.Equals(before[^(end + 1)], after[^(end + 1)]))
        {
            end++;
        }

        return new ListChange(start, before.Count - start - end, after.Count - start - end);
    }
}
