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
        public bool Attached;
        public bool HasStruct;
        public bool HasLinks;
        public ulong Parent;
        public ulong Prev;
        public ulong Next;
        public BaseAttr[]? Attrs;
        public string? Text;
    }

    // _baseOrder and _baseKeys list the touched nodes in the order they were first touched: a commit classifies those. Only a node that was in
    // the document when the transaction began needs to remember what it looked like (and a link element, whose old rel tells whether it was a
    // style sheet); any other is merely marked Outside, so building and changing a tree that is not in the document records next to nothing.
    // _baseAt is indexed by slot: an index into _baseRecs, or NotTouched or Outside. The records are reused from one transaction to the next.
    private const int NotTouched = -1;
    private const int Outside = -2;
    private int[] _baseAt = [];
    private readonly List<BaseRec> _baseRecs = [];
    private readonly List<int> _baseOrder = [];
    private readonly List<ulong> _baseKeys = [];
    private int _baseUsed;
    // The number of the running transaction. A node whose slot carries it in _born did not exist when the transaction began.
    private int _txn = 1;
    // The child order of a parent as it was when its first child was removed in the transaction: (start, count) into _orderBuf, which is reused.
    private readonly Dictionary<int, (int Start, int Count)> _orderSnap = [];
    private ulong[] _orderBuf = [];
    private int _orderLen;

    private void ClearOrderSnap()
    {
        _orderSnap.Clear();
        _orderLen = 0;
        if (_orderBuf.Length > 1 << 16)
        {
            _orderBuf = [];
        }
    }
    private bool _dirty;

    private bool BaseAttachedWalk(int x)
    {
        while (true)
        {
            int at = (uint)x < (uint)_baseAt.Length ? _baseAt[x] : NotTouched;
            if (at >= 0)
            {
                return _baseRecs[at].Attached;
            }

            if (at == Outside)
            {
                return false;
            }

            if (x == 0)
            {
                return true;
            }

            if (_born[x] == _txn)
            {
                return false;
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

    // Lists the node as touched and returns what is kept about it: null when nothing needs to be, the node having been outside the document.
    private BaseRec? Rec(int slot)
    {
        if ((uint)slot < (uint)_baseAt.Length)
        {
            int at = _baseAt[slot];
            if (at >= 0)
            {
                return _baseRecs[at];
            }

            if (at == Outside)
            {
                return null;
            }
        }

        bool attached = BaseAttachedWalk(slot);
        if (slot >= _baseAt.Length)
        {
            int old = _baseAt.Length;
            Array.Resize(ref _baseAt, Math.Max(_kind.Length, slot + 1));
            Array.Fill(_baseAt, NotTouched, old, _baseAt.Length - old);
        }

        ulong key = KeyOf(slot);
        _baseOrder.Add(slot);
        _baseKeys.Add(key);
        if (!attached && !IsHtmlLink(slot))
        {
            _baseAt[slot] = Outside;
            return null;
        }

        BaseRec r;
        if (_baseUsed < _baseRecs.Count)
        {
            r = _baseRecs[_baseUsed];
        }
        else
        {
            r = new BaseRec();
            _baseRecs.Add(r);
        }

        r.Attached = attached;
        _baseAt[slot] = _baseUsed++;
        return r;
    }

    private BaseRec? BaseOf(int slot) => (uint)slot < (uint)_baseAt.Length && _baseAt[slot] >= 0 ? _baseRecs[_baseAt[slot]] : null;

    private bool WasOutside(int slot) => (uint)slot < (uint)_baseAt.Length && _baseAt[slot] == Outside;

    // Ends the transaction's records: the slots go back to "untouched" and the record objects are wiped for the next one.
    private void ClearBase()
    {
        foreach (int slot in _baseOrder)
        {
            _baseAt[slot] = NotTouched;
        }

        for (int i = 0; i < _baseUsed; i++)
        {
            BaseRec r = _baseRecs[i];
            r.HasStruct = false;
            r.HasLinks = false;
            r.Attrs = null;
            r.Text = null;
        }

        _baseUsed = 0;
        _baseOrder.Clear();
        _baseKeys.Clear();
        _txn++;
    }

    private BaseRec? TouchStruct(int n)
    {
        BaseRec? r = Rec(n);
        if (r is null)
        {
            return null;
        }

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

        if (Rec(x) is { HasLinks: false } r)
        {
            r.HasLinks = true;
            r.Prev = KeyOf(_prev[x]);
            r.Next = KeyOf(_next[x]);
        }
    }

    private void TouchAttrs(int e)
    {
        if (Rec(e) is { Attrs: null } r)
        {
            var list = new BaseAttr[_attrCount[e]];
            for (int k = 0; k < list.Length; k++)
            {
                AttrRec a = AttrRecAt(_attrStart[e] + k);
                list[k] = new BaseAttr(a.Ns, _names.NameOf(a.Name), new string(_pool, a.Off, a.Len), a.Ns == AttributeNamespace.Other ? AttrUriOfRow(a, 0) : null);
            }

            r.Attrs = list;
        }
    }

    private void TouchText(int t)
    {
        if (Rec(t) is { } r)
        {
            r.Text ??= new string(_pool, _dataOff[t], _dataLen[t]);
        }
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
        bool frag = IsFragmentLike(node);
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

    // A shadow root is a DocumentFragment (DOM 4.8): inserting one inserts its children and leaves it empty.
    private bool IsFragmentLike(int s) => _kind[s] is (byte)NodeKind.DocumentFragment or (byte)NodeKind.ShadowRoot;

    private bool IsDoctype(int s) => s >= 0 && _kind[s] == (byte)NodeKind.DocumentType;

    // The step up of "host-including inclusive ancestor" (DOM 4.2.1): the parent, or for the root of a shadow tree its host, or for a template's
    // contents (a DocumentFragment whose host is the template element, HTML 4.12.3) the template. -1 at the top.
    private int HostIncludingParent(int p) =>
        _parent[p] >= 0 ? _parent[p] : (_kind[p] is (byte)NodeKind.ShadowRoot or (byte)NodeKind.DocumentFragment ? _owner[p] : -1);

    // DOM 4.2.3 "ensure pre-insertion validity" steps 1 and 2, which come before every check that looks at the child.
    private void CheckParentAndAncestor(int parent, int node)
    {
        NodeKind pk = (NodeKind)_kind[parent];
        if (pk is not (NodeKind.Document or NodeKind.DocumentFragment or NodeKind.Element or NodeKind.ShadowRoot))
        {
            throw new DomException(DomExceptionKind.HierarchyRequestError, "The parent cannot have children.");
        }

        // DOM 4.2.3: a node cannot go into a host-including descendant of itself, so the walk goes from a shadow root to its host.
        int guard = 0;
        for (int p = parent; p >= 0 && guard++ <= _count; p = HostIncludingParent(p))
        {
            if (p == node)
            {
                throw new DomException(DomExceptionKind.HierarchyRequestError, "A node cannot be inserted into itself or a descendant.");
            }
        }
    }

    private void ValidatePreInsert(int parent, int node, int reference, int replacing)
    {
        CheckParentAndAncestor(parent, node);
        NodeKind pk = (NodeKind)_kind[parent];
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
                    if (reference >= 0 && seenRef && c != reference)
                    {
                        doctypeFollowsRef = true;
                    }
                }
            }

            bool refIsDoctype = IsDoctype(reference);
            if (nk == NodeKind.DocumentFragment || nk == NodeKind.ShadowRoot)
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

    // Whether the focused element is the node or inside it, through shadow roots to their hosts.
    private bool FocusedIsInside(int n)
    {
        MutableNode f = _events!.Focused;
        if (f.IsStale || !f.IsConnected)
        {
            return false;
        }

        return RecursiveAI.OneHtml.Events.TreeAlgo<MutableNode, RecursiveAI.OneHtml.Events.MutableNav>.IsShadowIncludingInclusiveAncestor(Make(n), f);
    }

    private void UnlinkFromParent(int n, bool moving = false)
    {
        int p = _parent[n];
        if (p < 0)
        {
            return;
        }

        if (!moving && _events is { Focused.IsNull: false } && FocusedIsInside(n))
        {
            // Taking the focused element (or one holding it) out of the tree blurs it first, while it is still in place. The HTML
            // focus fixup steps leave focus on the viewport without events; Chrome fires blur and focusout at the removed element
            // (related target null, activeElement already the body), and so do we.
            RecursiveAI.OneHtml.Events.Focus.Update(this, _events.Focused, default);
            if (_parent[n] != p)
            {
                return;
            }
        }

        if (!moving && _endsOnRemoval is { Count: > 0 })
        {
            EndTopLayerStates(n);
        }

        if (_lrOn)
        {
            // DOM 4.2.3 "remove": the live range and NodeIterator pre-remove steps run while the node is still in place.
            LrPreRemove(n, p);
        }

        if (_idIndexes is not null)
        {
            IdUnlinking(p, n);
        }

        // A node taken out of template content is still a node of the template contents owner document until it is inserted elsewhere.
        bool fromTemplate = TracksTemplateDocument && CeInTemplateContent(n);

        BaseRec? r = TouchStruct(n);
        RecordLinks(_prev[n]);
        RecordLinks(_next[n]);
        // The order matters only under a parent that was in the document, which is where its children were recorded.
        if (r is { Attached: true } && r.Parent == KeyOf(p) && !_orderSnap.ContainsKey(p))
        {
            int count = 0;
            for (int c = _first[p]; c >= 0; c = _next[c])
            {
                count++;
            }

            if (_orderLen + count > _orderBuf.Length)
            {
                Array.Resize(ref _orderBuf, Math.Max(_orderBuf.Length * 2, _orderLen + count));
            }

            int at = _orderLen;
            for (int c = _first[p]; c >= 0; c = _next[c])
            {
                _orderBuf[at++] = KeyOf(c);
            }

            _orderSnap[p] = (_orderLen, count);
            _orderLen = at;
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
        if (fromTemplate)
        {
            CeEnsure(n).TemplateDocument = true;
        }

        if (_rootCount > 0)
        {
            OnUnlinked(p, n);
        }
        _treeVersion++;
        _structVersion++;
        if (_scEver)
        {
            ScAfterRemove(p, n);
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
        if (_endsOnRemoval is { Count: > 0 })
        {
            // Which shadow hosts have a fullscreen element below them follows the tree.
            _formOverrides?.ForgetTreeFacts();
        }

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
        if (_idIndexes is not null)
        {
            IdLinked(n);
        }

        _treeVersion++;
        _structVersion++;
        if (_formWaiting is not null && IsInSnapshotTree(p))
        {
            WakeFormStates(n);
        }
    }

    internal void InsertNode(int parent, int node, int reference, int replacing = -1, bool suppress = false)
    {
        if (MoOn)
        {
            MoPrecheck();
        }

        ValidatePreInsert(parent, node, reference, replacing);
        if (_ceData is not null || _ceRegistry is not null)
        {
            CeAdoptOnInsert(parent, node);
        }

        if (reference == node)
        {
            reference = _next[node];
        }

        int postStart = _post.Count;
        // A select's selectedcontent update rewrites children, so it waits until the whole mutation is done: run at the removal half of a
        // move, it could drop the reference child and leave the node linked beside a child that is gone.
        ScBeginDefer();
        bool deferred = true;
        try
        {
            bool observed = MoOn;
            // DOM 4.2.3 "insert": previousSibling is read before the node leaves its old place.
            int previous = observed ? (reference >= 0 ? _prev[reference] : _last[parent]) : -1;
            if (IsFragmentLike(node))
            {
                var kids = new List<int>();
                for (int c = _first[node]; c >= 0; c = _next[c])
                {
                    kids.Add(c);
                }

                MutableNode[]? kidsH = observed ? HandlesOf(kids) : null;
                foreach (int c in kids)
                {
                    MoRemoveNode(c, true);
                }

                if (observed && kids.Count > 0)
                {
                    MoQueueChildList(node, null, kids, -1, -1, kidsH);
                }

                if (_lrOn)
                {
                    // DOM 4.2.3 "insert" step 5, before any node goes in.
                    LrInsert(parent, reference, kids.Count);
                }

                foreach (int c in kids)
                {
                    LinkInserted(parent, c, ref reference);
                }

                _height[node] = 0;
                if (observed && !suppress && kids.Count > 0)
                {
                    MoQueueChildList(parent, kids, null, previous, reference);
                }
            }
            else
            {
                MoRemoveNode(node, false);
                if (_lrOn)
                {
                    // The node has left its old place first, so a move within one parent counts its removal before the insertion.
                    LrInsert(parent, reference, 1);
                }

                LinkInserted(parent, node, ref reference);
                if (observed && !suppress)
                {
                    MoQueueChildList(parent, [node], null, previous, reference);
                }
            }

            deferred = false;
            ScEndDefer();
            if (_hooks is not null)
            {
                FireChildrenChanged(parent);
                FirePostConnection(postStart);
            }
        }
        finally
        {
            if (deferred)
            {
                ScEndDefer();
            }

            if (_post.Count > postStart)
            {
                CutBack(_post, postStart);
            }
        }
    }

    internal void RemoveNode(int parent, int child)
    {
        if (MoOn)
        {
            MoPrecheck();
        }

        if (_parent[child] != parent)
        {
            throw new DomException(DomExceptionKind.NotFound, "The node is not a child of this node.");
        }

        MoRemoveNode(child, false);
    }

    internal void ReplaceNode(int parent, int node, int old)
    {
        if (MoOn)
        {
            MoPrecheck();
        }

        CheckParentAndAncestor(parent, node);
        if (_parent[old] != parent)
        {
            throw new DomException(DomExceptionKind.NotFoundError, "The node is not a child of this node.");
        }

        // Replacing a child with itself changes nothing, but an observer still sees it leave and come back (DOM 4.2.3 "replace").
        if (node == old && !MoOn && !_lrOn && _hooks is null)
        {
            return;
        }

        // As in InsertNode: the reference child must still be there after the node and the old child have left.
        ScBeginDefer();
        try
        {
            int reference = _next[old];
            if (reference == node)
            {
                reference = _next[node];
            }

            ValidatePreInsert(parent, node, reference, old);
            bool observed = MoOn;
            int previous = _prev[old];
            List<int>? added = null;
            if (observed)
            {
                added = [];
                if (IsFragmentLike(node))
                {
                    for (int c = _first[node]; c >= 0; c = _next[c])
                    {
                        added.Add(c);
                    }
                }
                else
                {
                    added.Add(node);
                    // The node is adopted first: it leaves its old place with a record of its own, before the child is removed.
                    MoRemoveNode(node, false);
                }
            }
            else if ((_lrOn || _hooks is not null) && !IsFragmentLike(node))
            {
                // DOM 4.2.3 "replace" adopts the node before the child is removed, and that removal moves live ranges and runs the removing steps.
                MoRemoveNode(node, false);
            }

            List<int>? removed = null;
            MutableNode[]? removedH = null;
            if (_parent[old] == parent)
            {
                if (observed)
                {
                    removed = [old];
                    removedH = [Make(old)];
                }

                MoRemoveNode(old, true);
            }

            // A removing step may have taken the reference child away.
            if (reference >= 0 && _parent[reference] != parent)
            {
                reference = -1;
            }

            InsertNode(parent, node, reference, -1, true);
            if (observed)
            {
                MoQueueChildList(parent, added, removed, previous, reference, removedH);
            }
        }
        finally
        {
            ScEndDefer();
        }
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

            for (int p = parent; p >= 0; p = HostIncludingParent(p))
            {
                if (p == n)
                {
                    throw new DomException(DomExceptionKind.HierarchyRequest, "A node cannot be inserted into itself or a descendant.");
                }
            }

            CheckDepth(parent, n);
        }

        if (MoOn || _hooks is not null)
        {
            MoPrecheck();
            ReplaceAllObserved(parent, nodes);
            return;
        }

        // One update after the last child, as for the observed replace all.
        ScBeginDefer();
        try
        {
            RemoveAllChildren(parent);
            foreach (int n in nodes)
            {
                InsertNode(parent, n, -1);
            }
        }
        finally
        {
            ScEndDefer();
        }
    }

    private void RemoveAllChildren(int parent)
    {
        ScBeginDefer();
        try
        {
            while (_first[parent] >= 0)
            {
                UnlinkFromParent(_first[parent]);
            }
        }
        finally
        {
            ScEndDefer();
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
                if (MoOn)
                {
                    MoPrecheck();
                }

                int t = text.Length == 0 ? -1 : CreateData(NodeKind.Text, text).Slot;
                if (MoOn || _hooks is not null)
                {
                    ReplaceAllObserved(slot, t >= 0 ? [t] : []);
                    break;
                }

                // One update after the text is in, as for the observed replace all.
                ScBeginDefer();
                try
                {
                    RemoveAllChildren(slot);
                    if (t >= 0)
                    {
                        InsertNode(slot, t, -1);
                    }
                }
                finally
                {
                    ScEndDefer();
                }

                _dirty = true;
                break;
        }
    }

    // DOM 4.10 "set data": replace data of the node with offset 0, its whole length and the new data.
    internal void SetData(int slot, string data)
    {
        int old = _dataLen[slot];
        SetDataCore(slot, data);
        if (_lrOn)
        {
            LrReplaceData(slot, 0, old, data.Length);
        }

        DataReplaced(slot);
    }

    private void SetDataCore(int slot, string data)
    {
        if (_kind[slot] is not ((byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction))
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "The node has no character data.");
        }

        CheckValue(data.Length);
        if (MoOn)
        {
            // DOM 4.10 "replace data" queues its record even when the data is unchanged.
            MoPrecheck();
            MoQueueCharacterData(slot);
        }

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
        _treeVersion++;
    }

    internal string DataOf(int slot) =>
        _dataLen[slot] < LongData ? new string(_pool, _dataOff[slot], _dataLen[slot]) : LongDataOf(slot);

    // From here a string is worth looking for before it is made. A host that reads the text of its style elements after each change keeps
    // what it read and compares: while it holds that string and the text is the same, it gets that string again. The strings are held
    // weakly, so the document keeps none alive.
    private const int LongData = 1024;
    private WeakReference<string>?[]? _longData;

    private string LongDataOf(int slot)
    {
        ReadOnlySpan<char> data = _pool.AsSpan(_dataOff[slot], _dataLen[slot]);
        WeakReference<string>?[] table = _longData ??= new WeakReference<string>?[1024];
        ref WeakReference<string>? entry = ref table[slot & (table.Length - 1)];
        // Entries are replaced, never changed: threads that read a document side by side may take an entry from each other.
        WeakReference<string>? held = entry;
        if (held is not null && held.TryGetTarget(out string? known) && data.SequenceEqual(known))
        {
            return known;
        }

        string made = data.ToString();
        entry = new WeakReference<string>(made);
        return made;
    }

    // For reading at once: the pool moves when the document changes.
    internal ReadOnlySpan<char> DataSpanOf(int slot) => _pool.AsSpan(_dataOff[slot], _dataLen[slot]);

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

        // Measured first and written into the string itself: a host may read the text of a large script or style often.
        int length = 0, texts = 0, only = -1;
        for (int n = _first[slot]; n >= 0; n = NextBelow(slot, n))
        {
            if (_kind[n] == (byte)NodeKind.Text)
            {
                length = checked(length + _dataLen[n]);
                texts++;
                only = n;
            }
        }

        if (texts <= 1)
        {
            return texts == 0 ? string.Empty : DataOf(only);
        }

        return string.Create(length, (Document: this, Slot: slot), static (to, at) =>
        {
            MutableDocument d = at.Document;
            for (int n = d._first[at.Slot]; n >= 0; n = d.NextBelow(at.Slot, n))
            {
                if (d._kind[n] == (byte)NodeKind.Text)
                {
                    d.DataSpanOf(n).CopyTo(to);
                    to = to[d._dataLen[n]..];
                }
            }
        });
    }

    // The node after this one in tree order among the descendants of the top node, or -1.
    private int NextBelow(int top, int n)
    {
        if (_kind[n] == (byte)NodeKind.Element && _first[n] >= 0)
        {
            return _first[n];
        }

        while (_next[n] < 0)
        {
            n = _parent[n];
            if (n == top)
            {
                return -1;
            }
        }

        return _next[n];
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

    internal void ReplaceData(int slot, int offset, int count, string data)
    {
        if (_kind[slot] is not ((byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction))
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "The node has no character data.");
        }

        string current = DataOf(slot);
        if (offset < 0 || (offset > current.Length && offset != int.MaxValue))
        {
            throw new DomException(DomExceptionKind.IndexSizeError, "The offset is past the end of the data.");
        }

        offset = Math.Min(offset, current.Length);
        count = Math.Min(Math.Max(count, 0), current.Length - offset);
        CheckValue(checked(current.Length - count + data.Length));
        SetDataCore(slot, string.Concat(current.AsSpan(0, offset), data, current.AsSpan(offset + count)));
        if (_lrOn)
        {
            LrReplaceData(slot, offset, count, data.Length);
        }

        DataReplaced(slot);
    }

    // The last step of DOM 4.10 "replace data", which runs also when the data stays the same.
    private void DataReplaced(int slot)
    {
        if (_parent[slot] >= 0 && Wanted(MutationSteps.ChildrenChanged))
        {
            FireChildrenChanged(_parent[slot]);
        }
    }

    // DOM 4.4 "normalize": a node's own data takes the data of the text nodes that follow it directly, which are then removed.
    internal void Normalize(int root)
    {
        if (_kind[root] is not ((byte)NodeKind.Element or (byte)NodeKind.DocumentFragment or (byte)NodeKind.Document))
        {
            return;
        }

        var texts = new List<int>();
        var stack = new Stack<int>();
        for (int c = _last[root]; c >= 0; c = _prev[c])
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            int n = stack.Pop();
            if (_kind[n] == (byte)NodeKind.Text && (_flags[n] & FCData) == 0)
            {
                texts.Add(n);
            }

            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }
        }

        foreach (int n in texts)
        {
            if (_parent[n] < 0)
            {
                continue;
            }

            if (_dataLen[n] == 0)
            {
                if (MoOn)
                {
                    MoPrecheck();
                }

                MoRemoveNode(n, false);
                continue;
            }

            var run = new List<int>();
            var sb = new System.Text.StringBuilder();
            for (int s = _next[n]; s >= 0 && _kind[s] == (byte)NodeKind.Text && (_flags[s] & FCData) == 0; s = _next[s])
            {
                run.Add(s);
                sb.Append(DataOf(s));
            }

            int mergedLength = _dataLen[n];
            int parent = _parent[n];
            ReplaceData(n, int.MaxValue, 0, sb.ToString());
            if (_hooks is not null)
            {
                // The children changed steps may have moved or removed some of these.
                if ((_flags[n] & FLive) == 0)
                {
                    continue;
                }

                run.RemoveAll(s => (_flags[s] & FLive) == 0 || _parent[s] != parent);
            }
            if (_lrOn)
            {
                // Points inside a following text node, or just before it in the parent, move into this node before those nodes go.
                foreach (int s in run)
                {
                    LrMerge(s, n, mergedLength);
                    mergedLength += _dataLen[s];
                }
            }

            foreach (int s in run)
            {
                if (MoOn)
                {
                    MoPrecheck();
                }

                MoRemoveNode(s, false);
            }
        }
    }

    // ---- attributes ----

    internal int FindAttr(int e, AttributeNamespace ns, int atom)
    {
        int st = _attrStart[e];
        for (int k = 0; k < _attrCount[e]; k++)
        {
            AttrRec r = AttrRecAt(st + k);
            if (r.Name == atom && r.Ns == ns)
            {
                return st + k;
            }
        }

        return -1;
    }

    // DOM "get an attribute by name": the first attribute whose qualified name is the argument (folded to ASCII lower case for an element in the
    // HTML namespace of an HTML document); -1 when absent. An attribute in no namespace has its local name as qualified name.
    internal int FindAttrByName(int e, string name)
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            return -1;
        }

        bool fold = _ns[e] == (byte)ElementNamespace.Html && !_xml;
        int st = _attrStart[e];
        int count = _attrCount[e];
        if (count == 0)
        {
            return -1;
        }

        string want = fold ? AsciiLower(name) : name;
        // Names are interned, so an attribute in no namespace, whose qualified name is its local name, is found by its atom.
        int atom = _names.Find(want);
        for (int row = st; row < st + count; row++)
        {
            if ((_aFlags[row] & (AF.Ext | AF.NsMask)) == 0 ? _aName[row] == atom && atom >= 0 : string.Equals(QualifiedAttrName(AttrRecAt(row)), want, StringComparison.Ordinal))
            {
                return row;
            }
        }

        return -1;
    }

    private void AddAttrCore(int e, AttributeNamespace ns, int atom, ReadOnlySpan<char> value, int uriIdx = 0, int prefixPlus1 = 0)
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
            if (_attrDead > _attrLive + AttrSlack)
            {
                CompactAttrs();
            }

            int newCap = Math.Min(Math.Max(4, _attrCap[e] * 2), _opt.MaxAttributesPerElement);
            EnsureAttrs(newCap);
            CopyAttrRows(_attrStart[e], _attrLen, _attrCount[e]);
            _attrDead += _attrCap[e];
            _attrStart[e] = _attrLen;
            _attrCap[e] = newCap;
            _attrLen += newCap;
        }

        SetAttrRow(_attrStart[e] + _attrCount[e], atom, ns, off, value.Length, uriIdx, prefixPlus1);
        _attrCount[e]++;
        _attrLive++;
        if (_search is not null)
        {
            SearchAttributeWritten(e, atom, ns, value);
        }
    }

    // checkName is false for the attributes of a parser's token: "create an element for a token" appends them without setAttribute's name check.
    internal void SetAttrValue(int e, AttributeNamespace ns, string name, string value, bool checkName = true) =>
        SetAttrValueFor<FormHook>(e, ns, name, value, checkName);

    // The attributes of an element the parser has just created. Nothing can be in its radio group or have form state yet, so the checkedness hook that
    // SetAttrValue runs for `checked` and `selected` would do nothing here, and leaving it out keeps the form-state code out of a program that only
    // parses (the hook is a type argument rather than a flag so that this path has no reference to it at all).
    internal void SetParserAttrValue(int e, AttributeNamespace ns, string name, string value) =>
        SetAttrValueFor<NoFormHook>(e, ns, name, value, checkName: false);

    private void SetAttrValueFor<THook>(int e, AttributeNamespace ns, string name, string value, bool checkName)
        where THook : struct, IAttrHook
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element has attributes.");
        }

        if (checkName)
        {
            CheckName(name);
        }

        string n = _ns[e] == (byte)ElementNamespace.Html && !_xml && ns == AttributeNamespace.None ? AsciiLower(name) : name;
        CheckValue(value.Length);
        // DOM "set an attribute value" finds the attribute by qualified name, so setAttribute("xlink:href") changes the XLink attribute.
        int i = ns == AttributeNamespace.None ? FindAttrByName(e, n) : FindAttr(e, ns, InternName(n));
        if (i >= 0)
        {
            SetAttrValueCore<THook>(e, i, AttrNs(i), _aName[i], value, 0, 0, 0);
        }
        else
        {
            SetAttrValueCore<THook>(e, -1, ns, InternName(n), value, 0, 0, 0);
        }
    }

    // Changes the attribute at row i of element e (absolute index into the rows), or adds one when i is -1. attachExt, when not zero, is an
    // attribute-extension entry that becomes the row's identity (setAttributeNode); the row it replaces is detached with its old value.
    private void SetAttrValueCore(int e, int i, AttributeNamespace ns, int atom, string value, int uriIdx, int prefixPlus1, int attachExt) =>
        SetAttrValueCore<FormHook>(e, i, ns, atom, value, uriIdx, prefixPlus1, attachExt);

    private interface IAttrHook
    {
        static abstract void Changed(MutableDocument d, int e, int atom);
    }

    private readonly struct FormHook : IAttrHook
    {
        public static void Changed(MutableDocument d, int e, int atom) => d.FormAttributeChanged(e, atom, true);
    }

    private readonly struct NoFormHook : IAttrHook
    {
        public static void Changed(MutableDocument d, int e, int atom)
        {
        }
    }

    private void SetAttrValueCore<THook>(int e, int i, AttributeNamespace ns, int atom, string value, int uriIdx, int prefixPlus1, int attachExt)
        where THook : struct, IAttrHook
    {
        string n = _names.NameOf(atom);
        bool idIndexed = _idIndexes is not null && ns == AttributeNamespace.None && atom == N.Id;
        string? oldIdForIndex = idIndexed && i >= 0 ? IdOf(e) : null;
        string? previous = _rootCount > 0 && ns == AttributeNamespace.None && (atom == _atomSlotAttr || atom == _atomNameAttr) && i >= 0
            ? new string(_pool, _aOff[i], _aLen[i])
            : null;
        bool hooked = Wanted(MutationSteps.AttributeChange);
        // Hooks that ask for the attribute change steps always get the old value; a mutation record makes it from the pool only for an observer that asked.
        string? oldValue = null;
        if (i >= 0 && hooked)
        {
            oldValue = new string(_pool, _aOff[i], _aLen[i]);
        }

        string? nsUri = ns == AttributeNamespace.None ? null : AttrUriOfRow(i >= 0 ? AttrRecAt(i) : new AttrRec { Ns = ns }, uriIdx);
        if (MoOn && (i >= 0 || (_attrCount[e] < _opt.MaxAttributesPerElement && _attrLive < _opt.MaxTotalAttributes)))
        {
            // DOM 4.9 "change"/"append an attribute" queue the record before the value changes, and also when it stays the same.
            MoPrecheck();
            MoQueueAttribute(e, ns, n, oldValue, nsUri, i >= 0 ? _aOff[i] : -1, i >= 0 ? _aLen[i] : 0);
        }

        if (i >= 0)
        {
            if (attachExt == 0 && _pool.AsSpan(_aOff[i], _aLen[i]).SequenceEqual(value))
            {
                // The same value still counts as a change for the version counters and the attribute change steps (DOM 4.9 "change").
                BumpAttribute(atom);
                if (hooked)
                {
                    FireAttribute(e, n, ns, oldValue, value, nsUri);
                }

                return;
            }

            AttrRec replacedRow = AttrRecAt(i);
            string? replacedValue = attachExt != 0 && replacedRow.Ext != 0 ? new string(_pool, replacedRow.Off, replacedRow.Len) : null;
            TouchAttrs(e);
            int off = PoolAdd(value);
            PoolKill(_aLen[i]);
            _aOff[i] = off;
            _aLen[i] = value.Length;
            if (_search is not null)
            {
                SearchAttributeWritten(e, atom, ns, value);
            }

            if (attachExt != 0)
            {
                // The new attribute node takes the row; the node it replaces keeps its old value outside the element.
                if (replacedRow.Ext != 0)
                {
                    ExtDetach(replacedRow.Ext, replacedRow, replacedValue!);
                }

                // The attribute that replaces it may be in the same namespace under another prefix, which only the row's columns hold.
                SetAttrRowNamespace(i, ns, _aext[attachExt].Uri, _aext[attachExt].Prefix);
                _aExt![i] = attachExt;
                _aext[attachExt].Owner = e;
                SetDetachedValue(ref _aext[attachExt], null);
            }
        }
        else
        {
            TouchAttrs(e);
            AddAttrCore(e, ns, atom, value, uriIdx, prefixPlus1);
            if (attachExt != 0)
            {
                int row = _attrStart[e] + _attrCount[e] - 1;
                if (_aExt is not null && _aExt[row] != 0)
                {
                    FreeExt(_aExt[row]);
                }

                EnsureAttrExtColumns();
                _aExt![row] = attachExt;
                _aext[attachExt].Owner = e;
                SetDetachedValue(ref _aext[attachExt], null);
            }
        }

        if (idIndexed)
        {
            IdChanging(e, oldIdForIndex, value.Length == 0 ? null : value);
        }

        _dirty = true;
        BumpAttribute(atom);
        if (_scEver)
        {
            ScAttributeChanged(e, atom);
        }

        if (_rootCount > 0 && ns == AttributeNamespace.None && (atom == _atomSlotAttr || atom == _atomNameAttr))
        {
            OnAttributeChanged(e, atom, previous, value);
        }

        if (ns == AttributeNamespace.None && (atom == _atomChecked || atom == N.Selected))
        {
            THook.Changed(this, e, atom);
        }

        if (hooked)
        {
            FireAttribute(e, n, ns, oldValue, value, nsUri);
        }
    }

    // Sets the namespace flag and the URI and prefix columns of an existing row.
    private void SetAttrRowNamespace(int row, AttributeNamespace ns, int uriIdx, int prefixPlus1)
    {
        _aFlags[row] = (byte)((_aFlags[row] & ~(AF.NsMask | AF.Ext)) | (ns == AttributeNamespace.Other ? AF.Ext : (byte)ns << AF.NsShift));
        if (ns == AttributeNamespace.Other)
        {
            EnsureAttrExtColumns();
            _aUri![row] = uriIdx;
            _aPfx![row] = prefixPlus1;
        }
        else if (_aUri is not null)
        {
            _aUri[row] = 0;
            _aPfx![row] = 0;
        }
    }

    internal bool RemoveAttrByName(int e, string name)
    {
        int i = FindAttrByName(e, name);
        return i >= 0 && RemoveAttrRow(e, i);
    }

    // DOM "remove an attribute": the row leaves the element; an Attr handle given out for it stays valid, detached, with the value it had.
    internal bool RemoveAttrRow(int e, int i)
    {
        AttrRec row = AttrRecAt(i);
        string? nsUri = row.Ns == AttributeNamespace.None ? null : AttrUriOfRow(row, 0);
        if (MoOn)
        {
            MoPrecheck();
            MoQueueAttribute(e, row.Ns, _names.NameOf(row.Name), null, nsUri, row.Off, row.Len);
        }

        TouchAttrs(e);
        int idx = i - _attrStart[e];
        int removedAtom = row.Name;
        AttributeNamespace removedNs = row.Ns;
        string? removedValue = Wanted(MutationSteps.AttributeChange) || _rootCount > 0 || row.Ext != 0 ? new string(_pool, row.Off, row.Len) : null;
        if (_idIndexes is not null && removedAtom == N.Id && removedNs == AttributeNamespace.None)
        {
            IdChanging(e, IdOf(e), null);
        }

        if (row.Ext != 0)
        {
            ExtDetach(row.Ext, row, removedValue!);
        }

        PoolKill(row.Len);
        int count = _attrCount[e];
        CopyAttrRows(i + 1, i, count - idx - 1);
        _attrCount[e] = count - 1;
        _attrLive--;
        _attrDead++;
        _dirty = true;
        BumpAttribute(removedAtom);
        if (_scEver)
        {
            ScAttributeChanged(e, removedAtom);
        }

        if (_rootCount > 0 && (removedAtom == _atomSlotAttr || removedAtom == _atomNameAttr))
        {
            OnAttributeChanged(e, removedAtom, removedValue, null);
        }

        if (removedNs == AttributeNamespace.None && (removedAtom == _atomChecked || removedAtom == N.Selected))
        {
            FormAttributeChanged(e, removedAtom, false);
        }

        if (_hooks is not null)
        {
            FireAttribute(e, _names.NameOf(removedAtom), removedNs, removedValue, null, nsUri);
        }

        return true;
    }

    internal string? AttrValue(int e, string name)
    {
        int i = FindAttrByName(e, name);
        return i < 0 ? null : SharedString(_pool.AsSpan(_aOff[i], _aLen[i]));
    }

    // A host reads the same attributes over and over, class and id above all, and elements share values. A short one is taken from
    // the last string made for its text, where there is one. The text is compared each time, so an edit needs no care; the table has
    // a fixed size, and the newest value takes a slot over.
    private const int LongestSharedValue = 512;
    private string?[]? _sharedValues;

    private string SharedString(ReadOnlySpan<char> value)
    {
        if (value.Length is 0 or > LongestSharedValue)
        {
            return value.ToString();
        }

        string?[] table = _sharedValues ??= new string?[2048];
        ref string? slot = ref table[string.GetHashCode(value) & (table.Length - 1)];
        // Read once: threads that read a document side by side may take a slot from each other.
        string? shared = slot;
        if (shared is null || !value.SequenceEqual(shared))
        {
            slot = shared = value.ToString();
        }

        return shared;
    }

    // ---- class list (DOM DOMTokenList over the class attribute) ----

    internal static List<string> ClassTokens(string? value)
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

    internal static void CheckToken(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (token.Length == 0)
        {
            throw new DomException(DomExceptionKind.SyntaxError, "A class token must not be empty.");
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
            if (mode != 2 && MoOn && (current is not null || tokens.Count > 0))
            {
                // DOMTokenList add and remove run the update steps even when the token set is unchanged, which sets the attribute again.
                // Here the value is left as it is, and only the record the update would queue is queued.
                MoPrecheck();
                MoQueueAttribute(e, AttributeNamespace.None, "class", current);
            }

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

    private readonly Stack<int> _relStack = new();
    private readonly List<int> _relOrder = [];

    // What is kept per slot or per node key and not dropped by the removal steps: it goes now, not when the slot is used again.
    private void ForgetKeptState(int s, ulong key)
    {
        if (_idIndexes is { Count: > 0 })
        {
            _idIndexes.Remove(s);
        }

        if (_scriptPositions is { Count: > 0 })
        {
            _scriptPositions.Remove(s);
        }

        if (_kind[s] == (byte)NodeKind.DocumentType)
        {
            _doctypeIds?.Remove(s);
        }

        if (_refTargets is { Count: > 0 })
        {
            _refTargets.Remove(s);
        }

        if (_adoptedSpecs is { Count: > 0 })
        {
            _adoptedSpecs.Remove(s);
        }

        if (_tokenOf is { Count: > 0 })
        {
            _tokenOf.Remove(s);
        }

        if (_scCache is { Count: > 0 })
        {
            _scCache.Remove(key);
        }

        if (_scPending is { Count: > 0 })
        {
            _scPending.Remove(s);
        }

        if (_scListed is { Count: > 0 })
        {
            _scListed.Remove(s);
        }
    }

    /// <summary>
    /// Frees a detached subtree: its slots become reusable after the next commit and every handle into it becomes stale. Only the root of a
    /// subtree that is not attached can be released. What the document keeps for the released nodes is dropped at once: event listeners and
    /// handlers, activation behaviors, adopted style sheets and sheets set on style and link elements (also for earlier versions, so
    /// <see cref="CreateStyleSourceOptions"/> for an old snapshot that held such a node no longer names them), and form state. While an
    /// event is being dispatched on this document, listeners and activation behaviors are dropped when the dispatch ends, so it still
    /// calls every listener on the path it built.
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

        // The work lists are kept between calls (nothing in here calls out to user code), so releasing a node allocates nothing in the common case.
        Stack<int> stack = _relStack;
        List<int> order = _relOrder;
        stack.Clear();
        order.Clear();
        stack.Push(root);
        List<ulong>? sheetHolders = null;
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

                if (_aextLive > 0)
                {
                    ReleaseElementAttrs(s);
                }

                for (int k = 0; k < _attrCount[s]; k++)
                {
                    PoolKill(_aLen[_attrStart[s] + k]);
                }

                _attrLive -= _attrCount[s];
                _attrDead += _attrCap[s];
            }
            else if (_kind[s] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
            {
                PoolKill(_dataLen[s]);
            }

            if (HasShadowSlotState)
            {
                ForgetShadowSlot(s);
            }

            MoForgetSlot(s);
            CeForget(s);
            ForgetFormSlot(s);

            ulong key = Pack(s, _gen[s]);
            _events?.Release(key);
            if (_sheetKeys is not null && _sheetKeys.Remove(key))
            {
                (sheetHolders ??= []).Add(key);
            }

            ForgetKeptState(s, key);

            _gen[s]++;
            _flags[s] = 0;
            _live--;
            _pendingFree.Add(s);
        }

        if (sheetHolders is not null)
        {
            _forgetSheets!(sheetHolders);
        }

        // Collections rooted in or holding the released subtree must notice it is gone.
        _structVersion++;
        _liveEpoch++;
        if (_lrOn)
        {
            LrRelease(order);
        }

        // Remember which released nodes had a sheet-relevant node in their subtree, so a commit can still classify the removal after the
        // slots are gone. Children come after their parent in the pre-order list, so one reverse pass propagates upward (cost: the subtree).
        Dictionary<int, bool>? has = null;
        for (int i = order.Count - 1; i >= 0; i--)
        {
            int s = order[i];
            bool h = has is not null && has.TryGetValue(s, out bool v) && v;
            if (!h && IsSheetSlot(s))
            {
                h = true;
            }

            if (h)
            {
                _releasedWithSheet.Add(Pack(s, _gen[s] - 1));
                if (_parent[s] >= 0)
                {
                    (has ??= [])[_parent[s]] = true;
                }

                if (_owner[s] >= 0)
                {
                    (has ??= [])[_owner[s]] = true;
                }
            }
        }
    }
}
