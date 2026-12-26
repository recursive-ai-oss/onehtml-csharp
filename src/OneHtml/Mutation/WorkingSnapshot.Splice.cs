using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    // More subtrees than this inserted and removed by one commit are built whole: every link of the arena is compared with each place.
    private const int MostSpliced = 64;

    // One place where the earlier numbering and the next one part: a removed block of Removed nodes from At, or a run of new siblings, put
    // before the node at At, whose Count slots lie in the list of new slots from First. Depth is that of the run's parent.
    private record struct Seam(int At, int Removed, int Depth, int First, int Count);

    /// <summary>
    /// The snapshot of the latest version made from the one before it when the commit inserted and removed subtrees under elements, together
    /// with any changes of attributes and character data. The columns of the earlier snapshot are copied around the places that changed, node
    /// indices after each shifted by what it added or took, and the rows of the new nodes and changed elements written from the working tree,
    /// so the cost is memory moves and one integer pass, not a walk of the tree and a map of its slots. Null when the commit changed anything
    /// else, so the caller builds the snapshot whole.
    /// </summary>
    internal WorkingSnapshot? SpliceSnapshot(WorkingSnapshot previous, DocumentChanges ch)
    {
        if (_latest is not null || _dirty || previous.SlotMap is not { } map || previous.Keys is not { } keys || ch.ToVersion != _version
            || ch.FromVersion != previous.Version || previous.PoolEpoch != _poolEpoch || !ReferenceEquals(previous.Source, this))
        {
            return null;
        }

        int subtrees = ch.Inserted.Count + ch.Removed.Count;
        if (ch.IsApproximate || ch.Moved.Count != 0 || subtrees == 0 || subtrees > MostSpliced || ch.ShadowRootsAttached.Count != 0 || ch.AdoptedStyleSheetsChanged.Count != 0
            || ch.StyleAttributeIgnoredChanged.Count != 0
            || (_manualLists is not null && _manualLists.Count != 0))
        {
            return null;
        }

        Document before = previous.Document;
        Arena old = before.Arena;
        if (old.Uris is not null || old.NodeUri is not null || old.AttrUri is not null || old.NodePrefix is not null || old.AttrPrefix is not null
            || _uriOf is not null || _isFragmentRoot())
        {
            return null;
        }

        int oldCount = old.Count;
        int kr = 0, ar = 0, ai = 0;
        var seams = new List<Seam>(subtrees);
        var order = new List<int>();

        // The survivors whose links to children or siblings are written again, by slot.
        var relinked = new List<int>(3 * subtrees);

        HashSet<int>? gone = null;
        foreach (RemovedNode rem in ch.Removed)
        {
            int at = rem.Node.IsNull ? -1 : IdxOf(map, keys, rem.Node.Slot, oldCount);
            if (at < 0 || old.Parent[at] <= 0 || old.Kind[old.Parent[at]] != (byte)NodeKind.Element
                || rem.OldParent.IsNull || IdxOf(map, keys, rem.OldParent.Slot, oldCount) != old.Parent[at])
            {
                return null;
            }

            int end = EndOfBlock(old, at);
            if (end <= at)
            {
                return null;
            }

            for (int i = at; i < end; i++)
            {
                if (old.Aux[i] >= 0 || old.Kind[i] is not ((byte)NodeKind.Element or (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction))
                {
                    return null;
                }

                if (old.Kind[i] == (byte)NodeKind.Element)
                {
                    ar += old.AttrCount[i];
                }
            }

            kr += end - at;
            seams.Add(new Seam(at, end - at, 0, 0, 0));
            (gone ??= []).Add(at);
        }

        foreach (int at in gone ?? [])
        {
            int prev = old.Prev[at], next = old.Next[at];
            while (prev >= 0 && gone!.Contains(prev))
            {
                prev = old.Prev[prev];
            }

            while (next >= 0 && gone!.Contains(next))
            {
                next = old.Next[next];
            }

            relinked.Add((int)(uint)keys[old.Parent[at]]);
            if (prev >= 0)
            {
                relinked.Add((int)(uint)keys[prev]);
            }

            if (next >= 0)
            {
                relinked.Add((int)(uint)keys[next]);
            }
        }

        if (ch.Inserted.Count != 0)
        {
            var roots = new HashSet<int>(ch.Inserted.Count);
            foreach (InsertedNode ins in ch.Inserted)
            {
                if (ins.Node.IsNull || IdxOf(map, keys, ins.Node.Slot, oldCount) >= 0 || !roots.Add(ins.Node.Slot))
                {
                    return null;
                }
            }

            int found = 0;
            var stack = new Stack<int>();
            foreach (InsertedNode ins in ch.Inserted)
            {
                // A run of new siblings is taken from its first one: the one that no new node precedes.
                int head = ins.Node.Slot, prev = _prev[head];
                if (prev >= 0 && IdxOf(map, keys, prev, oldCount) < 0)
                {
                    continue;
                }

                int parent = _parent[head];
                int parentAt = parent <= 0 || _kind[parent] != (byte)NodeKind.Element ? -1 : IdxOf(map, keys, parent, oldCount);
                if (parentAt < 0)
                {
                    return null;
                }

                int first = order.Count, s = head;
                for (; s >= 0 && IdxOf(map, keys, s, oldCount) < 0; s = _next[s])
                {
                    if (!roots.Contains(s))
                    {
                        return null;
                    }

                    found++;
                    stack.Push(s);
                    while (stack.Count > 0)
                    {
                        int n = stack.Pop();
                        order.Add(n);
                        byte kind = _kind[n];
                        if (kind == (byte)NodeKind.Element)
                        {
                            if (_aux[n] >= 0)
                            {
                                return null;
                            }

                            for (int k = 0; k < _attrCount[n]; k++)
                            {
                                if (AttrNs(_attrStart[n] + k) == AttributeNamespace.Other || (_aExt is not null && _aExt[_attrStart[n] + k] != 0))
                                {
                                    return null;
                                }
                            }

                            ai += _attrCount[n];
                        }
                        else if (kind is not ((byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction))
                        {
                            return null;
                        }

                        for (int c = _last[n]; c >= 0; c = _prev[c])
                        {
                            stack.Push(c);
                        }
                    }
                }

                // Before the next sibling that was there, or after the last child, where the parent's block ends.
                int at = s >= 0 ? IdxOf(map, keys, s, oldCount) : EndOfBlock(old, parentAt);
                if (at < 0)
                {
                    return null;
                }

                int depth = 0;
                for (int a = parentAt; a > 0; a = old.Parent[a])
                {
                    depth++;
                }

                seams.Add(new Seam(at, 0, depth, first, order.Count - first));
                relinked.Add(parent);
                if (prev >= 0)
                {
                    relinked.Add(prev);
                }

                if (s >= 0)
                {
                    relinked.Add(s);
                }
            }

            if (found != ch.Inserted.Count)
            {
                return null;
            }
        }

        // In the order of the nodes. At one index what is put there comes before what is taken from there, and the run of a deeper parent,
        // which ends that parent's block, before that of one further out.
        seams.Sort(static (x, y) => x.At != y.At ? x.At.CompareTo(y.At) : x.Removed != y.Removed ? x.Removed.CompareTo(y.Removed) : y.Depth.CompareTo(x.Depth));

        // From each cut on, the nodes that stay move by its delta more.
        var cuts = new int[seams.Count];
        var deltas = new int[seams.Count];
        for (int k = 0, copied = 0; k < seams.Count; k++)
        {
            Seam seam = seams[k];
            if (seam.At < copied)
            {
                return null;
            }

            copied = seam.At + seam.Removed;
            cuts[k] = copied;
            deltas[k] = seam.Count - seam.Removed;
        }

        int ki = order.Count;
        int newCount = oldCount - kr + ki;
        int After(int x)
        {
            int moved = x;
            for (int k = 0; x >= 0 && k < cuts.Length && x >= cuts[k]; k++)
            {
                moved += deltas[k];
            }

            return moved;
        }

        // The slot map: each slot's index after the change. A slot freed by a removal may be in use again by a new node.
        var idx = new int[Math.Max(map.Length, _count)];
        map.AsSpan().CopyTo(idx);
        idx.AsSpan(map.Length).Fill(-1);
        IndexRuns.Shift(idx.AsSpan(0, map.Length), cuts, deltas);
        foreach (Seam seam in seams)
        {
            for (int i = seam.At; i < seam.At + seam.Removed; i++)
            {
                idx[(int)(uint)keys[i]] = -1;
            }
        }

        var newKeys = new ulong[newCount];
        Splice(keys, newKeys, oldCount, seams);
        var added = new int[ki];
        for (int k = 0, shift = 0; k < seams.Count; k++)
        {
            Seam seam = seams[k];
            for (int j = 0; j < seam.Count; j++)
            {
                int s = order[seam.First + j], i = seam.At + shift + j;
                added[seam.First + j] = i;
                idx[s] = i;
                newKeys[i] = Pack(s, _gen[s]);
            }

            shift += deltas[k];
        }

        // Columns that hold the same value for every node of a snapshot of a working document (no source map) are shared between snapshots.
        int[] minusOnes = MinusOnes(newCount);
        bool noAux = !old.Aux.AsSpan(0, oldCount).ContainsAnyExcept(-1);
        T[] Column<T>(T[] src)
        {
            var dst = new T[Math.Max(newCount, 8)];
            Splice(src, dst, oldCount, seams);
            return dst;
        }

        var a2 = new Arena
        {
            Count = newCount,
            Kind = Column(old.Kind),
            Ns = Column(old.Ns),
            Flags = Column(old.Flags),
            Name = Column(old.Name),
            AttrCount = Column(old.AttrCount),
            AttrStart = Column(old.AttrStart),
            SrcStart = minusOnes,
            SrcEnd = minusOnes,
            EndStart = minusOnes,
            EndEnd = minusOnes,
            DataOff = Column(old.DataOff),
            DataLen = Column(old.DataLen),
            Parent = Column(old.Parent),
            First = Column(old.First),
            Last = Column(old.Last),
            Next = Column(old.Next),
            Prev = Column(old.Prev),
            Aux = noAux ? minusOnes : Column(old.Aux),
        };

        // Links that point at old indices are moved to the new numbering. The elements that stay keep their attribute rows where they are.
        // The entries of the new nodes are moved with the rest and written afterwards, as are the links that pointed at what was removed.
        IndexRuns.Shift(a2.Parent.AsSpan(0, newCount), cuts, deltas);
        IndexRuns.Shift(a2.First.AsSpan(0, newCount), cuts, deltas);
        IndexRuns.Shift(a2.Last.AsSpan(0, newCount), cuts, deltas);
        IndexRuns.Shift(a2.Next.AsSpan(0, newCount), cuts, deltas);
        IndexRuns.Shift(a2.Prev.AsSpan(0, newCount), cuts, deltas);
        if (!noAux)
        {
            IndexRuns.Shift(a2.Aux.AsSpan(0, newCount), cuts, deltas);
        }

        // The nodes beside the changes point at each other now.
        foreach (int s in relinked)
        {
            int i = idx[s];
            if (i < 0)
            {
                return null;
            }

            a2.First[i] = Ix(idx, _first[s]);
            a2.Last[i] = Ix(idx, _last[s]);
            a2.Next[i] = Ix(idx, _next[s]);
            a2.Prev[i] = Ix(idx, _prev[s]);
        }

        for (int j = 0; j < ki; j++)
        {
            a2.Kind[added[j]] = _kind[order[j]];
        }

        // Text of nodes that stayed, and the elements that stayed and had attributes changed: those get new rows like the new elements.
        foreach (TextChange t in ch.Text)
        {
            if (IndexIn(map, keys, t.Node.Key, oldCount) < 0 || IndexIn(idx, newKeys, t.Node.Key, newCount) is not (>= 0 and int i))
            {
                continue;
            }

            int s = t.Node.Slot;
            if ((NodeKind)a2.Kind[i] is not (NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction) || _kind[s] != a2.Kind[i])
            {
                return null;
            }

            a2.DataOff[i] = _dataOff[s];
            a2.DataLen[i] = _dataLen[s];
        }

        var changed = new List<int>(ch.Attributes.Count + ch.Classes.Count + ch.InlineStyles.Count);
        bool Note(MutableNode element)
        {
            if (IndexIn(map, keys, element.Key, oldCount) < 0 || IndexIn(idx, newKeys, element.Key, newCount) is not (>= 0 and int i))
            {
                return true;
            }

            changed.Add(i);
            return a2.Kind[i] == (byte)NodeKind.Element && _kind[element.Slot] == (byte)NodeKind.Element;
        }

        foreach (AttributeChange c in ch.Attributes)
        {
            if (!Note(c.Element))
            {
                return null;
            }
        }

        foreach (ClassChange c in ch.Classes)
        {
            if (!Note(c.Element))
            {
                return null;
            }
        }

        foreach (InlineStyleChange c in ch.InlineStyles)
        {
            if (!Note(c.Element))
            {
                return null;
            }
        }

        foreach (int was in LaidOutAnew(old, map, keys, previous.Version))
        {
            // Not one of those taken out: its slot is no longer where it was.
            if (IndexIn(idx, newKeys, keys[was], newCount) is >= 0 and int i)
            {
                changed.Add(i);
            }
        }

        Unique(changed);
        int appended = ai, left = ar;
        foreach (int i in changed)
        {
            int s = (int)(uint)newKeys[i];
            appended += _attrCount[s];
            left += a2.AttrCount[i];
            a2.AttrCount[i] = 0;
        }

        int attrAt = AppendRows(a2, old, appended, left);
        foreach (int i in changed)
        {
            if (!WriteRows(a2, i, (int)(uint)newKeys[i], ref attrAt))
            {
                return null;
            }
        }

        for (int j = 0; j < ki; j++)
        {
            int s = order[j];
            int i = added[j];
            var kind = (NodeKind)_kind[s];
            a2.Kind[i] = (byte)kind;
            a2.Ns[i] = _ns[s];
            a2.Name[i] = kind is NodeKind.Element or NodeKind.DocumentType or NodeKind.ProcessingInstruction ? _name[s] : 0;
            a2.Parent[i] = Ix(idx, _parent[s]);
            a2.First[i] = Ix(idx, _first[s]);
            a2.Last[i] = Ix(idx, _last[s]);
            a2.Next[i] = Ix(idx, _next[s]);
            a2.Prev[i] = Ix(idx, _prev[s]);
            if (!noAux)
            {
                a2.Aux[i] = -1;
            }

            a2.DataOff[i] = 0;
            a2.DataLen[i] = 0;
            var flags = (ushort)(F.Synthesized | (_flags[s] & F.StyleAttributeIgnored));
            if ((_flags[s] & FIntegration) != 0)
            {
                flags |= F.IntegrationPoint;
            }

            if (kind == NodeKind.Element)
            {
                // No namespace of its own, as seen above.
                WriteRows(a2, i, s, ref attrAt);
            }
            else
            {
                flags |= F.DataSide;
                a2.DataOff[i] = _dataOff[s];
                a2.DataLen[i] = _dataLen[s];
            }

            a2.Flags[i] = flags;
        }

        a2.Side = _pool;
        a2.SideLen = _poolLen;
        CopyRootTables(a2, idx, newKeys);
        int de = before.DocumentElementIndex, dt = before.DoctypeIndex;
        var doc = new Document(a2, NamesForSnapshot(), s_emptySource, _mode, before.IsFragment, After(de), After(dt), before.DoctypePublicId, before.DoctypeSystemId, [])
        {
            ScriptingEnabled = _scripting,
            IsXmlContent = _xml,
            IsXmlTree = _xml,
            CustomFacts = LiveSerializable() ? null : CustomFactsOf(newKeys, newCount),
        };
        _latest = new WorkingSnapshot(this, _version, doc, idx, newKeys, _poolEpoch);
        SnapshotsSpliced++;
        return _latest;
    }

    private bool _isFragmentRoot() => _kind[0] != (byte)NodeKind.Document;

    private int IdxOf(int[] map, ulong[] keys, int slot, int count)
    {
        if ((uint)slot >= (uint)map.Length)
        {
            return -1;
        }

        int i = map[slot];
        return i >= 0 && i < count && keys[i] == Pack(slot, _gen[slot]) ? i : -1;
    }

    private static int Ix(int[] idx, int slot) => slot < 0 ? -1 : idx[slot];

    // Where the block of the node at i ends: at the next node that is not inside it. -1 inside template contents, which this numbering
    // does not tell.
    private static int EndOfBlock(Arena a, int i)
    {
        while (i > 0)
        {
            if (a.Next[i] >= 0)
            {
                return a.Next[i];
            }

            i = a.Parent[i];
        }

        return i == 0 ? a.Count : -1;
    }

    // Writes the attribute rows of the element at i from the working tree, from row at on. False at an attribute of a namespace of its own.
    private bool WriteRows(Arena a, int i, int s, ref int at)
    {
        a.AttrStart[i] = at;
        a.AttrCount[i] = _attrCount[s];
        for (int k = 0; k < _attrCount[s]; k++, at++)
        {
            AttrRec r = AttrRecAt(_attrStart[s] + k);
            if (r.Ns == AttributeNamespace.Other)
            {
                return false;
            }

            a.AName[at] = r.Name;
            a.AFlags[at] = SnapshotAttrFlags(r.Ns);
            a.AValOff[at] = r.Off;
            a.AValLen[at] = r.Len;
        }

        return true;
    }

    // Copies the entries that stay from the first count of src into dst, leaving room for the new ones at each seam.
    private static void Splice<T>(T[] src, T[] dst, int count, List<Seam> seams)
    {
        int from = 0, to = 0;
        foreach (Seam seam in seams)
        {
            int length = seam.At - from;
            Array.Copy(src, from, dst, to, length);
            from = seam.At + seam.Removed;
            to += length + seam.Count;
        }

        Array.Copy(src, from, dst, to, count - from);
    }

    private int[]? _minusOnes;
    private int[]? _zeros;

    private int[] MinusOnes(int n)
    {
        int[]? m = _minusOnes;
        if (m is null || m.Length < n)
        {
            m = new int[n + (n >> 2) + 8];
            Array.Fill(m, -1);
            _minusOnes = m;
        }

        return m;
    }

    private int[] Zeros(int n)
    {
        int[]? m = _zeros;
        if (m is null || m.Length < n)
        {
            _zeros = m = new int[n + (n >> 2) + 8];
        }

        return m;
    }
}
