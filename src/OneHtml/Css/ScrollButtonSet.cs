using System;
using System.Collections;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// An immutable set of (element, scroll button) pairs: the scroll buttons the host says are disabled because their scroll container cannot scroll
/// that way (CSS Overflow 5 section 3.4). Sorted by element index then kind, without duplicates; equal when it holds the same pairs.
/// </summary>
internal sealed class ScrollButtonSet : IReadOnlyCollection<(Node Element, PseudoElementKind Kind)>, IEquatable<ScrollButtonSet>
{
    public static readonly ScrollButtonSet Empty = new([]);

    private readonly (Node Element, PseudoElementKind Kind)[] _items;
    private HashSet<long>? _keys;

    private ScrollButtonSet((Node Element, PseudoElementKind Kind)[] items) => _items = items;

    public int Count => _items.Length;

    /// <summary>Builds the set. Null nodes are dropped and a pair named twice counts once.</summary>
    /// <exception cref="ArgumentException">A kind is not one of the <c>::scroll-button()</c> kinds.</exception>
    public static ScrollButtonSet From(IEnumerable<(Node Element, PseudoElementKind Kind)>? pairs)
    {
        if (pairs is ScrollButtonSet already)
        {
            return already;
        }

        var list = new List<(Node Element, PseudoElementKind Kind)>();
        if (pairs is not null)
        {
            foreach ((Node element, PseudoElementKind kind) in pairs)
            {
                if (!PseudoNames.IsScrollButton(kind))
                {
                    throw new ArgumentException("The kind " + kind + " is not a scroll button.", nameof(pairs));
                }

                if (!element.IsNull)
                {
                    list.Add((element, kind));
                }
            }
        }

        if (list.Count == 0)
        {
            return Empty;
        }

        list.Sort(static (a, b) => a.Element.Index != b.Element.Index ? a.Element.Index.CompareTo(b.Element.Index) : a.Kind.CompareTo(b.Kind));
        var unique = new List<(Node Element, PseudoElementKind Kind)>(list.Count);
        foreach ((Node Element, PseudoElementKind Kind) p in list)
        {
            if (unique.Count == 0 || unique[^1].Element.Index != p.Element.Index || unique[^1].Kind != p.Kind)
            {
                unique.Add(p);
            }
        }

        return new ScrollButtonSet([.. unique]);
    }

    /// <summary>The pairs as keys of <see cref="PseudoNames.Key"/>, for the matcher.</summary>
    public HashSet<long> Keys
    {
        get
        {
            HashSet<long>? keys = _keys;
            if (keys is null)
            {
                keys = [];
                foreach ((Node element, PseudoElementKind kind) in _items)
                {
                    keys.Add(PseudoNames.Key(element.Index, kind));
                }

                _keys = keys;
            }

            return keys;
        }
    }

    public bool Equals(ScrollButtonSet? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || other._items.Length != _items.Length)
        {
            return false;
        }

        for (int i = 0; i < _items.Length; i++)
        {
            if (!_items[i].Element.Equals(other._items[i].Element) || _items[i].Kind != other._items[i].Kind)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is ScrollButtonSet s && Equals(s);

    public override int GetHashCode()
    {
        var h = new HashCode();
        foreach ((Node element, PseudoElementKind kind) in _items)
        {
            h.Add(element.Index);
            h.Add(kind);
        }

        return h.ToHashCode();
    }

    public IEnumerator<(Node Element, PseudoElementKind Kind)> GetEnumerator() => ((IEnumerable<(Node Element, PseudoElementKind Kind)>)_items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
