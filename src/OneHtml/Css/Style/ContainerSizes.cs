using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The content-box size of a query container in CSS px (CSS Conditional 5 §6.1: <c>width</c> and <c>height</c> query the content box).</summary>
/// <param name="Width">The content width in px, physical (not the inline size).</param>
/// <param name="Height">The content height in px, physical (not the block size).</param>
public readonly record struct ContainerSize(double Width, double Height);

/// <summary>
/// The sizes a layout engine measured for query containers: the host input of container queries and container query length units. This library has
/// no layout, so a container whose size is not listed has no known size, and a size query against it is unknown (CSS Conditional 5 §6.1: "unknown" never
/// applies a rule) while its <c>cq*</c> units fall back to the small viewport. Immutable; make a table once per layout pass and hand it to
/// <see cref="StyleContext.WithContainerSizes"/>.
/// </summary>
/// <remarks>
/// List every element that is a size container (<c>container-type: size</c> or <c>inline-size</c>) with the size of its content box. Only the
/// axes the container's type exposes are read: for <c>inline-size</c> the other axis is ignored. Sizes must be finite and not negative.
/// See <c>docs/cascade.md</c> for the layout, restyle and layout loop.
/// </remarks>
public sealed class ContainerSizes
{
    private readonly Document? _document;
    private readonly Dictionary<int, ContainerSize> _sizes;

    private ContainerSizes(Document? document, Dictionary<int, ContainerSize> sizes)
    {
        _document = document;
        _sizes = sizes;
    }

    /// <summary>The table with no sizes: every size query is unknown.</summary>
    public static ContainerSizes Empty { get; } = new(null, []);

    /// <summary>The number of containers with a size.</summary>
    public int Count => _sizes.Count;

    /// <summary>True when no container has a size.</summary>
    public bool IsEmpty => _sizes.Count == 0;

    /// <summary>The document the sizes are for, or null for an empty table made by <see cref="Empty"/>.</summary>
    public Document? Document => _document;

    /// <summary>Makes a table from element and size pairs. A later pair for the same element replaces an earlier one.</summary>
    /// <param name="sizes">The sizes; every node must be an element of one document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sizes"/> is null.</exception>
    /// <exception cref="ArgumentException">A node is not an element, nodes belong to different documents, or a size is negative, infinite or NaN.</exception>
    public static ContainerSizes Create(IEnumerable<KeyValuePair<Node, ContainerSize>> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        Document? doc = null;
        var map = new Dictionary<int, ContainerSize>();
        foreach (KeyValuePair<Node, ContainerSize> kv in sizes)
        {
            Check(kv.Key, kv.Value, ref doc);
            map[kv.Key.Index] = kv.Value;
        }

        return map.Count == 0 ? Empty : new ContainerSizes(doc, map);
    }

    /// <summary>The table with one more size, or this element's size replaced.</summary>
    /// <param name="element">The container element.</param>
    /// <param name="size">Its content-box size.</param>
    /// <exception cref="ArgumentException">The node is not an element, belongs to another document than the table's, or the size is negative, infinite or NaN.</exception>
    public ContainerSizes With(Node element, ContainerSize size)
    {
        Document? doc = _document;
        Check(element, size, ref doc);
        var map = new Dictionary<int, ContainerSize>(_sizes) { [element.Index] = size };
        return new ContainerSizes(doc, map);
    }

    /// <summary>The table without an element's size (a missing size makes size queries against it unknown). This table when the element has none.</summary>
    /// <param name="element">The container element.</param>
    public ContainerSizes Without(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, _document) || !_sizes.ContainsKey(element.Index))
        {
            return this;
        }

        var map = new Dictionary<int, ContainerSize>(_sizes);
        map.Remove(element.Index);
        return map.Count == 0 ? Empty : new ContainerSizes(_document, map);
    }

    /// <summary>The size of an element's content box, if the table has one.</summary>
    /// <param name="element">The container element.</param>
    /// <param name="size">The size.</param>
    public bool TryGetSize(Node element, out ContainerSize size)
    {
        if (!element.IsNull && ReferenceEquals(element.Document, _document))
        {
            return _sizes.TryGetValue(element.Index, out size);
        }

        size = default;
        return false;
    }

    /// <summary>The containers with a size, in ascending node-index order.</summary>
    public IEnumerable<KeyValuePair<Node, ContainerSize>> Entries
    {
        get
        {
            if (_document is null)
            {
                yield break;
            }

            var keys = new List<int>(_sizes.Keys);
            keys.Sort();
            foreach (int k in keys)
            {
                yield return new KeyValuePair<Node, ContainerSize>(new Node(_document, k), _sizes[k]);
            }
        }
    }

    internal bool TryGet(int index, out ContainerSize size) => _sizes.TryGetValue(index, out size);

    /// <summary>The same sizes for the elements of an edited document: each old index goes through <paramref name="oldToNew"/> (null: unchanged), and an element the new document does not have loses its size.</summary>
    internal ContainerSizes Rebind(Document doc, int[]? oldToNew)
    {
        if (_sizes.Count == 0)
        {
            return this;
        }

        var map = new Dictionary<int, ContainerSize>(_sizes.Count);
        foreach (KeyValuePair<int, ContainerSize> kv in _sizes)
        {
            int i = oldToNew is null ? kv.Key : kv.Key < oldToNew.Length ? oldToNew[kv.Key] : -1;
            if (i >= 0 && i < doc.NodeCount && doc.Arena.Kind[i] == (byte)NodeKind.Element)
            {
                map[i] = kv.Value;
            }
        }

        return map.Count == 0 ? Empty : new ContainerSizes(doc, map);
    }

    /// <summary>The indices of the elements whose size is in one table and not the other, or differs.</summary>
    internal static void Differences(ContainerSizes a, ContainerSizes b, List<int> into)
    {
        if (ReferenceEquals(a, b))
        {
            return;
        }

        bool sameDoc = ReferenceEquals(a._document, b._document);
        foreach (KeyValuePair<int, ContainerSize> kv in a._sizes)
        {
            if (!sameDoc || !b._sizes.TryGetValue(kv.Key, out ContainerSize other) || other != kv.Value)
            {
                into.Add(kv.Key);
            }
        }

        foreach (KeyValuePair<int, ContainerSize> kv in b._sizes)
        {
            if (!sameDoc || !a._sizes.ContainsKey(kv.Key))
            {
                into.Add(kv.Key);
            }
        }
    }

    internal static bool Same(ContainerSizes a, ContainerSizes b) =>
        ReferenceEquals(a, b) || (ReferenceEquals(a._document, b._document) && a._sizes.Count == b._sizes.Count && !a._sizes.Except(b._sizes).Any());

    private static void Check(Node element, ContainerSize size, ref Document? doc)
    {
        if (element.IsNull || !element.IsElement)
        {
            throw new ArgumentException("A container size needs an element.", nameof(element));
        }

        if (doc is not null && !ReferenceEquals(doc, element.Document))
        {
            throw new ArgumentException("The container sizes name elements of different documents.", nameof(element));
        }

        doc = element.Document;
        if (!double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width < 0 || size.Height < 0)
        {
            throw new ArgumentException("A container size must be finite and not negative.", nameof(size));
        }
    }
}
