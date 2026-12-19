using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Imago.Support.Collections;

/// <summary>
/// Represents a list that creates its storage only when the first element is added.
/// An empty list costs one null reference.
/// </summary>
/// <remarks>
/// This is a mutable struct. Keep it in a non-readonly field and never copy it: a copy made before the
/// first <see cref="Add"/> does not see the elements added to the original.
/// </remarks>
/// <typeparam name="T">The type of the elements in the list.</typeparam>
public struct LazyInitializedList<T>
{
    private List<T>? _items;

    /// <summary>
    /// Gets the number of elements in the list.
    /// </summary>
    public readonly int Count => this._items?.Count ?? 0;

    /// <summary>
    /// Gets the element at the given index.
    /// </summary>
    /// <param name="index">The zero-based index of the element.</param>
    /// <exception cref="IndexOutOfRangeException">Thrown when the index is outside the list.</exception>
    public readonly T this[int index] => this.AsSpan()[index];

    /// <summary>
    /// Adds an element to the end of the list.
    /// </summary>
    /// <param name="item">The element to add.</param>
    public void Add(T item)
    {
        (this._items ??= new List<T>()).Add(item);
    }

    /// <summary>
    /// Removes the first occurrence of the given element.
    /// </summary>
    /// <param name="item">The element to remove.</param>
    /// <returns>True if the element was removed, false if it was not in the list.</returns>
    public bool Remove(T item)
    {
        return this._items?.Remove(item) ?? false;
    }

    /// <summary>
    /// Determines whether the list contains the given element.
    /// </summary>
    /// <param name="item">The element to look for.</param>
    /// <returns>True if the element is in the list, false otherwise.</returns>
    public readonly bool Contains(T item)
    {
        return this._items?.Contains(item) ?? false;
    }

    /// <summary>
    /// Gets the elements as a span. The span is empty when the list has no storage yet.
    /// </summary>
    /// <returns>A span over the elements. It is valid until the list changes.</returns>
    public readonly ReadOnlySpan<T> AsSpan()
    {
        return CollectionsMarshal.AsSpan(this._items);
    }

    /// <summary>
    /// Gets the elements as a read-only list, without copying them.
    /// </summary>
    /// <returns>A read-only view of the elements.</returns>
    public readonly IReadOnlyList<T> AsReadOnly()
    {
        return (IReadOnlyList<T>?)this._items ?? [];
    }

    /// <summary>
    /// Returns an enumerator that iterates through the list without allocating.
    /// </summary>
    /// <returns>An enumerator over the elements. The list must not change while it is used.</returns>
    public readonly ReadOnlySpan<T>.Enumerator GetEnumerator()
    {
        return this.AsSpan().GetEnumerator();
    }
}
