using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Editing;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    private readonly List<int> _scratch = [];

    // ---- tracking: what each touched node looked like when the transaction began ----

    private sealed class BaseRec
    {
        public ulong Key;
        public bool Attached;
        public bool HasStruct;
        public bool HasLinks;
        public ulong Parent;
        public ulong Prev;
        public ulong Next;
        public BaseAttr[]? Attrs;
        public string? Text;
    }

    private readonly Dictionary<int, BaseRec> _base = [];
    private readonly List<int> _baseOrder = [];
    private readonly Dictionary<int, ulong[]> _orderSnap = [];
    private bool _dirty;

    private bool BaseAttachedWalk(int x)
    {
        while (true)
        {
            if (_base.TryGetValue(x, out BaseRec? r))
            {
                return r.Attached;
            }

            if (x == 0)
            {
                return true;
            }

            int p = _parent[x];
            if (p < 0)
            {
                // A shadow root is part of its host's tree.
                if (_kind[x] == (byte)NodeKind.ShadowRoot && _owner[x] >= 0)
                {
                    x = _owner[x];
                    continue;
                }

                return false;
            }

            x = p;
        }
    }

    private BaseRec Rec(int slot)
    {
        if (!_base.TryGetValue(slot, out BaseRec? r))
        {
            r = new BaseRec { Key = KeyOf(slot), Attached = BaseAttachedWalk(slot) };
            _base[slot] = r;
            _baseOrder.Add(slot);
        }

        return r;
    }

    private BaseRec TouchStruct(int n)
    {
        BaseRec r = Rec(n);
        if (!r.HasStruct)
        {
            r.HasStruct = true;
            r.Parent = KeyOf(_parent[n]);
        }

        RecordLinks(n);
        return r;
    }

    // The sibling links of x as they were when the transaction began: called before anything changes them (x moves, or a neighbor does).
    private void RecordLinks(int x)
    {
        if (x < 0)
        {
            return;
        }

        BaseRec r = Rec(x);
        if (!r.HasLinks)
        {
            r.HasLinks = true;
            r.Prev = KeyOf(_prev[x]);
            r.Next = KeyOf(_next[x]);
        }
    }

    private void TouchAttrs(int e)
    {
        BaseRec r = Rec(e);
        if (r.Attrs is null)
        {
            var list = new BaseAttr[_attrCount[e]];
            for (int k = 0; k < list.Length; k++)
            {
                AttrRec a = _attrs[_attrStart[e] + k];
                list[k] = new BaseAttr(a.Ns, _names.NameOf(a.Name), new string(_pool, a.Off, a.Len));
            }

            r.Attrs = list;
        }
    }

    private void TouchText(int t)
    {
        BaseRec r = Rec(t);
        r.Text ??= new string(_pool, _dataOff[t], _dataLen[t]);
    }

    /// <summary>True when edits were made since the last commit.</summary>
    public bool HasPendingChanges => _dirty;

    // ---- structure ----

    private int Depth(int slot)
    {
        // Counts shadow-including ancestors: a shadow root is one level below its host.
        int d = 0;
        int x = slot;
        while (true)
        {
            int p = _parent[x] >= 0 ? _parent[x] : (_kind[x] == (byte)NodeKind.ShadowRoot ? _owner[x] : -1);
            if (p < 0)
            {
                break;
            }

            x = p;
            if (++d > _opt.MaxDepth)
            {
                break;
            }
        }

        return d;
    }

    private int ExactHeight(int slot, int cap)
    {
        // Heights are upper bounds (a removal does not lower them); this walks the subtree, bounded by cap visited nodes.
        var stack = new Stack<(int Node, int Depth)>();
        stack.Push((slot, 0));
        int max = 0;
        int visited = 0;
        while (stack.Count > 0)
        {
            (int n, int d) = stack.Pop();
            if (++visited > cap)
            {
                return int.MaxValue;
            }

            max = Math.Max(max, d);
            for (int c = _first[n]; c >= 0; c = _next[c])
            {
                stack.Push((c, d + 1));
            }
        }

        return max;
    }

    private void CheckDepth(int parent, int node)
    {
        int d = Depth(parent);
        bool frag = _kind[node] == (byte)NodeKind.DocumentFragment;
        int h = frag ? Math.Max(_height[node] - 1, 0) : _height[node];
        if (d + 1 + h <= _opt.MaxDepth)
        {
            return;
        }

        // The bound may be stale (it only falls when recomputed): look at the real subtree before refusing.
        int exact = ExactHeight(node, 4 * _opt.MaxDepth + 1024);
        if (exact != int.MaxValue)
        {
            _height[node] = frag ? exact + 1 : exact;
            h = frag ? Math.Max(exact - 1, 0) : exact;
            if (frag)
            {
                h = Math.Max(exact - 1, 0);
            }

            if (d + 1 + h <= _opt.MaxDepth)
            {
                return;
            }
        }

        throw new DomException(DomExceptionKind.LimitExceeded, "MaxDepth (" + _opt.MaxDepth + ") would be exceeded.");
    }

    private bool IsDoctype(int s) => s >= 0 && _kind[s] == (byte)NodeKind.DocumentType;

    private void ValidatePreInsert(int parent, int node, int reference, int replacing)
    {
        NodeKind pk = (NodeKind)_kind[parent];
        if (pk is not (NodeKind.Document or NodeKind.DocumentFragment or NodeKind.Element or NodeKind.ShadowRoot))
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "The parent cannot have children.");
        }

        // DOM 4.2.3: a node cannot go into a host-including descendant of itself, so the walk goes from a shadow root to its host.
        int guard = 0;
        for (int p = parent; p >= 0 && guard++ <= _count; p = _parent[p] >= 0 ? _parent[p] : (_kind[p] == (byte)NodeKind.ShadowRoot ? _owner[p] : -1))
        {
            if (p == node)
            {
                throw new DomException(DomExceptionKind.HierarchyRequest, "A node cannot be inserted into itself or a descendant.");
            }
        }

        if (_kind[node] == (byte)NodeKind.ShadowRoot)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "A shadow root cannot be inserted.");
        }

        if (reference >= 0 && _parent[reference] != parent)
        {
            throw new DomException(DomExceptionKind.NotFound, "The reference child is not a child of the parent.");
        }

        NodeKind nk = (NodeKind)_kind[node];
        if (nk is NodeKind.Document)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "A document cannot be inserted.");
        }

        if (nk == NodeKind.Text && pk == NodeKind.Document)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "A document cannot have text children.");
        }

        if (nk == NodeKind.DocumentType && pk != NodeKind.Document)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "A doctype can only be a child of a document.");
        }

        if (pk == NodeKind.Document)
        {
            bool parentHasElement = false;
            bool parentHasDoctype = false;
            bool doctypeFollowsRef = false;
            bool elementPrecedesRef = false;
            bool seenRef = reference < 0;
            for (int c = _first[parent]; c >= 0; c = _next[c])
            {
                if (c == replacing)
                {
                    if (c == reference)
                    {
                        seenRef = true;
                    }

                    continue;
                }

                if (c == reference)
                {
                    seenRef = true;
                }

                if (_kind[c] == (byte)NodeKind.Element)
                {
                    parentHasElement = true;
                    if (!seenRef)
                    {
                        elementPrecedesRef = true;
                    }
                }
                else if (_kind[c] == (byte)NodeKind.DocumentType)
                {
                    parentHasDoctype = true;
                    if (seenRef && c != reference)
                    {
                        doctypeFollowsRef = true;
                    }
                }
            }

            bool refIsDoctype = IsDoctype(reference);
            if (nk == NodeKind.DocumentFragment)
            {
                int elements = 0;
                for (int c = _first[node]; c >= 0; c = _next[c])
                {
                    if (_kind[c] == (byte)NodeKind.Text)
                    {
                        throw new DomException(DomExceptionKind.HierarchyRequest, "A document cannot have text children.");
                    }

                    if (_kind[c] == (byte)NodeKind.Element)
                    {
                        elements++;
                    }
                }

                if (elements > 1 || (elements == 1 && (parentHasElement || refIsDoctype || doctypeFollowsRef)))
                {
                    throw new DomException(DomExceptionKind.HierarchyRequest, "A document can have one element child, after its doctype.");
                }
            }
            else if (nk == NodeKind.Element)
            {
                if (parentHasElement || refIsDoctype || doctypeFollowsRef)
                {
                    throw new DomException(DomExceptionKind.HierarchyRequest, "A document can have one element child, after its doctype.");
                }
            }
            else if (nk == NodeKind.DocumentType)
            {
                if (parentHasDoctype || elementPrecedesRef || (reference < 0 && parentHasElement))
                {
                    throw new DomException(DomExceptionKind.HierarchyRequest, "A document can have one doctype, before its element.");
                }
            }
        }

        CheckDepth(parent, node);
    }

    private void UnlinkFromParent(int n)
    {
        int p = _parent[n];
        if (p < 0)
        {
            return;
        }

        BaseRec r = TouchStruct(n);
        RecordLinks(_prev[n]);
        RecordLinks(_next[n]);
        if (r.Parent == KeyOf(p) && !_orderSnap.ContainsKey(p))
        {
            var snap = new List<ulong>();
            for (int c = _first[p]; c >= 0; c = _next[c])
            {
                snap.Add(KeyOf(c));
            }

            _orderSnap[p] = snap.ToArray();
        }

        int pr = _prev[n];
        int nx = _next[n];
        if (pr >= 0)
        {
            _next[pr] = nx;
        }
        else
        {
            _first[p] = nx;
        }

        if (nx >= 0)
        {
            _prev[nx] = pr;
        }
        else
        {
            _last[p] = pr;
        }

        _parent[n] = -1;
        _prev[n] = -1;
        _next[n] = -1;
        _dirty = true;
        if (_rootCount > 0)
        {
            OnUnlinked(p, n);
        }
    }

    private void LinkBefore(int p, int n, int reference)
    {
        TouchStruct(n);
        if (reference >= 0)
        {
            RecordLinks(reference);
            RecordLinks(_prev[reference]);
        }
        else
        {
            RecordLinks(_last[p]);
        }

        _parent[n] = p;
        if (reference >= 0)
        {
            int pr = _prev[reference];
            _prev[n] = pr;
            _next[n] = reference;
            _prev[reference] = n;
            if (pr >= 0)
            {
                _next[pr] = n;
            }
            else
            {
                _first[p] = n;
            }
        }
        else
        {
            int last = _last[p];
            _prev[n] = last;
            _next[n] = -1;
            if (last >= 0)
            {
                _next[last] = n;
            }
            else
            {
                _first[p] = n;
            }

            _last[p] = n;
        }

        int h = _height[n] + 1;
        for (int x = p; x >= 0 && _height[x] < h; x = _parent[x])
        {
            _height[x] = h++;
        }

        _dirty = true;
        if (_rootCount > 0)
        {
            OnLinked(p, n);
        }
    }

    internal void InsertNode(int parent, int node, int reference, int replacing = -1)
    {
        ValidatePreInsert(parent, node, reference, replacing);
        if (reference == node)
        {
            reference = _next[node];
        }

        if (_kind[node] == (byte)NodeKind.DocumentFragment)
        {
            var kids = new List<int>();
            for (int c = _first[node]; c >= 0; c = _next[c])
            {
                kids.Add(c);
            }

            foreach (int c in kids)
            {
                UnlinkFromParent(c);
                LinkBefore(parent, c, reference);
            }

            _height[node] = 0;
        }
        else
        {
            UnlinkFromParent(node);
            LinkBefore(parent, node, reference);
        }
    }

    internal void RemoveNode(int parent, int child)
    {
        if (_parent[child] != parent)
        {
            throw new DomException(DomExceptionKind.NotFound, "The node is not a child of this node.");
        }

        UnlinkFromParent(child);
    }

    internal void ReplaceNode(int parent, int node, int old)
    {
        if (_parent[old] != parent)
        {
            throw new DomException(DomExceptionKind.NotFound, "The node is not a child of this node.");
        }

        if (node == old)
        {
            return;
        }

        int reference = _next[old];
        if (reference == node)
        {
            reference = _next[node];
        }

        ValidatePreInsert(parent, node, reference, old);
        UnlinkFromParent(old);
        InsertNode(parent, node, reference);
    }

    internal void ReplaceAllChildren(int parent, ReadOnlySpan<int> nodes)
    {
        NodeKind pk = (NodeKind)_kind[parent];
        if (pk is not (NodeKind.DocumentFragment or NodeKind.Element or NodeKind.ShadowRoot))
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element, a shadow root or a fragment can have its children replaced.");
        }

        foreach (int n in nodes)
        {
            NodeKind nk = (NodeKind)_kind[n];
            if (nk is NodeKind.Document or NodeKind.DocumentType)
            {
                throw new DomException(DomExceptionKind.HierarchyRequest, "This node cannot be a child here.");
            }

            for (int p = parent; p >= 0; p = _parent[p] >= 0 ? _parent[p] : (_kind[p] == (byte)NodeKind.ShadowRoot ? _owner[p] : -1))
            {
                if (p == n)
                {
                    throw new DomException(DomExceptionKind.HierarchyRequest, "A node cannot be inserted into itself or a descendant.");
                }
            }

            CheckDepth(parent, n);
        }

        RemoveAllChildren(parent);
        foreach (int n in nodes)
        {
            InsertNode(parent, n, -1);
        }
    }

    private void RemoveAllChildren(int parent)
    {
        while (_last[parent] >= 0)
        {
            UnlinkFromParent(_last[parent]);
        }
    }

    internal void SetText(int slot, string text)
    {
        switch ((NodeKind)_kind[slot])
        {
            case NodeKind.Text:
            case NodeKind.Comment:
            case NodeKind.ProcessingInstruction:
                SetData(slot, text);
                break;
            case NodeKind.Element:
            case NodeKind.DocumentFragment:
            case NodeKind.ShadowRoot:
                CheckValue(text.Length);
                int t = text.Length == 0 ? -1 : CreateData(NodeKind.Text, text).Slot;
                RemoveAllChildren(slot);
                if (t >= 0)
                {
                    InsertNode(slot, t, -1);
                }

                _dirty = true;
                break;
        }
    }

    internal void SetData(int slot, string data)
    {
        if (_kind[slot] is not ((byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction))
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "The node has no character data.");
        }

        CheckValue(data.Length);
        if (_pool.AsSpan(_dataOff[slot], _dataLen[slot]).SequenceEqual(data))
        {
            return;
        }

        TouchText(slot);
        int old = _dataLen[slot];
        int off = PoolAdd(data);
        PoolKill(old);
        _dataOff[slot] = off;
        _dataLen[slot] = data.Length;
        _dirty = true;
    }

    internal string DataOf(int slot) => new(_pool, _dataOff[slot], _dataLen[slot]);

    internal string TextContentOf(int slot)
    {
        if (_kind[slot] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
        {
            return DataOf(slot);
        }

        if (_kind[slot] == (byte)NodeKind.DocumentType || _kind[slot] == (byte)NodeKind.Document)
        {
            return string.Empty;
        }

        var sb = new System.Text.StringBuilder();
        var stack = new Stack<int>();
        for (int c = _last[slot]; c >= 0; c = _prev[c])
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            int n = stack.Pop();
            if (_kind[n] == (byte)NodeKind.Text)
            {
                sb.Append(_pool, _dataOff[n], _dataLen[n]);
            }
            else if (_kind[n] == (byte)NodeKind.Element)
            {
                for (int c = _last[n]; c >= 0; c = _prev[c])
                {
                    stack.Push(c);
                }
            }
        }

        return sb.ToString();
    }

    internal bool IsConnectedSlot(int slot)
    {
        int x = slot;
        int steps = 0;
        while (true)
        {
            if (x == 0)
            {
                return true;
            }

            int p = _parent[x];
            if (p < 0)
            {
                if (_kind[x] == (byte)NodeKind.ShadowRoot && _owner[x] >= 0)
                {
                    x = _owner[x];
                    if (++steps > _count)
                    {
                        return false;
                    }

                    continue;
                }

                return false;
            }

            x = p;
            if (++steps > _count)
            {
                return false;
            }
        }
    }

    // ---- attributes ----

    internal int FindAttr(int e, AttributeNamespace ns, int atom)
    {
        int st = _attrStart[e];
        for (int k = 0; k < _attrCount[e]; k++)
        {
            ref AttrRec r = ref _attrs[st + k];
            if (r.Name == atom && r.Ns == ns)
            {
                return st + k;
            }
        }

        return -1;
    }

    // Finds an attribute with no namespace by name, folding ASCII case for HTML elements as Node.GetAttribute does; -1 when absent.
    internal int FindAttrByName(int e, string name)
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            return -1;
        }

        bool fold = _ns[e] == (byte)ElementNamespace.Html;
        string want = fold ? AsciiLower(name) : name;
        int st = _attrStart[e];
        for (int k = 0; k < _attrCount[e]; k++)
        {
            ref AttrRec r = ref _attrs[st + k];
            if (r.Ns != AttributeNamespace.None)
            {
                continue;
            }

            string actual = _names.NameOf(r.Name);
            if (string.Equals(actual, want, StringComparison.Ordinal))
            {
                return st + k;
            }
        }

        return -1;
    }

    private void AddAttrCore(int e, AttributeNamespace ns, int atom, ReadOnlySpan<char> value)
    {
        if (_attrCount[e] >= _opt.MaxAttributesPerElement)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxAttributesPerElement (" + _opt.MaxAttributesPerElement + ") would be exceeded.");
        }

        if (_attrLive >= _opt.MaxTotalAttributes)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxTotalAttributes (" + _opt.MaxTotalAttributes + ") would be exceeded.");
        }

        CheckValue(value.Length);
        int off = PoolAdd(value);
        if (_attrCount[e] == _attrCap[e])
        {
            if (_attrDead > (long)_attrLive + 1024)
            {
                CompactAttrs();
            }

            int newCap = Math.Min(Math.Max(4, _attrCap[e] * 2), _opt.MaxAttributesPerElement);
            EnsureAttrs(newCap);
            Array.Copy(_attrs, _attrStart[e], _attrs, _attrLen, _attrCount[e]);
            _attrDead += _attrCap[e];
            _attrStart[e] = _attrLen;
            _attrCap[e] = newCap;
            _attrLen += newCap;
        }

        _attrs[_attrStart[e] + _attrCount[e]] = new AttrRec { Name = atom, Ns = ns, Off = off, Len = value.Length };
        _attrCount[e]++;
        _attrLive++;
    }

    internal void SetAttrValue(int e, AttributeNamespace ns, string name, string value)
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element has attributes.");
        }

        CheckName(name);
        string n = _ns[e] == (byte)ElementNamespace.Html && ns == AttributeNamespace.None ? AsciiLower(name) : name;
        CheckValue(value.Length);
        int atom = InternName(n);
        int i = FindAttr(e, ns, atom);
        string? previous = _rootCount > 0 && ns == AttributeNamespace.None && (atom == _atomSlotAttr || atom == _atomNameAttr) && i >= 0
            ? new string(_pool, _attrs[i].Off, _attrs[i].Len)
            : null;
        if (i >= 0)
        {
            if (_pool.AsSpan(_attrs[i].Off, _attrs[i].Len).SequenceEqual(value))
            {
                return;
            }

            TouchAttrs(e);
            int off = PoolAdd(value);
            PoolKill(_attrs[i].Len);
            i = FindAttr(e, ns, atom);
            _attrs[i].Off = off;
            _attrs[i].Len = value.Length;
        }
        else
        {
            TouchAttrs(e);
            AddAttrCore(e, ns, atom, value);
        }

        _dirty = true;
        if (_rootCount > 0 && ns == AttributeNamespace.None && (atom == _atomSlotAttr || atom == _atomNameAttr))
        {
            OnAttributeChanged(e, atom, previous, value);
        }
    }

    internal bool RemoveAttrByName(int e, string name)
    {
        int i = FindAttrByName(e, name);
        if (i < 0)
        {
            return false;
        }

        TouchAttrs(e);
        int idx = i - _attrStart[e];
        int removedAtom = _attrs[i].Name;
        string? removedValue = _rootCount > 0 ? new string(_pool, _attrs[i].Off, _attrs[i].Len) : null;
        PoolKill(_attrs[i].Len);
        int count = _attrCount[e];
        Array.Copy(_attrs, i + 1, _attrs, i, count - idx - 1);
        _attrCount[e] = count - 1;
        _attrLive--;
        _attrDead++;
        _dirty = true;
        if (_rootCount > 0 && (removedAtom == _atomSlotAttr || removedAtom == _atomNameAttr))
        {
            OnAttributeChanged(e, removedAtom, removedValue, null);
        }

        return true;
    }

    internal string? AttrValue(int e, string name)
    {
        int i = FindAttrByName(e, name);
        return i < 0 ? null : new string(_pool, _attrs[i].Off, _attrs[i].Len);
    }

    // ---- class list (DOM DOMTokenList over the class attribute) ----

    private static List<string> ClassTokens(string? value)
    {
        var tokens = new List<string>();
        if (value is null)
        {
            return tokens;
        }

        int i = 0;
        while (i < value.Length)
        {
            while (i < value.Length && IsAsciiSpace(value[i]))
            {
                i++;
            }

            int s = i;
            while (i < value.Length && !IsAsciiSpace(value[i]))
            {
                i++;
            }

            if (i > s)
            {
                string t = value.Substring(s, i - s);
                if (!tokens.Contains(t))
                {
                    tokens.Add(t);
                }
            }
        }

        return tokens;
    }

    internal static bool IsAsciiSpace(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r';

    private static void CheckToken(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (token.Length == 0)
        {
            throw new DomException(DomExceptionKind.InvalidCharacter, "A class token must not be empty.");
        }

        foreach (char c in token)
        {
            if (IsAsciiSpace(c))
            {
                throw new DomException(DomExceptionKind.InvalidCharacter, "A class token must not contain whitespace.");
            }
        }
    }

    internal bool ClassEdit(int e, string token, int mode, bool? force)
    {
        // mode: 0 add, 1 remove, 2 toggle, 3 contains
        CheckToken(token);
        if (_kind[e] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element has classes.");
        }

        string? current = AttrValue(e, "class");
        List<string> tokens = ClassTokens(current);
        bool has = tokens.Contains(token);
        if (mode == 3)
        {
            return has;
        }

        bool wantPresent = mode switch
        {
            0 => true,
            1 => false,
            _ => force ?? !has,
        };
        if (wantPresent == has)
        {
            return mode == 2 ? has : false;
        }

        if (wantPresent)
        {
            tokens.Add(token);
        }
        else
        {
            tokens.Remove(token);
        }

        SetAttrValue(e, AttributeNamespace.None, "class", string.Join(' ', tokens));
        return mode == 2 ? wantPresent : true;
    }

    // ---- inline style ----

    internal void SetStyleProp(int e, string property, string value, bool important)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);
        string cur = AttrValue(e, "style") ?? string.Empty;
        string? updated = StyleText.Set(cur, property, value, important, out string? error);
        if (updated is null)
        {
            throw new DomException(DomExceptionKind.InvalidCharacter, error ?? "The declaration is not valid.");
        }

        if (!string.Equals(updated, cur, StringComparison.Ordinal))
        {
            SetAttrValue(e, AttributeNamespace.None, "style", updated);
        }
    }

    internal void RemoveStyleProp(int e, string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        string? cur = AttrValue(e, "style");
        if (cur is null)
        {
            return;
        }

        string? updated = StyleText.Remove(cur, property, out string? error);
        if (updated is null)
        {
            throw new DomException(DomExceptionKind.InvalidCharacter, error ?? "The property name is not valid.");
        }

        if (!string.Equals(updated, cur, StringComparison.Ordinal))
        {
            SetAttrValue(e, AttributeNamespace.None, "style", updated);
        }
    }

    // ---- lifetime ----

    /// <summary>
    /// Frees a detached subtree: its slots become reusable after the next commit and every handle into it becomes stale. Only the root of a
    /// subtree that is not attached can be released.
    /// </summary>
    /// <param name="detachedRoot">The root of a subtree with no parent.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>, or <see cref="DomExceptionKind.HierarchyRequest"/> when the node has a parent or is the document root.</exception>
    public void Release(MutableNode detachedRoot)
    {
        int root = Check(detachedRoot);
        if (root == 0 || _parent[root] >= 0 || _owner[root] >= 0)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only the root of a detached subtree can be released.");
        }

        var stack = new Stack<int>();
        var order = new List<int>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            int s = stack.Pop();
            order.Add(s);
            for (int c = _first[s]; c >= 0; c = _next[c])
            {
                stack.Push(c);
            }

            if (_kind[s] == (byte)NodeKind.Element)
            {
                if (_aux[s] >= 0)
                {
                    stack.Push(_aux[s]);
                }

                for (int k = 0; k < _attrCount[s]; k++)
                {
                    PoolKill(_attrs[_attrStart[s] + k].Len);
                }

                _attrLive -= _attrCount[s];
                _attrDead += _attrCap[s];
            }
            else if (_kind[s] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
            {
                PoolKill(_dataLen[s]);
            }

            if (_rootCount > 0)
            {
                ForgetShadowSlot(s);
            }

            _gen[s]++;
            _flags[s] = 0;
            _live--;
            _pendingFree.Add(s);
        }

        // Remember which released nodes had a sheet-relevant node in their subtree, so a commit can still classify the removal after the
        // slots are gone. Children come after their parent in the pre-order list, so one reverse pass propagates upward (cost: the subtree).
        var has = new Dictionary<int, bool>();
        for (int i = order.Count - 1; i >= 0; i--)
        {
            int s = order[i];
            bool h = has.TryGetValue(s, out bool v) && v;
            if (!h && IsSheetSlot(s))
            {
                h = true;
            }

            if (h)
            {
                _releasedWithSheet.Add(Pack(s, _gen[s] - 1));
                if (_parent[s] >= 0)
                {
                    has[_parent[s]] = true;
                }

                if (_owner[s] >= 0)
                {
                    has[_owner[s]] = true;
                }
            }
        }
    }
}
