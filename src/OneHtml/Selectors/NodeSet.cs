using System;
using System.Collections;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// An immutable set of nodes of one document, kept sorted by index: the form a style context holds a group of elements in (for example the
/// elements that are the current scroll target of their scroll marker group). Equal when it holds the same nodes.
/// </summary>
internal sealed class NodeSet : IReadOnlyCollection<Node>, IEquatable<NodeSet>
{
    public static readonly NodeSet Empty = new([]);

    private readonly Node[] _nodes;

    private NodeSet(Node[] nodes) => _nodes = nodes;

    public int Count => _nodes.Length;

    /// <summary>Builds the set; null nodes are dropped and a node named twice counts once.</summary>
    public static NodeSet From(IEnumerable<Node>? nodes)
    {
        if (nodes is NodeSet already)
        {
            return already;
        }

        var list = new List<Node>();
        if (nodes is not null)
        {
            foreach (Node n in nodes)
            {
                if (!n.IsNull)
                {
                    list.Add(n);
                }
            }
        }

        if (list.Count == 0)
        {
            return Empty;
        }

        list.Sort((a, b) => a.Index.CompareTo(b.Index));
        var unique = new List<Node>(list.Count);
        foreach (Node n in list)
        {
            if (unique.Count == 0 || unique[^1].Index != n.Index)
            {
                unique.Add(n);
            }
        }

        return new NodeSet([.. unique]);
    }

    public bool Contains(int index)
    {
        int lo = 0;
        int hi = _nodes.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >>> 1;
            int v = _nodes[mid].Index;
            if (v == index)
            {
                return true;
            }

            if (v < index)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return false;
    }

    public bool Equals(NodeSet? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || other._nodes.Length != _nodes.Length)
        {
            return false;
        }

        for (int i = 0; i < _nodes.Length; i++)
        {
            if (!_nodes[i].Equals(other._nodes[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as NodeSet);

    public override int GetHashCode()
    {
        var h = new HashCode();
        foreach (Node n in _nodes)
        {
            h.Add(n.Index);
        }

        return h.ToHashCode();
    }

    public IEnumerator<Node> GetEnumerator() => ((IEnumerable<Node>)_nodes).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _nodes.GetEnumerator();
}
