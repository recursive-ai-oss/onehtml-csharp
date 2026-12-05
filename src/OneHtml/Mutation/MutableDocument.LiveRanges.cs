using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    private LiveRangeSet? _lrSet;

    // True while any live range or node iterator is registered. Every adjustment below is behind this flag, so a document with none
    // pays one branch per mutation and allocates nothing.
    private bool _lrOn;

    /// <summary>
    /// The live ranges and node iterators registered for this document. Registering one makes the DOM mutation algorithms adjust its
    /// boundary points (DOM Standard 4.2.3, 4.4, 4.10, 4.11, 5.5, 6.1); see <see cref="LiveRangeSet"/>.
    /// </summary>
    public LiveRangeSet LiveRanges => _lrSet ??= new LiveRangeSet(this);

    internal void LrSetOn(bool on) => _lrOn = on;

    internal void LrCheckRoom(int registered)
    {
        if (registered >= _opt.MaxLiveRanges)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxLiveRanges (" + _opt.MaxLiveRanges + ") ranges and node iterators are registered.");
        }
    }

    internal int LrCheckNode(MutableNode node) => Check(node);

    internal int LrCheckPoint(BoundaryPoint p)
    {
        int s = Check(p.Node);
        if (p.Offset < 0 || p.Offset > LrLength(s))
        {
            throw new DomException(DomExceptionKind.IndexSizeError, "The offset is past the end of the node.");
        }

        return s;
    }

    // DOM 4.4 "length": data length for character data, 0 for a doctype, the number of children otherwise.
    private int LrLength(int s)
    {
        if (_kind[s] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
        {
            return _dataLen[s];
        }

        if (_kind[s] == (byte)NodeKind.DocumentType)
        {
            return 0;
        }

        int n = 0;
        for (int c = _first[s]; c >= 0; c = _next[c])
        {
            n++;
        }

        return n;
    }

    private int LrIndex(int s)
    {
        int n = 0;
        for (int p = _prev[s]; p >= 0; p = _prev[p])
        {
            n++;
        }

        return n;
    }

    // Inclusive descendant by parent links only: a shadow root is not a descendant of its host (DOM 4.2.1).
    private bool LrInside(int x, int ancestor)
    {
        for (; x >= 0; x = _parent[x])
        {
            if (x == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // DOM 5.5 "live range pre-remove steps", then the 6.1 NodeIterator pre-remove steps, both before the node leaves parent.
    private void LrPreRemove(int node, int parent)
    {
        LiveRangeSet set = _lrSet!;
        int index = LrIndex(node);
        foreach (LiveRange r in set.Ranges)
        {
            if (LrInside(r.SS, node))
            {
                r.SS = parent;
                r.SO = index;
            }
            else if (r.SS == parent && r.SO > index)
            {
                r.SO--;
            }

            if (LrInside(r.ES, node))
            {
                r.ES = parent;
                r.EO = index;
            }
            else if (r.ES == parent && r.EO > index)
            {
                r.EO--;
            }
        }

        foreach (LiveNodeIterator it in set.Iterators)
        {
            LrAdjustPointer(ref it.Ref, ref it.Before, it.Root, node);
            if (it.Cand >= 0)
            {
                LrAdjustPointer(ref it.Cand, ref it.CandBefore, it.Root, node);
            }
        }
    }

    // DOM 6.1 "adjust a node pointer".
    private void LrAdjustPointer(ref int pointerNode, ref bool before, int root, int removed)
    {
        if (!LrInside(pointerNode, removed) || LrInside(root, removed))
        {
            return;
        }

        if (before)
        {
            // The first following node that is inside root and not inside the removed subtree.
            int x = removed;
            while (x >= 0 && x != root)
            {
                if (_next[x] >= 0)
                {
                    if (LrInside(_next[x], root))
                    {
                        pointerNode = _next[x];
                        return;
                    }

                    break;
                }

                x = _parent[x];
            }
        }

        int prev = _prev[removed];
        if (prev < 0)
        {
            pointerNode = _parent[removed];
        }
        else
        {
            // The inclusive descendant of the previous sibling that comes last in tree order.
            while (_last[prev] >= 0)
            {
                prev = _last[prev];
            }

            pointerNode = prev;
        }

        before = false;
    }

    // DOM 4.2.3 "insert" step 5: count nodes are about to go in before reference, so points after it in its parent move along.
    private void LrInsert(int parent, int reference, int count)
    {
        if (count <= 0 || reference < 0)
        {
            return;
        }

        int index = LrIndex(reference);
        foreach (LiveRange r in _lrSet!.Ranges)
        {
            if (r.SS == parent && r.SO > index)
            {
                r.SO += count;
            }

            if (r.ES == parent && r.EO > index)
            {
                r.EO += count;
            }
        }
    }

    // DOM 4.10 "replace data": offset, count (already clamped) and the length of the new data.
    private void LrReplaceData(int node, int offset, int count, int dataLength)
    {
        foreach (LiveRange r in _lrSet!.Ranges)
        {
            if (r.SS == node)
            {
                r.SO = LrAdjustOffset(r.SO, offset, count, dataLength);
            }

            if (r.ES == node)
            {
                r.EO = LrAdjustOffset(r.EO, offset, count, dataLength);
            }
        }
    }

    private static int LrAdjustOffset(int o, int offset, int count, int dataLength)
    {
        if (o > offset && o <= offset + count)
        {
            return offset;
        }

        if (o > offset + count)
        {
            return o + dataLength - count;
        }

        return o;
    }

    // DOM 4.11 "split a Text node", after newNode went into parent right after node.
    private void LrSplit(int node, int newNode, int offset, int parent)
    {
        int next = LrIndex(node) + 1;
        foreach (LiveRange r in _lrSet!.Ranges)
        {
            if (r.SS == node && r.SO > offset)
            {
                r.SS = newNode;
                r.SO -= offset;
            }

            if (r.ES == node && r.EO > offset)
            {
                r.ES = newNode;
                r.EO -= offset;
            }

            if (r.SS == parent && r.SO == next)
            {
                r.SO++;
            }

            if (r.ES == parent && r.EO == next)
            {
                r.EO++;
            }
        }
    }

    // DOM 4.4 "normalize", one following text node (cur) being folded into node whose length so far is length.
    private void LrMerge(int cur, int into, int length)
    {
        int parent = _parent[cur];
        int index = LrIndex(cur);
        foreach (LiveRange r in _lrSet!.Ranges)
        {
            if (r.SS == cur)
            {
                r.SS = into;
                r.SO += length;
            }
            else if (r.SS == parent && r.SO == index)
            {
                r.SS = into;
                r.SO = length;
            }

            if (r.ES == cur)
            {
                r.ES = into;
                r.EO += length;
            }
            else if (r.ES == parent && r.EO == index)
            {
                r.ES = into;
                r.EO = length;
            }
        }
    }

    // A released node must not leave a registered point on a recycled slot: ranges go back to the document start, iterators stop.
    private void LrRelease(List<int> released)
    {
        LiveRangeSet set = _lrSet!;
        var gone = new HashSet<int>(released);
        foreach (LiveRange r in set.Ranges)
        {
            if (gone.Contains(r.SS))
            {
                r.SS = 0;
                r.SO = 0;
            }

            if (gone.Contains(r.ES))
            {
                r.ES = 0;
                r.EO = 0;
            }
        }

        for (int i = set.Iterators.Count - 1; i >= 0; i--)
        {
            LiveNodeIterator it = set.Iterators[i];
            if (gone.Contains(it.Root) || gone.Contains(it.Ref))
            {
                set.Remove(it);
            }
            else if (it.Cand >= 0 && gone.Contains(it.Cand))
            {
                it.Cand = -1;
            }
        }
    }

    // DOM 4.11 "split a Text node".
    internal MutableNode SplitText(int slot, int offset)
    {
        if (_kind[slot] != (byte)NodeKind.Text)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only a text node can be split.");
        }

        int length = _dataLen[slot];
        if (offset < 0 || offset > length)
        {
            throw new DomException(DomExceptionKind.IndexSizeError, "The offset is past the end of the data.");
        }

        int count = length - offset;
        MutableNode created = CreateData(NodeKind.Text, new string(_pool, _dataOff[slot] + offset, count));
        int parent = _parent[slot];
        if (parent >= 0)
        {
            InsertNode(parent, created.Slot, _next[slot]);
            if (_lrOn)
            {
                LrSplit(slot, created.Slot, offset, parent);
            }
        }

        ReplaceData(slot, offset, count, string.Empty);
        return created;
    }
}
