using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

internal readonly record struct BaseAttr(AttributeNamespace Ns, string Local, string Value, string? Uri = null);

// What the tree looked like at the start of a transaction, or in an earlier snapshot. Keys are (slot, generation) pairs.
internal interface IBaseline
{
    bool Attached(ulong key);

    bool HasBaseline(ulong key);

    ulong Parent(ulong key);

    ulong Prev(ulong key);

    ulong Next(ulong key);

    BaseAttr[]? Attrs(ulong key);

    string? Text(ulong key);

    bool ChildOrder(ulong parent, out ReadOnlySpan<ulong> order);

    // Whether children that stayed under the parent may have changed place among themselves. False spares asking for the order.
    bool MayHaveReordered(ulong parent, ulong child);

    bool IsBaselineChild(ulong child, ulong parent);

    // Whether the node was a style sheet link then. False is also the answer when nothing was recorded because the node is unchanged.
    bool WasSheetLink(ulong key);
}

public sealed partial class MutableDocument
{
    private sealed class TxnBaseline(MutableDocument d) : IBaseline
    {
        private BaseRec? R(ulong key) => d.BaseOf((int)(uint)key);

        public bool Attached(ulong key) => d.BaseAttachedWalk((int)(uint)key);

        public bool HasBaseline(ulong key) => R(key)?.HasStruct == true;

        public ulong Parent(ulong key)
        {
            int s = (int)(uint)key;
            BaseRec? r = R(key);
            return r is { HasStruct: true } ? r.Parent : d.KeyOf(d._parent[s]);
        }

        public ulong Prev(ulong key)
        {
            int s = (int)(uint)key;
            BaseRec? r = R(key);
            return r is { HasLinks: true } ? r.Prev : d.KeyOf(d._prev[s]);
        }

        public ulong Next(ulong key)
        {
            int s = (int)(uint)key;
            BaseRec? r = R(key);
            return r is { HasLinks: true } ? r.Next : d.KeyOf(d._next[s]);
        }

        public BaseAttr[]? Attrs(ulong key) => R(key)?.Attrs;

        public string? Text(ulong key) => R(key)?.Text;

        public bool ChildOrder(ulong parent, out ReadOnlySpan<ulong> order)
        {
            if (d._orderSnap.TryGetValue((int)(uint)parent, out (int Start, int Count) at))
            {
                order = d._orderBuf.AsSpan(at.Start, at.Count);
                return true;
            }

            order = default;
            return false;
        }

        // Nodes never taken out keep their order among themselves, so only one that left this parent and is back can have changed place. The
        // recorded order of a long list is then not looked at when a commit only takes from it and adds to it.
        public bool MayHaveReordered(ulong parent, ulong child) => R(child) is { HasStruct: true } && d._orderSnap.ContainsKey((int)(uint)parent);

        public bool IsBaselineChild(ulong child, ulong parent)
        {
            if (d.WasOutside((int)(uint)child))
            {
                return false;
            }

            BaseRec? r = R(child);
            return r is null || !r.HasStruct || (r.Attached && r.Parent == parent);
        }

        // A slot is not reused before the commit, so its name is still that of the recorded node even if it has been released.
        public bool WasSheetLink(ulong key)
        {
            int s = (int)(uint)key;
            if (R(key)?.Attrs is not { } attrs || !d.IsHtmlLink(s))
            {
                return false;
            }

            foreach (BaseAttr a in attrs)
            {
                if (a.Local == "rel" && RuleGatherer.IsStyleSheetRel(a.Value))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private sealed class SnapshotBaseline(WorkingSnapshot e, List<ulong> touched) : IBaseline
    {
        private readonly Arena _a = e.Document.Arena;

        public bool Attached(ulong key)
        {
            int i = e.IndexOf(key);
            if (i < 0)
            {
                return false;
            }

            while (true)
            {
                if (_a.Parent[i] >= 0)
                {
                    i = _a.Parent[i];
                }
                else if (_a.Kind[i] == (byte)NodeKind.ShadowRoot && _a.Aux[i] >= 0)
                {
                    i = _a.Aux[i];
                }
                else
                {
                    break;
                }
            }

            return i == 0;
        }

        public bool HasBaseline(ulong key) => true;

        private ulong KeyOfIndex(int i) => i < 0 ? 0 : e.KeyAt(i);

        public ulong Parent(ulong key)
        {
            int i = e.IndexOf(key);
            return i < 0 ? 0 : KeyOfIndex(_a.Parent[i]);
        }

        public ulong Prev(ulong key)
        {
            int i = e.IndexOf(key);
            return i < 0 ? 0 : KeyOfIndex(_a.Prev[i]);
        }

        public ulong Next(ulong key)
        {
            int i = e.IndexOf(key);
            return i < 0 ? 0 : KeyOfIndex(_a.Next[i]);
        }

        public BaseAttr[]? Attrs(ulong key)
        {
            int i = e.IndexOf(key);
            if (i < 0 || _a.Kind[i] != (byte)NodeKind.Element)
            {
                return null;
            }

            var list = new BaseAttr[_a.AttrCount[i]];
            for (int k = 0; k < list.Length; k++)
            {
                var at = new Attr(e.Document, _a.AttrStart[i] + k);
                list[k] = new BaseAttr(at.Namespace, at.LocalName, at.Value.ToString(), at.Namespace == AttributeNamespace.Other ? at.NamespaceUri : null);
            }

            return list;
        }

        public string? Text(ulong key)
        {
            int i = e.IndexOf(key);
            if (i < 0 || _a.Kind[i] is not ((byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction))
            {
                return null;
            }

            return new Node(e.Document, i).Data.ToString();
        }

        public bool ChildOrder(ulong parent, out ReadOnlySpan<ulong> order)
        {
            int i = e.IndexOf(parent);
            if (i < 0)
            {
                order = default;
                return false;
            }

            var keys = new List<ulong>();
            for (int c = _a.First[i]; c >= 0; c = _a.Next[c])
            {
                keys.Add(e.KeyAt(c));
            }

            order = keys.ToArray();
            return true;
        }

        public bool IsBaselineChild(ulong child, ulong parent) => true;

        private HashSet<ulong>? _reordered;

        // A snapshot numbers its nodes in document order, so the children that stayed are in the old order when the index of each there is
        // below that of the next one. A child no commit touched has the neighbors it had then, so only the pairs that start at a touched one
        // need looking at, and the cost follows what changed and not how many children a parent has.
        public bool MayHaveReordered(ulong parent, ulong child) => (_reordered ??= Reordered()).Contains(parent);

        private HashSet<ulong> Reordered()
        {
            var reordered = new HashSet<ulong>();
            MutableDocument d = e.Source;
            foreach (ulong key in touched)
            {
                int was = e.IndexOf(key);
                if (was < 0 || !d.Alive(key))
                {
                    continue;
                }

                int slot = (int)(uint)key, under = d._parent[slot];
                if (under < 0)
                {
                    continue;
                }

                ulong parent = d.KeyOf(under);
                int i = e.IndexOf(parent);
                if (i < 0 || _a.Parent[was] != i)
                {
                    continue;
                }

                // Past nodes that are new here or came from another parent, to the next one that stayed.
                for (int c = d._next[slot]; c >= 0; c = d._next[c])
                {
                    int next = e.IndexOf(d.KeyOf(c));
                    if (next >= 0 && _a.Parent[next] == i)
                    {
                        if (next < was)
                        {
                            reordered.Add(parent);
                        }

                        break;
                    }
                }
            }

            return reordered;
        }

        public bool WasSheetLink(ulong key)
        {
            int i = e.IndexOf(key);
            if (i < 0 || _a.Kind[i] != (byte)NodeKind.Element || _a.Ns[i] != (byte)ElementNamespace.Html)
            {
                return false;
            }

            var node = new Node(e.Document, i);
            return node.LocalName == "link" && node.GetAttribute("rel") is { } rel && RuleGatherer.IsStyleSheetRel(rel);
        }
    }

    // Work lists reused by every call: classification runs inside a commit and calls no user code, so nothing else can be using them. What a
    // call returns is built into exact-size arrays (and the shared empty array when there is nothing to report), because the result is kept
    // by the journal and by every observer.
    private readonly List<int> _ccPath = [];
    private static readonly List<ulong> s_noKeys = [];
    private readonly HashSet<ulong> _clSeen = [];
    private readonly Dictionary<int, bool> _clMemo = [];
    private readonly HashSet<ulong> _clClcSeen = [];
    private readonly List<ulong> _clSurvivors = [];
    private readonly List<InsertedNode> _clInserted = [];
    private readonly List<RemovedNode> _clRemoved = [];
    private readonly List<MovedNode> _clMoved = [];
    private readonly List<MutableNode> _clClc = [];
    private readonly List<AttributeChange> _clAttributes = [];
    private readonly List<ClassChange> _clClasses = [];
    private readonly List<InlineStyleChange> _clInline = [];
    private readonly List<TextChange> _clText = [];

    // The list's contents as an array, and the list emptied for the next call (and cut back to size when one call made it big).
    private static T[] TakeAll<T>(List<T> list)
    {
        if (list.Count == 0)
        {
            return [];
        }

        T[] result = list.ToArray();
        list.Clear();
        if (list.Capacity > 4096)
        {
            list.Capacity = 16;
        }

        return result;
    }

    private static void Reset<T>(HashSet<T> set)
    {
        set.Clear();
        if (set.EnsureCapacity(0) > 4096)
        {
            set.TrimExcess();
        }
    }
    private readonly Stack<int> _shStack = new();

    private bool ConnectedKey(ulong key, Dictionary<int, bool> memo)
    {
        if (!Alive(key))
        {
            return false;
        }

        int slot = (int)(uint)key;
        if (memo.TryGetValue(slot, out bool known))
        {
            return known;
        }

        // Walk up until a node whose answer is known, then record the answer for the whole path, so a long chain costs one walk, not one per node.
        List<int> path = _ccPath;
        path.Clear();
        int x = slot;
        bool result;
        while (true)
        {
            if (x == 0)
            {
                result = true;
                break;
            }

            if (memo.TryGetValue(x, out bool m))
            {
                result = m;
                break;
            }

            path.Add(x);
            int p = _parent[x];
            if (p < 0 && _kind[x] == (byte)NodeKind.ShadowRoot && _owner[x] >= 0)
            {
                // A shadow root is connected when its host is.
                p = _owner[x];
            }

            if (p < 0 || path.Count > _count)
            {
                result = false;
                break;
            }

            x = p;
        }

        foreach (int s in path)
        {
            memo[s] = result;
        }

        return result;
    }

    private static bool IsSurvivor(IBaseline p, MutableDocument d, ulong key, Dictionary<int, bool> memo) => key != 0 && p.Attached(key) && d.ConnectedKey(key, memo);

    private bool IsHtmlLink(int s) => _kind[s] == (byte)NodeKind.Element && _name[s] == _atomLink && _ns[s] == (byte)ElementNamespace.Html;

    // A node that bears on which style sheets apply, or on what they say, as it is now: a style or base element, the doctype, or a link
    // the rule gather would take a sheet from. Other links (preload, icon and so on) do not count.
    private bool IsSheetSlot(int s)
    {
        if (s < 0)
        {
            return false;
        }

        if (_kind[s] == (byte)NodeKind.DocumentType)
        {
            return true;
        }

        if (_kind[s] != (byte)NodeKind.Element)
        {
            return false;
        }

        if (_name[s] == _atomStyle || _name[s] == _atomBase)
        {
            return true;
        }

        if (!IsHtmlLink(s))
        {
            return false;
        }

        for (int k = 0; k < _attrCount[s]; k++)
        {
            AttrRec a = AttrRecAt(_attrStart[s] + k);
            if (_names.NameOf(a.Name) == "rel" && RuleGatherer.IsStyleSheetRel(_pool.AsSpan(a.Off, a.Len)))
            {
                return true;
            }
        }

        return false;
    }

    // Now or at the baseline: a link that has just stopped being a style sheet link still changes the sheets.
    private bool IsOrWasSheet(IBaseline p, ulong key) => IsSheetSlot((int)(uint)key) || p.WasSheetLink(key);

    // Whether one of the changed attributes of a sheet element (or of a link that was one) can change the sheet, where it comes from, or
    // whether it applies. The others are only what selectors may read, which the change of the attribute covers.
    private bool AffectSheets(int slot, List<AttributeDelta> deltas)
    {
        foreach (AttributeDelta d in deltas)
        {
            // By local name in any namespace: the gather reads attributes by name, which a namespaced attribute can answer to.
            bool affects = _name[slot] == _atomBase ? d.LocalName is "href"
                // HTML 4.2.6 "the style element": media, type, blocking and the title of the style sheet set; disabled as the DOM property reflects it here.
                : _name[slot] == _atomStyle ? d.LocalName is "media" or "type" or "disabled" or "title"
                // HTML 4.2.4 "the link element" and 4.6.7.8 "stylesheet": what the sheet is fetched with and whether it applies.
                : d.LocalName is "rel" or "href" or "media" or "type" or "disabled" or "title" or "charset" or "crossorigin" or "integrity" or "referrerpolicy";
            if (affects)
            {
                return true;
            }
        }

        return false;
    }

    private bool SubtreeHasSheet(IBaseline p, ulong key)
    {
        if (!Alive(key))
        {
            return _releasedWithSheet.Contains(key) || p.WasSheetLink(key);
        }

        Stack<int> stack = _shStack;
        stack.Clear();
        stack.Push((int)(uint)key);
        while (stack.Count > 0)
        {
            int s = stack.Pop();
            if (IsSheetSlot(s) || (IsHtmlLink(s) && p.WasSheetLink(KeyOf(s))))
            {
                return true;
            }

            for (int c = _first[s]; c >= 0; c = _next[c])
            {
                stack.Push(c);
            }
        }

        return false;
    }

    private DocumentChanges Classify(IBaseline p, IReadOnlyList<ulong> candidates, long from, long to)
    {
        HashSet<ulong> seen = _clSeen;
        Dictionary<int, bool> memo = _clMemo;
        HashSet<ulong> clcSeen = _clClcSeen;
        List<InsertedNode> inserted = _clInserted;
        List<RemovedNode> removed = _clRemoved;
        List<MovedNode> moved = _clMoved;
        List<MutableNode> clc = _clClc;
        List<ulong> survivors = _clSurvivors;
        Dictionary<ulong, List<ulong>>? groups = null;
        List<ulong>? groupOrder = null;
        StyleImpact impact = StyleImpact.None;
        bool sheets = _sheetNodes > 0;

        // A call that threw part way would have left its work lists dirty.
        seen.Clear();
        memo.Clear();
        clcSeen.Clear();
        survivors.Clear();
        inserted.Clear();
        removed.Clear();
        moved.Clear();
        clc.Clear();
        _clAttributes.Clear();
        _clClasses.Clear();
        _clInline.Clear();
        _clText.Clear();

        void AddClc(ulong parentKey)
        {
            if (parentKey != 0 && IsSurvivor(p, this, parentKey, memo) && clcSeen.Add(parentKey))
            {
                clc.Add(HandleOf(parentKey));
            }
        }

        for (int ci = 0; ci < candidates.Count; ci++)
        {
            ulong key = candidates[ci];
            if (key == 0 || !seen.Add(key))
            {
                continue;
            }

            int slot = (int)(uint)key;
            bool alive = Alive(key);
            bool baseAtt = p.Attached(key);
            bool nowAtt = alive && ConnectedKey(key, memo);
            if (!baseAtt && !nowAtt)
            {
                continue;
            }

            if (baseAtt && !nowAtt)
            {
                ulong bp = p.Parent(key);
                if (bp != 0 && !ConnectedKey(bp, memo))
                {
                    // Not a removal root (it left a subtree that is itself gone), but a sheet that was attached in the baseline is still lost.
                    if (sheets && SubtreeHasSheet(p, key))
                    {
                        impact |= StyleImpact.StyleSheets;
                    }

                    continue;
                }

                removed.Add(new RemovedNode(HandleOf(key), HandleOf(bp), HandleOf(p.Prev(key)), HandleOf(p.Next(key))));
                AddClc(bp);
                impact |= StyleImpact.Structure;
                if (sheets && (SubtreeHasSheet(p, key) || (bp != 0 && Alive(bp) && IsSheetSlot((int)(uint)bp))))
                {
                    impact |= StyleImpact.StyleSheets;
                }
            }
            else if (!baseAtt)
            {
                int par = _parent[slot];
                ulong pk = KeyOf(par);
                if (par >= 0 && !p.Attached(pk))
                {
                    continue;
                }

                inserted.Add(new InsertedNode(HandleOf(key), HandleOf(pk), HandleOf(KeyOf(_prev[slot])), HandleOf(KeyOf(_next[slot]))));
                AddClc(pk);
                impact |= StyleImpact.Structure;
                if (sheets && (SubtreeHasSheet(p, key) || IsSheetSlot(par)))
                {
                    impact |= StyleImpact.StyleSheets;
                }
            }
            else
            {
                survivors.Add(key);
                ulong bp = p.Parent(key);
                ulong np = KeyOf(_parent[slot]);
                if (bp != np)
                {
                    moved.Add(new MovedNode(HandleOf(key), HandleOf(bp), HandleOf(p.Prev(key)), HandleOf(p.Next(key)), HandleOf(np), HandleOf(KeyOf(_prev[slot])), HandleOf(KeyOf(_next[slot]))));
                    AddClc(bp);
                    AddClc(np);
                    impact |= StyleImpact.Structure;
                    if (sheets && (SubtreeHasSheet(p, key) || IsSheetSlot(_parent[slot]) || (bp != 0 && Alive(bp) && IsSheetSlot((int)(uint)bp))))
                    {
                        impact |= StyleImpact.StyleSheets;
                    }
                }
                else if (bp != 0 && Alive(np) && p.MayHaveReordered(np, key))
                {
                    // Only under a parent whose children may have been reordered can a survivor have changed place among its siblings.
                    groups ??= [];
                    groupOrder ??= [];
                    if (!groups.TryGetValue(np, out List<ulong>? g))
                    {
                        groups[np] = g = [];
                        groupOrder.Add(np);
                    }

                    g.Add(key);
                }
            }
        }

        // Nodes that stayed under the same parent may still have changed place among their siblings: the nodes outside a longest
        // increasing subsequence of the survivors' order are the ones that moved.
        foreach (ulong pk in groupOrder ?? s_noKeys)
        {
            if (!p.ChildOrder(pk, out ReadOnlySpan<ulong> order) || !Alive(pk))
            {
                continue;
            }

            var rank = new Dictionary<ulong, int>();
            for (int i = 0; i < order.Length; i++)
            {
                if (p.IsBaselineChild(order[i], pk))
                {
                    rank[order[i]] = i;
                }
            }

            var seqKeys = new List<ulong>();
            var seqRank = new List<int>();
            for (int c = _first[(int)(uint)pk]; c >= 0; c = _next[c])
            {
                ulong ck = KeyOf(c);
                if (rank.TryGetValue(ck, out int rk))
                {
                    seqKeys.Add(ck);
                    seqRank.Add(rk);
                }
            }

            int m = seqKeys.Count;
            var weight = new long[m];
            for (int i = 0; i < m; i++)
            {
                weight[i] = p.HasBaseline(seqKeys[i]) ? 1 : m + 1;
            }

            bool[] keep = WeightedIncreasing(seqRank, weight, order.Length);
            bool any = false;
            for (int i = 0; i < m; i++)
            {
                if (keep[i])
                {
                    continue;
                }

                ulong key = seqKeys[i];
                int slot = (int)(uint)key;
                moved.Add(new MovedNode(HandleOf(key), HandleOf(pk), HandleOf(p.Prev(key)), HandleOf(p.Next(key)), HandleOf(pk), HandleOf(KeyOf(_prev[slot])), HandleOf(KeyOf(_next[slot]))));
                any = true;
                impact |= StyleImpact.Structure;
                // Reordering the children of a sheet element changes the order of its text.
                if (sheets && (SubtreeHasSheet(p, key) || IsSheetSlot((int)(uint)pk)))
                {
                    impact |= StyleImpact.StyleSheets;
                }
            }

            if (any)
            {
                AddClc(pk);
            }
        }

        List<AttributeChange> attributes = _clAttributes;
        List<ClassChange> classes = _clClasses;
        List<InlineStyleChange> inline = _clInline;
        List<TextChange> text = _clText;
        foreach (ulong key in survivors)
        {
            int slot = (int)(uint)key;
            if (_kind[slot] == (byte)NodeKind.Element)
            {
                BaseAttr[]? old = p.Attrs(key);
                if (old is null)
                {
                    continue;
                }

                List<AttributeDelta>? deltas = DiffAttrs(slot, old);
                if (deltas is null)
                {
                    continue;
                }

                MutableNode h = HandleOf(key);
                attributes.Add(new AttributeChange(h, deltas));
                impact |= StyleImpact.Attributes;
                if (sheets && IsOrWasSheet(p, key) && AffectSheets(slot, deltas))
                {
                    impact |= StyleImpact.StyleSheets;
                }

                foreach (AttributeDelta dl in deltas)
                {
                    if (dl.Namespace != AttributeNamespace.None)
                    {
                        continue;
                    }

                    if (dl.LocalName == "class")
                    {
                        List<string> o = ClassTokens(dl.Old);
                        List<string> n = ClassTokens(dl.New);
                        var add = n.FindAll(t => !o.Contains(t));
                        var rem = o.FindAll(t => !n.Contains(t));
                        if (add.Count > 0 || rem.Count > 0)
                        {
                            classes.Add(new ClassChange(h, add, rem));
                        }
                    }
                    else if (dl.LocalName == "style")
                    {
                        DiffInline(h, dl.Old, dl.New, inline);
                    }
                }
            }
            else if (_kind[slot] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
            {
                string? old = p.Text(key);
                if (old is null)
                {
                    continue;
                }

                string now = DataOf(slot);
                if (!string.Equals(old, now, StringComparison.Ordinal))
                {
                    text.Add(new TextChange(HandleOf(key), old, now));
                    impact |= StyleImpact.Text;
                    if (sheets && IsSheetSlot(_parent[slot]))
                    {
                        impact |= StyleImpact.StyleSheets;
                    }
                }
            }
        }

        Reset(seen);
        memo.Clear();
        if (memo.EnsureCapacity(0) > 4096)
        {
            memo.TrimExcess();
        }

        Reset(clcSeen);
        survivors.Clear();
        return new DocumentChanges(from, to, TakeAll(inserted), TakeAll(removed), TakeAll(moved), TakeAll(attributes), TakeAll(classes), TakeAll(inline), TakeAll(text), TakeAll(clc), impact, false);
    }

    private MutableNode HandleOf(ulong key) => key == 0 ? default : new MutableNode(this, (int)(uint)key, (int)(key >> 32));

    // The elements of an increasing subsequence of maximum total weight, by a Fenwick tree over the ranks.
    private static bool[] WeightedIncreasing(List<int> seq, long[] weight, int rankCount)
    {
        int m = seq.Count;
        var keep = new bool[m];
        if (m == 0)
        {
            return keep;
        }

        var bestW = new long[rankCount + 2];
        var bestI = new int[rankCount + 2];
        Array.Fill(bestI, -1);
        var dp = new long[m];
        var pred = new int[m];
        long total = -1;
        int end = -1;
        for (int i = 0; i < m; i++)
        {
            int r = seq[i] + 1;
            long w = 0;
            int pi = -1;
            for (int x = r - 1; x > 0; x -= x & -x)
            {
                if (bestW[x] > w)
                {
                    w = bestW[x];
                    pi = bestI[x];
                }
            }

            dp[i] = w + weight[i];
            pred[i] = pi;
            for (int x = r; x <= rankCount; x += x & -x)
            {
                if (dp[i] > bestW[x])
                {
                    bestW[x] = dp[i];
                    bestI[x] = i;
                }
            }

            if (dp[i] > total)
            {
                total = dp[i];
                end = i;
            }
        }

        for (int i = end; i >= 0; i = pred[i])
        {
            keep[i] = true;
        }

        return keep;
    }

    private List<AttributeDelta>? DiffAttrs(int slot, BaseAttr[] old)
    {
        int n = _attrCount[slot];
        int st = _attrStart[slot];
        List<AttributeDelta>? list = null;
        Dictionary<(AttributeNamespace, string, string?), int>? oldIndex = null;
        if (old.Length > 16 || n > 16)
        {
            oldIndex = new Dictionary<(AttributeNamespace, string, string?), int>(old.Length);
            for (int i = 0; i < old.Length; i++)
            {
                oldIndex.TryAdd((old[i].Ns, old[i].Local, old[i].Uri), i);
            }
        }

        var matched = new bool[old.Length];
        for (int k = 0; k < n; k++)
        {
            AttrRec r = AttrRecAt(st + k);
            string local = _names.NameOf(r.Name);
            int oi = -1;
            if (oldIndex is not null)
            {
                if (oldIndex.TryGetValue((r.Ns, local, r.Ns == AttributeNamespace.Other ? AttrUriOfRow(r, 0) : null), out int f))
                {
                    oi = f;
                }
            }
            else
            {
                for (int i = 0; i < old.Length; i++)
                {
                    if (old[i].Ns == r.Ns && string.Equals(old[i].Local, local, StringComparison.Ordinal) && (r.Ns != AttributeNamespace.Other || string.Equals(old[i].Uri, AttrUriOfRow(r, 0), StringComparison.Ordinal)))
                    {
                        oi = i;
                        break;
                    }
                }
            }

            if (oi >= 0)
            {
                matched[oi] = true;
                if (!_pool.AsSpan(r.Off, r.Len).SequenceEqual(old[oi].Value))
                {
                    (list ??= []).Add(new AttributeDelta(r.Ns, local, old[oi].Value, new string(_pool, r.Off, r.Len)) { NamespaceUri = r.Ns == AttributeNamespace.Other ? AttrUriOfRow(r, 0) : null });
                }
            }
            else
            {
                (list ??= []).Add(new AttributeDelta(r.Ns, local, null, new string(_pool, r.Off, r.Len)) { NamespaceUri = r.Ns == AttributeNamespace.Other ? AttrUriOfRow(r, 0) : null });
            }
        }

        for (int i = 0; i < old.Length; i++)
        {
            if (!matched[i])
            {
                (list ??= []).Add(new AttributeDelta(old[i].Ns, old[i].Local, old[i].Value, null) { NamespaceUri = old[i].Uri });
            }
        }

        return list;
    }

    private static List<(string Property, string Value)> ParseInline(string? text)
    {
        var result = new List<(string, string)>();
        if (string.IsNullOrEmpty(text))
        {
            return result;
        }

        CssTree tree = CssTree.ParseDeclarationList(text);
        foreach (CssNode n in tree.Nodes)
        {
            if (n.Kind != CssNodeKind.Declaration)
            {
                continue;
            }

            string name = n.Name.StartsWith("--", StringComparison.Ordinal) ? n.Name : AsciiLower(n.Name);
            string value = n.ValueText.ToString().Trim();
            if (n.IsImportant)
            {
                value += " !important";
            }

            int at = result.FindIndex(x => x.Item1 == name);
            if (at >= 0)
            {
                result.RemoveAt(at);
            }

            result.Add((name, value));
        }

        return result;
    }

    private static void DiffInline(MutableNode element, string? oldText, string? newText, List<InlineStyleChange> into)
    {
        List<(string Property, string Value)> o = ParseInline(oldText);
        List<(string Property, string Value)> n = ParseInline(newText);
        foreach ((string prop, string value) in n)
        {
            int oi = o.FindIndex(x => x.Property == prop);
            if (oi < 0)
            {
                into.Add(new InlineStyleChange(element, prop, null, value));
            }
            else if (!string.Equals(o[oi].Value, value, StringComparison.Ordinal))
            {
                into.Add(new InlineStyleChange(element, prop, o[oi].Value, value));
            }
        }

        foreach ((string prop, string value) in o)
        {
            if (!n.Exists(x => x.Property == prop))
            {
                into.Add(new InlineStyleChange(element, prop, value, null));
            }
        }
    }
}
