using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

// Manually assigned slottables across adoption (DOM 4.2.2 "manually assigned nodes", 4.5 "adopt").
//
// A slot's manual list names nodes of the same document by index. Adopting copies a subtree into another arena, so an index cannot follow
// a node. Each node that is in a manual list, or that a list in another document still remembers, gets a ManualToken that tracks where the
// node is now; a list entry for a node that has left the slot's document is kept as a negative number naming the token. When the node (or the
// slot) comes back into the document that holds the list, the entry turns into a local index again, at its old position in the list.
public sealed partial class MutableDocument
{
    /// <summary>Where a manually assigned node is now, and which lists remember it.</summary>
    private sealed class ManualToken
    {
        public MutableDocument Doc = null!;
        public int Slot;
        public int Gen;
        public readonly List<(MutableDocument Doc, int Slot)> Holders = [];
    }

    private Dictionary<int, ManualToken>? _tokenOf;
    private List<ManualToken>? _manualTokens;

    private ManualToken? LiveToken(int node) =>
        _tokenOf is not null && _tokenOf.TryGetValue(node, out ManualToken? t) && t.Gen == _gen[node] ? t : null;

    private ManualToken TokenFor(int node)
    {
        ManualToken? t = LiveToken(node);
        if (t is null)
        {
            t = new ManualToken { Doc = this, Slot = node, Gen = _gen[node] };
            (_tokenOf ??= [])[node] = t;
        }

        return t;
    }

    private int EntryFor(ManualToken t)
    {
        _manualTokens ??= [];
        int k = _manualTokens.IndexOf(t);
        if (k < 0)
        {
            k = _manualTokens.Count;
            _manualTokens.Add(t);
        }

        return -(k + 1);
    }

    private ManualToken? TokenOfEntry(int entry) => _manualTokens is not null && -entry - 1 < _manualTokens.Count ? _manualTokens[-entry - 1] : null;

    // Called while adopting: src still holds the old subtree, the pairs name each old node and its copy in this document.
    private void TransferManual(MutableDocument src, List<(int Old, int New)> pairs)
    {
        if ((src._manualOf is null || src._manualOf.Count == 0) && (src._tokenOf is null || src._tokenOf.Count == 0) && (src._manualLists is null || src._manualLists.Count == 0))
        {
            return;
        }

        // 1. Every node some list remembers now lives here. Lists left behind in the source keep a token entry for it.
        foreach ((int old, int nw) in pairs)
        {
            bool listed = src._manualOf is not null && src._manualOf.ContainsKey(old);
            ManualToken? t = src.LiveToken(old);
            if (!listed && t is null)
            {
                continue;
            }

            t ??= src.TokenFor(old);
            if (listed && src._manualOf!.TryGetValue(old, out int holder) && src._manualLists is not null && src._manualLists.TryGetValue(holder, out List<int>? hl))
            {
                int entry = src.EntryFor(t);
                for (int i = 0; i < hl.Count; i++)
                {
                    if (hl[i] == old)
                    {
                        hl[i] = entry;
                    }
                }

                t.Holders.Add((src, holder));
            }

            src._manualOf?.Remove(old);
            src._tokenOf?.Remove(old);
            t.Doc = this;
            t.Slot = nw;
            t.Gen = _gen[nw];
            (_tokenOf ??= [])[nw] = t;
        }

        // 2. Slots that move bring their lists along; entries for nodes that are not here yet stay tokens.
        foreach ((int old, int nw) in pairs)
        {
            if (src._manualLists is null || !src._manualLists.TryGetValue(old, out List<int>? list))
            {
                continue;
            }

            var moved = new List<int>(list.Count);
            foreach (int e in list)
            {
                ManualToken? t = e < 0 ? src.TokenOfEntry(e) : src.LiveToken(e) ?? src.TokenFor(e);
                if (t is null)
                {
                    continue;
                }

                if (ReferenceEquals(t.Doc, this) && t.Gen == _gen[t.Slot])
                {
                    moved.Add(t.Slot);
                    (_manualOf ??= [])[t.Slot] = nw;
                }
                else
                {
                    moved.Add(EntryFor(t));
                    t.Holders.Add((this, nw));
                }
            }

            (_manualLists ??= [])[nw] = moved;
        }

        // 3. A node that came here may complete a list this document already holds.
        foreach ((_, int nw) in pairs)
        {
            ManualToken? t = LiveToken(nw);
            if (t is null)
            {
                continue;
            }

            foreach ((MutableDocument hd, int hs) in t.Holders.ToArray())
            {
                if (!ReferenceEquals(hd, this) || _manualLists is null || !_manualLists.TryGetValue(hs, out List<int>? hl))
                {
                    continue;
                }

                int entry = EntryFor(t);
                bool found = false;
                for (int i = 0; i < hl.Count; i++)
                {
                    if (hl[i] == entry)
                    {
                        hl[i] = nw;
                        found = true;
                    }
                }

                if (found)
                {
                    (_manualOf ??= [])[nw] = hs;
                    t.Holders.Remove((hd, hs));
                }
            }
        }

        _dirty = true;
        _liveEpoch++;
        src._liveEpoch++;
    }
}
