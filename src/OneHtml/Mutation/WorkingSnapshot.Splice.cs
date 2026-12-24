using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    private const int MaxSpliceScan = 4096;

    /// <summary>
    /// The snapshot of the latest version made from the one before it when the commit did one thing: inserted or removed a single subtree under an
    /// element. The columns of the earlier snapshot are copied around the gap, node indices after it shifted by the size of the subtree, and the
    /// rows of the subtree written from the working tree, so the cost is memory moves and one integer pass, not a walk of the tree and a map of its
    /// slots. Null when the commit changed anything else, so the caller builds the snapshot whole.
    /// </summary>
    internal WorkingSnapshot? SpliceSnapshot(WorkingSnapshot previous, DocumentChanges ch)
    {
        if (_latest is not null || _dirty || previous.SlotMap is not { } map || previous.Keys is not { } keys || previous.Version + 1 != _version || ch.ToVersion != _version
            || ch.FromVersion != previous.Version || previous.PoolEpoch != _poolEpoch || !ReferenceEquals(previous.Source, this))
        {
            return null;
        }

        if (ch.IsApproximate || ch.Moved.Count != 0 || ch.Inserted.Count + ch.Removed.Count != 1 || ch.Attributes.Count != 0 || ch.Classes.Count != 0 || ch.InlineStyles.Count != 0
            || ch.Text.Count != 0 || ch.SlotsChanged.Count != 0 || ch.ShadowRootsAttached.Count != 0 || ch.CustomElementsChanged.Count != 0 || ch.AdoptedStyleSheetsChanged.Count != 0
            || ch.StyleAttributeIgnoredChanged.Count != 0
            || _rootCount != 0 || !LiveSerializable() || (_manualLists is not null && _manualLists.Count != 0))
        {
            return null;
        }

        Document before = previous.Document;
        Arena old = before.Arena;
        if (old.Uris is not null || old.NodeUri is not null || old.AttrUri is not null || old.NodePrefix is not null || old.AttrPrefix is not null || old.RefTargets is not null
            || old.AdoptedSpecs is not null || _uriOf is not null || _aExt is not null || _isFragmentRoot())
        {
            return null;
        }

        int oldCount = old.Count;
        int p, kr = 0, ki = 0, q, ar = 0, ai = 0;
        int rootSlot, parentSlot, prevSlot, nextSlot;
        List<int>? order = null;
        if (ch.Inserted.Count == 1)
        {
            InsertedNode ins = ch.Inserted[0];
            if (ins.Node.IsNull)
            {
                return null;
            }

            rootSlot = ins.Node.Slot;
            parentSlot = _parent[rootSlot];
            if (parentSlot <= 0 || _kind[parentSlot] != (byte)NodeKind.Element || IdxOf(map, keys, parentSlot, oldCount) < 0 || IdxOf(map, keys, rootSlot, oldCount) >= 0)
            {
                return null;
            }

            prevSlot = _prev[rootSlot];
            nextSlot = _next[rootSlot];
            if (nextSlot >= 0)
            {
                p = IdxOf(map, keys, nextSlot, oldCount);
            }
            else
            {
                // After the last child: at the end of the parent's block, which is where the next node after the parent starts.
                p = -1;
                int a = parentSlot;
                while (true)
                {
                    if (a == 0)
                    {
                        p = oldCount;
                        break;
                    }

                    if (_kind[a] != (byte)NodeKind.Element)
                    {
                        return null;
                    }

                    int an = _next[a];
                    if (an >= 0)
                    {
                        p = IdxOf(map, keys, an, oldCount);
                        break;
                    }

                    a = _parent[a];
                    if (a < 0)
                    {
                        return null;
                    }
                }
            }

            if (p < 0)
            {
                return null;
            }

            order = [];
            var stack = new Stack<int>();
            stack.Push(rootSlot);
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

            ki = order.Count;
            q = 0;
            for (int i = p - 1, scanned = 0; i >= 0; i--, scanned++)
            {
                if (old.Kind[i] == (byte)NodeKind.Element)
                {
                    q = old.AttrStart[i] + old.AttrCount[i];
                    break;
                }

                if (scanned > MaxSpliceScan)
                {
                    return null;
                }
            }
        }
        else
        {
            RemovedNode rem = ch.Removed[0];
            if (rem.Node.IsNull)
            {
                return null;
            }

            rootSlot = rem.Node.Slot;
            p = IdxOf(map, keys, rootSlot, oldCount);
            if (p < 0 || old.Parent[p] <= 0 || old.Kind[old.Parent[p]] != (byte)NodeKind.Element)
            {
                return null;
            }

            parentSlot = rem.OldParent.IsNull ? -1 : rem.OldParent.Slot;
            prevSlot = rem.OldPreviousSibling.IsNull ? -1 : rem.OldPreviousSibling.Slot;
            nextSlot = rem.OldNextSibling.IsNull ? -1 : rem.OldNextSibling.Slot;
            if (parentSlot <= 0 || IdxOf(map, keys, parentSlot, oldCount) != old.Parent[p])
            {
                return null;
            }

            int end;
            if (old.Next[p] >= 0)
            {
                end = old.Next[p];
            }
            else
            {
                end = -1;
                int a = old.Parent[p];
                while (true)
                {
                    if (a == 0)
                    {
                        end = oldCount;
                        break;
                    }

                    if (old.Next[a] >= 0)
                    {
                        end = old.Next[a];
                        break;
                    }

                    a = old.Parent[a];
                    if (a < 0)
                    {
                        return null;
                    }
                }
            }

            kr = end - p;
            if (kr <= 0)
            {
                return null;
            }

            q = 0;
            bool firstElement = true;
            for (int i = p; i < end; i++)
            {
                if (old.Aux[i] >= 0 || old.Kind[i] is not ((byte)NodeKind.Element or (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction))
                {
                    return null;
                }

                if (old.Kind[i] == (byte)NodeKind.Element)
                {
                    if (firstElement)
                    {
                        q = old.AttrStart[i];
                        firstElement = false;
                    }

                    ar += old.AttrCount[i];
                }
            }
        }

        if ((prevSlot >= 0 && IdxOf(map, keys, prevSlot, oldCount) < 0) || (nextSlot >= 0 && IdxOf(map, keys, nextSlot, oldCount) < 0))
        {
            return null;
        }

        int shift = ki - kr;
        int newCount = oldCount + shift;
        int newAttr = old.AttrTotal + ai - ar;
        int tail = p + kr;
        int OldToNew(int x) => x < 0 ? -1 : x < p ? x : x >= tail ? x + shift : -1;

        // The slot map: each slot's index after the change.
        int slots = Math.Max(map.Length, _count);
        var idx = new int[slots];
        for (int s = 0; s < idx.Length; s++)
        {
            int v = s < map.Length ? map[s] : -1;
            idx[s] = v >= 0 && v < oldCount && (int)(uint)keys[v] == s ? OldToNew(v) : -1;
        }

        if (order is not null)
        {
            for (int j = 0; j < ki; j++)
            {
                idx[order[j]] = p + j;
            }
        }

        var newKeys = new ulong[newCount];
        Array.Copy(keys, 0, newKeys, 0, p);
        Array.Copy(keys, tail, newKeys, p + ki, oldCount - tail);
        if (order is not null)
        {
            for (int j = 0; j < ki; j++)
            {
                newKeys[p + j] = Pack(order[j], _gen[order[j]]);
            }
        }

        // Columns that hold the same value for every node of a snapshot of a working document (no source map) are shared between snapshots.
        int[] minusOnes = MinusOnes(newCount);
        int[] zeros = Zeros(newAttr);
        bool noAux = !old.Aux.AsSpan(0, oldCount).ContainsAnyExcept(-1);
        var a2 = new Arena
        {
            Count = newCount,
            AttrTotal = newAttr,
            Kind = Gap(old.Kind, p, kr, ki, oldCount, newCount),
            Ns = Gap(old.Ns, p, kr, ki, oldCount, newCount),
            Flags = Gap(old.Flags, p, kr, ki, oldCount, newCount),
            Name = Gap(old.Name, p, kr, ki, oldCount, newCount),
            AttrCount = Gap(old.AttrCount, p, kr, ki, oldCount, newCount),
            AttrStart = Gap(old.AttrStart, p, kr, ki, oldCount, newCount),
            SrcStart = minusOnes,
            SrcEnd = minusOnes,
            EndStart = minusOnes,
            EndEnd = minusOnes,
            DataOff = Gap(old.DataOff, p, kr, ki, oldCount, newCount),
            DataLen = Gap(old.DataLen, p, kr, ki, oldCount, newCount),
            Parent = Gap(old.Parent, p, kr, ki, oldCount, newCount),
            First = Gap(old.First, p, kr, ki, oldCount, newCount),
            Last = Gap(old.Last, p, kr, ki, oldCount, newCount),
            Next = Gap(old.Next, p, kr, ki, oldCount, newCount),
            Prev = Gap(old.Prev, p, kr, ki, oldCount, newCount),
            Aux = noAux ? minusOnes : Gap(old.Aux, p, kr, ki, oldCount, newCount),
            AName = Gap(old.AName, q, ar, ai, old.AttrTotal, newAttr),
            AFlags = Gap(old.AFlags, q, ar, ai, old.AttrTotal, newAttr),
            ANameStart = zeros,
            ANameEnd = zeros,
            AValStart = zeros,
            AValEnd = zeros,
            AValOff = Gap(old.AValOff, q, ar, ai, old.AttrTotal, newAttr),
            AValLen = Gap(old.AValLen, q, ar, ai, old.AttrTotal, newAttr),
        };

        // Links and attribute starts that point at old indices are moved to the new numbering; the rows of the subtree are written after.
        int attrShift = ai - ar;
        for (int i = 0; i < newCount; i++)
        {
            if (i >= p && i < p + ki)
            {
                continue;
            }

            a2.Parent[i] = OldToNew(a2.Parent[i]);
            a2.First[i] = OldToNew(a2.First[i]);
            a2.Last[i] = OldToNew(a2.Last[i]);
            a2.Next[i] = OldToNew(a2.Next[i]);
            a2.Prev[i] = OldToNew(a2.Prev[i]);
            if (!noAux)
            {
                a2.Aux[i] = OldToNew(a2.Aux[i]);
            }

            if (i >= p + ki && a2.Kind[i] == (byte)NodeKind.Element)
            {
                a2.AttrStart[i] += attrShift;
            }
        }

        // The nodes beside the change point at each other now.
        foreach (int s in new[] { parentSlot, prevSlot, nextSlot })
        {
            if (s < 0)
            {
                continue;
            }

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

        if (order is not null)
        {
            int attrAt = q;
            for (int j = 0; j < ki; j++)
            {
                int s = order[j];
                int i = p + j;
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
                a2.AttrStart[i] = 0;
                a2.AttrCount[i] = 0;
                var flags = (ushort)(F.Synthesized | (_flags[s] & F.StyleAttributeIgnored));
                if ((_flags[s] & FIntegration) != 0)
                {
                    flags |= F.IntegrationPoint;
                }

                if (kind == NodeKind.Element)
                {
                    a2.AttrStart[i] = attrAt;
                    a2.AttrCount[i] = _attrCount[s];
                    for (int k = 0; k < _attrCount[s]; k++)
                    {
                        int row = _attrStart[s] + k;
                        AttrRec r = AttrRecAt(row);
                        a2.AName[attrAt] = r.Name;
                        a2.AFlags[attrAt] = (byte)(AF.ValueSide | ((byte)r.Ns << AF.NsShift) | (byte)AttributeQuote.DoubleQuoted);
                        a2.AValOff[attrAt] = r.Off;
                        a2.AValLen[attrAt] = r.Len;
                        attrAt++;
                    }
                }
                else
                {
                    flags |= F.DataSide;
                    a2.DataOff[i] = _dataOff[s];
                    a2.DataLen[i] = _dataLen[s];
                }

                a2.Flags[i] = flags;
            }
        }

        a2.Side = _pool;
        a2.SideLen = _poolLen;
        int de = before.DocumentElementIndex, dt = before.DoctypeIndex;
        var doc = new Document(a2, NamesForSnapshot(), s_emptySource, _mode, before.IsFragment, de < 0 ? -1 : OldToNew(de), dt < 0 ? -1 : OldToNew(dt), before.DoctypePublicId, before.DoctypeSystemId, [])
        {
            ScriptingEnabled = _scripting,
            IsXmlContent = _xml,
            IsXmlTree = _xml,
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

    // A new array of newLength entries: the first p entries, a gap of ki entries, then the entries after the kr that were replaced.
    private static T[] Gap<T>(T[] src, int p, int kr, int ki, int count, int newLength)
    {
        var dst = new T[Math.Max(newLength, 8)];
        Array.Copy(src, 0, dst, 0, p);
        Array.Copy(src, p + kr, dst, p + ki, count - p - kr);
        return dst;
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
