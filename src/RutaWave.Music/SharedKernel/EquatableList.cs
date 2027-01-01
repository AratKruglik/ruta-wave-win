using System.Collections;
using System.Runtime.CompilerServices;

namespace RutaWave.Music.SharedKernel;

/// <summary>
/// An immutable list wrapper with structural equality so records containing collections compare by value.
/// </summary>
[CollectionBuilder(typeof(EquatableListBuilder), nameof(EquatableListBuilder.Create))]
public readonly struct EquatableList<T> : IReadOnlyList<T>, IEquatable<EquatableList<T>>
{
    private readonly T[]? _items;

    public EquatableList(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = items is T[] array ? [.. array] : [.. items];
    }

    internal EquatableList(ReadOnlySpan<T> items) =>
        _items = items.IsEmpty ? null : items.ToArray();

    public T this[int index] => (_items ?? [])[index];

    public int Count => _items?.Length ?? 0;

    public bool Equals(EquatableList<T> other)
    {
        if (Count != other.Count)
        {
            return false;
        }

        ReadOnlySpan<T> left = _items;
        ReadOnlySpan<T> right = other._items;
        EqualityComparer<T> comparer = EqualityComparer<T>.Default;

        for (int i = 0; i < left.Length; i++)
        {
            if (!comparer.Equals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) =>
        obj is EquatableList<T> other && Equals(other);

    public override int GetHashCode()
    {
        HashCode hash = new();
        ReadOnlySpan<T> span = _items;
        foreach (T item in span)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    public static bool operator ==(EquatableList<T> left, EquatableList<T> right) => left.Equals(right);

    public static bool operator !=(EquatableList<T> left, EquatableList<T> right) => !left.Equals(right);

    public IEnumerator<T> GetEnumerator() =>
        ((IEnumerable<T>)(_items ?? [])).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Lets other assemblies write an <see cref="EquatableList{T}"/> as a collection expression.</summary>
public static class EquatableListBuilder
{
    public static EquatableList<T> Create<T>(ReadOnlySpan<T> items) => new(items);
}
