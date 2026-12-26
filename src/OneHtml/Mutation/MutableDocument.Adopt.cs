using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// Moving and copying nodes between documents (DOM 4.5 adopt and clone, 4.9 importNode).
//
// Every document has its own arena, so a node cannot change documents in place. Adopting copies the subtree into the target's arena as a detached
// subtree and frees the original; the copy gets the new handle, and the hooks (NodeAdopted, AdoptingSteps) say which new handle replaced which old one.
public sealed partial class MutableDocument
{
    private MutableDocument? _templateOwner;

    /// <summary>
    /// The document template contents belong to (HTML 4.12.3, "appropriate template contents owner document"): an inert HTML document made on first use, with
    /// no browsing context and no custom element registry. The nodes of a <c>template</c>'s content stay in the arena of the template's own document, so
    /// handles into them still have that document; this property is what a script's <c>content.ownerDocument</c> reports, and nodes made with it
    /// and inserted into a template's content are adopted into the content's arena like those of any other document.
    /// </summary>
    public MutableDocument TemplateContentsOwnerDocument
    {
        get
        {
            if (_templateOwner is null)
            {
                MutableDocument d = CreateHtmlDocument(null, _opt);
                d._templateOwner = d;
                _templateOwner = d;
            }

            return _templateOwner;
        }
    }

    /// <summary>
    /// The document the node belongs to in the DOM's sense (<c>ownerDocument</c>): <see cref="TemplateContentsOwnerDocument"/> for a node inside a template's
    /// content, otherwise the node's own document.
    /// </summary>
    /// <param name="node">A node of this document.</param>
    /// <exception cref="DomException">The node belongs to another document or was released.</exception>
    public MutableDocument NodeDocumentOf(MutableNode node)
    {
        int s = Check(node);
        int root = TreeRootOf(s);
        return _kind[root] == (byte)NodeKind.DocumentFragment && _owner[root] >= 0 ? TemplateContentsOwnerDocument : this;
    }

    // ---- the copying primitive ----

    private int TransferShallow(MutableDocument src, int s, List<(int Old, int New)>? attrPairs)
    {
        int d;
        switch ((NodeKind)src._kind[s])
        {
            case NodeKind.Element:
            {
                var en = (ElementNamespace)src._ns[s];
                d = CreateElementAtom(en, InternName(src._names.NameOf(src._name[s]).AsSpan()));
                try
                {
                    _flags[d] |= (byte)(src._flags[s] & FIntegration);
                    if (en == ElementNamespace.Other || src.ElementPrefixOf(s) is not null)
                    {
                        SetElementNamespace(d, src.ElementUriOf(s), src.ElementPrefixOf(s));
                    }

                    for (int k = 0; k < src._attrCount[s]; k++)
                    {
                        int row = src._attrStart[s] + k;
                        AttrRec r = src.AttrRecAt(row);
                        string? uri = src.AttrUriOfRow(r, 0);
                        string? prefix = src.AttrPrefixOfRow(r);
                        int local = InternName(src._names.NameOf(r.Name).AsSpan());
                        if (r.Ns == AttributeNamespace.Other)
                        {
                            AddAttrCore(d, r.Ns, local, src._pool.AsSpan(r.Off, r.Len), UriIndex(uri), prefix is null ? 0 : InternName(prefix.AsSpan()) + 1);
                        }
                        else
                        {
                            AddAttrCore(d, r.Ns, local, src._pool.AsSpan(r.Off, r.Len));
                        }

                        if (attrPairs is not null && r.Ext != 0 && src._aext[r.Ext].Exposed)
                        {
                            // The attribute node somebody holds keeps its identity: the copy's row gets an exposed entry, and the old entry dies.
                            int nr = _attrStart[d] + _attrCount[d] - 1;
                            int ne = EnsureRowExt(d, nr);
                            attrPairs.Add((r.Ext, ne));
                        }
                    }
                }
                catch
                {
                    ReleaseSlotNow(d);
                    throw;
                }

                return d;
            }

            case NodeKind.Text:
            case NodeKind.Comment:
            case NodeKind.ProcessingInstruction:
                d = NewSlot((NodeKind)src._kind[s], ElementNamespace.Html, src._kind[s] == (byte)NodeKind.ProcessingInstruction ? InternName(src._names.NameOf(src._name[s]).AsSpan()) : 0);
                try
                {
                    CheckValue(src._dataLen[s]);
                    _dataOff[d] = PoolAdd(src._pool.AsSpan(src._dataOff[s], src._dataLen[s]));
                }
                catch
                {
                    ReleaseSlotNow(d);
                    throw;
                }

                _dataLen[d] = src._dataLen[s];
                _flags[d] |= (ushort)(src._flags[s] & FCData);
                return d;
            case NodeKind.DocumentType:
                d = NewSlot(NodeKind.DocumentType, ElementNamespace.Html, InternName(src._names.NameOf(src._name[s]).AsSpan()));
                (_doctypeIds ??= [])[d] = src.DoctypeIdsOf(s);
                return d;
            default:
                return NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
        }
    }

    // Copies the subtree rooted at s of src into this document as a detached subtree. With children false only the node itself is copied. clonableOnly limits
    // shadow roots to the clonable ones (importNode); adoption keeps every root. pairs lists (old slot, new slot) in shadow-including tree order.
    // Nothing in src changes. On failure the partial copy is freed.
    private int TransferSubtree(MutableDocument src, int s, bool children, bool clonableOnly, List<(int Old, int New)>? pairs, List<(int Old, int New)>? attrPairs)
    {
        int root = TransferShallow(src, s, attrPairs);
        try
        {
            var stack = new Stack<(int Src, int Dst, bool Children)>();
            var kids = new List<(int Src, int Dst)>();
            stack.Push((s, root, children));
            while (stack.Count > 0)
            {
                (int sn, int dn, bool withChildren) = stack.Pop();
                pairs?.Add((sn, dn));

                // Adoption moves the node, so a mark on it goes along: dropping it would apply a refused attribute before the host has looked again.
                // A copy (importNode, a cloned document) starts without it.
                if (!clonableOnly)
                {
                    _flags[dn] |= (ushort)(src._flags[sn] & F.StyleAttributeIgnored);
                }
                if (src._kind[sn] == (byte)NodeKind.Element && src.AuxOf(sn) >= 0 && AuxOf(dn) >= 0)
                {
                    stack.Push((src._aux[sn], _aux[dn], withChildren));
                }

                int sr = src.RootOfHost(sn);
                if (sr >= 0 && RootOfHost(dn) < 0 && (!clonableOnly || (src._dataOff[sr] & ShadowBits.Clonable) != 0))
                {
                    int rd = NewSlot(NodeKind.ShadowRoot, ElementNamespace.Html, 0);
                    _dataOff[rd] = src._dataOff[sr];
                    SetRefTarget(rd, src.RefTargetOf(sr));
                    SetAdoptedSpecs(rd, src.AdoptedSpecsOf(sr));
                    _owner[rd] = dn;
                    _aux[dn] = rd;
                    _rootCount++;
                    stack.Push((sr, rd, true));
                }

                if (!withChildren)
                {
                    continue;
                }

                // The children are made in order and pushed in reverse, so that they are handled in tree order after the shadow root (which was pushed last, so it is handled first).
                kids.Clear();
                for (int c = src._first[sn]; c >= 0; c = src._next[c])
                {
                    int cd = TransferShallow(src, c, attrPairs);
                    AppendRaw(dn, cd);
                    kids.Add((c, cd));
                }

                for (int i = kids.Count - 1; i >= 0; i--)
                {
                    stack.Push((kids[i].Src, kids[i].Dst, true));
                }
            }
        }
        catch
        {
            Release(Make(root));
            throw;
        }

        RecomputeHeights(root);
        return root;
    }

    // The subtree was built top-down, so the heights its parents got while it grew are too small; the depth check relies on them being upper bounds.
    private void RecomputeHeights(int root)
    {
        if (_first[root] < 0 && _aux[root] < 0)
        {
            _height[root] = 0;
            return;
        }

        // Nothing is called out to here, so the lists of the subtree walks serve.
        int start = _walk.Count;
        Stack<int> stack = _subtreeStack;
        stack.Clear();
        stack.Push(root);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            _walk.Add(n);
            _height[n] = 0;
            for (int c = _first[n]; c >= 0; c = _next[c])
            {
                stack.Push(c);
            }

            // A template's content and a shadow root are trees of their own.
            if (_kind[n] == (byte)NodeKind.Element && _aux[n] >= 0)
            {
                stack.Push(_aux[n]);
            }
        }

        for (int i = _walk.Count - 1; i > start; i--)
        {
            int n = _walk[i];
            int p = _parent[n];
            if (p >= 0 && _height[p] < _height[n] + 1)
            {
                _height[p] = _height[n] + 1;
            }
        }

        CutBack(_walk, start);
    }

    // ---- adopt (DOM 4.5) ----

    // The steps after the copy exists: the old nodes are freed, the old attribute nodes die, and the hooks and custom element reactions run.
    private void FinishAdoption(MutableDocument src, int srcRoot, List<(int Old, int New)> pairs, List<(int Old, int New)> attrPairs)
    {
        TakeScriptPositions(src, pairs);
        // Keep the handles of the old nodes (their keys are what a runtime has stored) before the slots are freed.
        var oldHandles = new MutableNode[pairs.Count];
        for (int i = 0; i < pairs.Count; i++)
        {
            oldHandles[i] = src.Make(pairs[i].Old);
        }

        var oldAttrs = new MutableAttrNode[attrPairs.Count];
        for (int i = 0; i < attrPairs.Count; i++)
        {
            oldAttrs[i] = src.MakeAttr(attrPairs[i].Old);
        }

        // Custom element state travels with the element.
        for (int i = 0; i < pairs.Count; i++)
        {
            CeData? sd = src.CeGet(pairs[i].Old);
            if (src._kind[pairs[i].Old] is (byte)NodeKind.Element or (byte)NodeKind.ShadowRoot)
            {
                // DOM 4.5 "adopt": a scoped registry and a null registry that is kept null go with the node; a global registry becomes the new
                // document's effective global registry; another null registry follows the node's new parent.
                RegSel keep = ImportedSel(src, pairs[i].Old, pairs[i].New, out bool keepNull, default, adopt: true);
                CeSetSel(pairs[i].New, keep);
                if (keepNull)
                {
                    CeEnsure(pairs[i].New).KeepNull = true;
                }
            }

            if (sd is not null && src._kind[pairs[i].Old] == (byte)NodeKind.Element)
            {
                // Reactions need a registry to be queued on and processed by, so a document that takes in a custom element gets one.
                _ = CustomElements;
                CeData nd = CeEnsure(pairs[i].New);
                nd.State = sd.State;
                nd.Def = sd.Def;
                nd.IsValue = sd.IsValue;
            }
        }

        TransferManual(src, pairs);
        TransferFormState(src, pairs);
        TransferListeners(src, pairs);
        for (int i = 0; i < attrPairs.Count; i++)
        {
            src.KillAttrEntry(attrPairs[i].Old);
        }

        TellParsersOfAdoption(src, pairs);
        src.Release(src.Make(srcRoot));
        for (int i = 0; i < pairs.Count; i++)
        {
            int n = pairs[i].New;
            if (_kind[n] == (byte)NodeKind.Element && CeState(n) == CustomElementState.Custom)
            {
                CeEnqueueCallback(n, CeKind.Adopted, null, from: src);
            }

            HookReg[]? regs = _hooks;
            if (regs is null)
            {
                continue;
            }

            foreach (HookReg r in regs)
            {
                if (HookMatches(r, n, MutationSteps.Adopting))
                {
                    r.Hooks.NodeAdopted(oldHandles[i], Make(n));
                    r.Hooks.AdoptingSteps(Make(n), src);
                }
            }
        }

        for (int i = 0; i < attrPairs.Count; i++)
        {
            NotifyAttrAdopted(oldAttrs[i], MakeAttr(attrPairs[i].New), src);
        }
    }

    // Frees the entry of an attribute node that moved to another document, and unlinks it from its row so the element's release does not touch it.
    private void KillAttrEntry(int idx)
    {
        int row = AttrRowOf(idx);
        if (row >= 0 && _aExt is not null)
        {
            _aExt[row] = 0;
        }

        FreeExt(idx);
    }

    // DOM adopt step 2: the node leaves its parent. The reactions that causes (disconnectedCallback) run before the node is freed, with the handle it has.
    private void RemoveFromParentRunningReactions(int s)
    {
        if (_parent[s] < 0)
        {
            return;
        }

        bool own = CeBegin(false);
        try
        {
            RemoveNode(_parent[s], s);
        }
        finally
        {
            CeEnd(own);
        }
    }

    private void CheckAdoptable(MutableNode node)
    {
        int s = Check(node);
        switch ((NodeKind)_kind[s])
        {
            case NodeKind.Document:
                throw new DomException(DomExceptionKind.NotSupportedError, "A document cannot be adopted.");
            case NodeKind.ShadowRoot:
                throw new DomException(DomExceptionKind.HierarchyRequestError, "A shadow root cannot be adopted.");
            default:
                break;
        }
    }

    /// <summary>
    /// DOM <c>adoptNode</c>: takes <paramref name="node"/> out of its parent and makes it a detached node of this document. A node of another document
    /// is copied into this one (with its subtree, shadow roots, attributes, attribute nodes and custom element state) and the original is released, so
    /// the result is a <b>new handle</b>; the hooks' <see cref="MutationHooks.NodeAdopted"/> tells a runtime which old handle it replaces. Custom elements
    /// get their <c>adoptedCallback</c>. Observers registered on the old nodes and event listeners are not carried over.
    /// </summary>
    /// <param name="node">A node of this document or of another <see cref="MutableDocument"/>.</param>
    /// <returns>The adopted node: <paramref name="node"/> itself when it already belonged to this document.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> for a document; <see cref="DomExceptionKind.HierarchyRequestError"/> for a shadow root; <see cref="DomExceptionKind.StaleNode"/>; <see cref="DomExceptionKind.LimitExceeded"/>. Nothing changes when one is thrown.</exception>
    public MutableNode AdoptNode(MutableNode node)
    {
        if (node.IsNull)
        {
            throw new ArgumentException("The node is the null node.", nameof(node));
        }

        MutableDocument src = node.Document!;
        src.CheckAdoptable(node);
        bool own = CeBegin(false);
        try
        {
            int s = node.Slot;
            if (ReferenceEquals(src, this))
            {
                if (_parent[s] >= 0)
                {
                    RemoveNode(_parent[s], s);
                }

                // A node of a template's content, or one taken out of it, moves to this document now (DOM 4.5 "adopt").
                if (_ceData is not null && (_flags[s] & FLive) != 0 && CeGet(s) is { TemplateDocument: true })
                {
                    CeAdoptRegistries(s);
                    LeaveTemplateDocument(s);
                }

                return node;
            }

            var pairs = new List<(int Old, int New)>();
            var attrPairs = new List<(int Old, int New)>();
            int copy = TransferSubtree(src, s, true, false, pairs, attrPairs);
            try
            {
                src.RemoveFromParentRunningReactions(s);
            }
            catch
            {
                Release(Make(copy));
                throw;
            }

            FinishAdoption(src, s, pairs, attrPairs);
            return Make(copy);
        }
        finally
        {
            CeEnd(own);
        }
    }

    // Stages a node of another document for insertion: a detached copy in this document. Returns the slot to insert, and the commit that finishes the adoption.
    // The commit runs after the caller has validated the insertion and before it inserts, so a refused insertion leaves the source untouched.
    internal int StageForeign(MutableNode child, out Action commit)
    {
        MutableDocument src = child.Document!;
        int s = src.Check(child);
        if (src._kind[s] == (byte)NodeKind.Document)
        {
            throw new DomException(DomExceptionKind.HierarchyRequestError, "A document cannot be inserted.");
        }

        if (src._kind[s] is (byte)NodeKind.DocumentFragment or (byte)NodeKind.ShadowRoot)
        {
            // A fragment's children are adopted one by one and the fragment stays behind, empty.
            int frag = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
            var pairs = new List<(int Old, int New)>();
            var attrPairs = new List<(int Old, int New)>();
            var roots = new List<(int Old, int New)>();
            try
            {
                for (int c = src._first[s]; c >= 0; c = src._next[c])
                {
                    int cd = TransferSubtree(src, c, true, false, pairs, attrPairs);
                    AppendRaw(frag, cd);
                    roots.Add((c, cd));
                }
            }
            catch
            {
                Release(Make(frag));
                throw;
            }

            commit = () =>
            {
                foreach ((int old, _) in roots)
                {
                    // Taken out of the fragment with the usual records, then freed.
                    src.RemoveFromParentRunningReactions(old);
                }

                FinishAdoptionOfRoots(src, roots, pairs, attrPairs);
            };
            return frag;
        }

        var p = new List<(int Old, int New)>();
        var ap = new List<(int Old, int New)>();
        int copy = TransferSubtree(src, s, true, false, p, ap);
        commit = () =>
        {
            src.RemoveFromParentRunningReactions(s);
            FinishAdoption(src, s, p, ap);
        };
        return copy;
    }

    private void FinishAdoptionOfRoots(MutableDocument src, List<(int Old, int New)> roots, List<(int Old, int New)> pairs, List<(int Old, int New)> attrPairs)
    {
        TakeScriptPositions(src, pairs);
        // One adoption for all roots: hooks see the nodes in tree order, then every old subtree is freed.
        var oldHandles = new MutableNode[pairs.Count];
        for (int i = 0; i < pairs.Count; i++)
        {
            oldHandles[i] = src.Make(pairs[i].Old);
        }

        var oldAttrs = new MutableAttrNode[attrPairs.Count];
        for (int i = 0; i < attrPairs.Count; i++)
        {
            oldAttrs[i] = src.MakeAttr(attrPairs[i].Old);
        }

        for (int i = 0; i < pairs.Count; i++)
        {
            CeData? sd = src.CeGet(pairs[i].Old);
            if (src._kind[pairs[i].Old] is (byte)NodeKind.Element or (byte)NodeKind.ShadowRoot)
            {
                // DOM 4.5 "adopt": a scoped registry and a null registry that is kept null go with the node; a global registry becomes the new
                // document's effective global registry; another null registry follows the node's new parent.
                RegSel keep = ImportedSel(src, pairs[i].Old, pairs[i].New, out bool keepNull, default, adopt: true);
                CeSetSel(pairs[i].New, keep);
                if (keepNull)
                {
                    CeEnsure(pairs[i].New).KeepNull = true;
                }
            }

            if (sd is not null && src._kind[pairs[i].Old] == (byte)NodeKind.Element)
            {
                _ = CustomElements;
                CeData nd = CeEnsure(pairs[i].New);
                nd.State = sd.State;
                nd.Def = sd.Def;
                nd.IsValue = sd.IsValue;
            }
        }

        TransferManual(src, pairs);
        TransferFormState(src, pairs);
        TransferListeners(src, pairs);
        for (int i = 0; i < attrPairs.Count; i++)
        {
            src.KillAttrEntry(attrPairs[i].Old);
        }

        TellParsersOfAdoption(src, pairs);
        foreach ((int old, _) in roots)
        {
            if (src._parent[old] < 0)
            {
                src.Release(src.Make(old));
            }
        }

        for (int i = 0; i < pairs.Count; i++)
        {
            int n = pairs[i].New;
            if (_kind[n] == (byte)NodeKind.Element && CeState(n) == CustomElementState.Custom)
            {
                CeEnqueueCallback(n, CeKind.Adopted, null, from: src);
            }

            HookReg[]? regs = _hooks;
            if (regs is null)
            {
                continue;
            }

            foreach (HookReg r in regs)
            {
                if (HookMatches(r, n, MutationSteps.Adopting))
                {
                    r.Hooks.NodeAdopted(oldHandles[i], Make(n));
                    r.Hooks.AdoptingSteps(Make(n), src);
                }
            }
        }

        for (int i = 0; i < attrPairs.Count; i++)
        {
            NotifyAttrAdopted(oldAttrs[i], MakeAttr(attrPairs[i].New), src);
        }
    }

    // The slot for a node named as the child of an insertion: its own slot, or a staged copy of a node of another document.
    internal int ChildForInsert(MutableNode child, int parent, int reference, int replacing, out Action? commit)
    {
        if (child.IsNull || ReferenceEquals(child.Document, this))
        {
            commit = null;
            return Check(child);
        }

        int staged = StageForeign(child, out Action c);
        try
        {
            // DOM 4.2.3 "ensure pre-insertion validity" comes before the adoption, so a refused insertion leaves the node where it was.
            CheckParentAndAncestor(parent, staged);
            if (reference >= 0 && _parent[reference] != parent)
            {
                throw new DomException(DomExceptionKind.NotFound, "The reference child is not a child of the parent.");
            }

            ValidatePreInsert(parent, staged, reference, replacing);
        }
        catch
        {
            Release(Make(staged));
            throw;
        }

        commit = c;
        return staged;
    }

    // What an insertion returns: the node itself, or for a node of another document the handle of its copy (a fragment's copy is dropped and the
    // emptied original returned).
    internal MutableNode FinishForeignInsert(MutableNode child, int slot, bool foreign)
    {
        if (!foreign)
        {
            return child;
        }

        if (_kind[slot] == (byte)NodeKind.DocumentFragment)
        {
            ReleaseDetached(slot);
            return child;
        }

        return Make(slot);
    }

    // replaceChildren with nodes of other documents: all are staged and checked before any is adopted or any child is removed.
    internal void ReplaceChildrenAdopting(int parent, ReadOnlySpan<MutableNode> nodes)
    {
        var slots = new int[nodes.Length];
        var commits = new List<Action>();
        var staged = new List<int>();
        try
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].IsNull || ReferenceEquals(nodes[i].Document, this))
                {
                    slots[i] = Check(nodes[i]);
                    continue;
                }

                slots[i] = StageForeign(nodes[i], out Action c);
                staged.Add(slots[i]);
                commits.Add(c);
            }

            // The checks ReplaceAllChildren makes first, run here so that nothing of another document is adopted when one fails.
            NodeKind pk = (NodeKind)_kind[parent];
            if (pk is not (NodeKind.DocumentFragment or NodeKind.Element or NodeKind.ShadowRoot))
            {
                throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element, a shadow root or a fragment can have its children replaced.");
            }

            foreach (int n in slots)
            {
                if ((NodeKind)_kind[n] is NodeKind.Document or NodeKind.DocumentType)
                {
                    throw new DomException(DomExceptionKind.HierarchyRequest, "This node cannot be a child here.");
                }

                CheckParentAndAncestor(parent, n);
                CheckDepth(parent, n);
            }
        }
        catch
        {
            foreach (int s in staged)
            {
                Release(Make(s));
            }

            throw;
        }

        foreach (Action c in commits)
        {
            c();
        }

        ReplaceAllChildren(parent, slots);
        foreach (int s in staged)
        {
            if (_kind[s] == (byte)NodeKind.DocumentFragment)
            {
                ReleaseDetached(s);
            }
        }
    }

    // ---- importNode and cloning across documents ----

    // The registry an imported or adopted copy has (DOM 4.5 "clone a node" and "adopt"): the original's scoped registry; a null registry that is kept
    // null; a global registry becomes this document's effective global registry (null when the document's registry is null or scoped). Another null
    // registry takes the fallback registry when cloning, and when adopting follows the copy's new parent (parents are handled before their children).
    private RegSel ImportedSel(MutableDocument src, int old, int nw, out bool keepNull, RegSel fallback, bool adopt = false)
    {
        keepNull = false;
        RegSel own = src.CeSelOf(old);
        if (own.Mode == RegMode.Scoped)
        {
            return own;
        }

        if (own.Mode == RegMode.Global)
        {
            return EffectiveGlobal(DocSel);
        }

        if (src.CeGet(old)?.KeepNull == true)
        {
            keepNull = true;
            return RegSel.Null;
        }

        if (!adopt)
        {
            return fallback;
        }

        int p = _parent[nw];
        if (p >= 0 && _kind[nw] == (byte)NodeKind.Element && _kind[p] != (byte)NodeKind.DocumentFragment)
        {
            return EffectiveGlobal(CeSelOf(p));
        }

        return EffectiveGlobal(DocSel);
    }

    /// <summary>
    /// DOM <c>importNode</c> for a node of another <see cref="MutableDocument"/>: copies the node (and, when <paramref name="deep"/>, its descendants; clonable
    /// shadow roots come along as <c>cloneNode</c> has them) into this document as a detached subtree; the original is untouched. The cloning steps run
    /// with each copy and its source. Elements are created as the DOM's "create an element" does, so custom elements of this document's registry are upgraded.
    /// </summary>
    /// <param name="node">A node of another document (or of this one, which is the same as <see cref="CloneNode"/>).</param>
    /// <param name="deep">Whether to copy the descendants; false by default, as <c>importNode</c> has it.</param>
    /// <param name="registry">The registry for copies that have none (DOM 4.5 "fallback registry"), or null for this document's global registry. It must belong to this document. A copy whose original has a scoped registry keeps it, also when it comes from another document, and one with a null registry that is kept null stays null.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> for a document or a shadow root, or a registry of another document; <see cref="DomExceptionKind.StaleNode"/>; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode ImportNode(MutableNode node, bool deep = false, CustomElementRegistry? registry = null)
    {
        CeCheckRegistryArgument(registry);

        if (node.IsNull)
        {
            throw new ArgumentException("The node is the null node.", nameof(node));
        }

        MutableDocument src = node.Document!;
        int s = src.Check(node);
        if (src._kind[s] is (byte)NodeKind.Document or (byte)NodeKind.ShadowRoot)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "A document or a shadow root cannot be imported.");
        }

        RegSel fallback = registry is null ? DocSel : RegSel.Of(registry);
        if (ReferenceEquals(src, this))
        {
            bool ownSame = CeBegin(false);
            try
            {
                MutableNode clone = CloneNodeCore(node, deep, fallback);
                // importNode makes the copy in this document, also from a template's content.
                if (CeGet(clone.Slot) is { } data)
                {
                    data.TemplateDocument = false;
                }

                return clone;
            }
            finally
            {
                CeEnd(ownSame);
            }
        }

        bool own = CeBegin(false);
        try
        {
            var pairs = new List<(int Old, int New)>();
            int copy = TransferSubtree(src, s, deep, true, pairs, null);
            // The copies take the registries the DOM's "clone a node" gives them (DOM 4.5 importNode, fallback registry null): a scoped registry or a null
            // registry that is kept null stays, anything else is this document's global registry. Elements then get their definitions looked up
            // in it (the HTML "create an element" with the flag unset).
            foreach ((int old, int nw) in pairs)
            {
                bool isElement = _kind[nw] == (byte)NodeKind.Element;
                if (!isElement && _kind[nw] != (byte)NodeKind.ShadowRoot)
                {
                    continue;
                }

                RegSel sel = ImportedSel(src, old, nw, out bool keepNull, fallback);
                if (isElement && _ns[nw] == (byte)ElementNamespace.Html && (_ceRegistry is not null || !IsDocDefault(sel)))
                {
                    CeFinishCreatedFromMarkup(nw, src.CeGet(old)?.IsValue, sel);
                }
                else
                {
                    CeSetSel(nw, sel);
                }

                if (keepNull)
                {
                    CeEnsure(nw).KeepNull = true;
                }
            }

            HookReg[]? regs = _hooks;
            if (regs is not null)
            {
                bool copying = _copying;
                _copying = true;
                try
                {
                    foreach ((int old, int nw) in pairs)
                    {
                        FireAppendedAttributes(nw);
                        foreach (HookReg r in regs)
                        {
                            if (HookMatches(r, nw, MutationSteps.Cloning))
                            {
                                r.Hooks.CloningSteps(Make(nw), src.Make(old), deep);
                            }
                        }
                    }
                }
                finally
                {
                    _copying = copying;
                }
            }

            return Make(copy);
        }
        finally
        {
            CeEnd(own);
        }
    }

    /// <summary>
    /// DOM <c>importNode</c> for an attribute node: a detached attribute node of this document with the same name, namespace, prefix and value. The original is untouched.
    /// </summary>
    /// <param name="attribute">An attribute node of any <see cref="MutableDocument"/>.</param>
    /// <exception cref="DomException">The node was released, or a limit would be exceeded.</exception>
    public MutableAttrNode ImportNode(MutableAttrNode attribute)
    {
        if (attribute.IsNull)
        {
            throw new ArgumentException("The attribute node is the null node.", nameof(attribute));
        }

        MutableDocument src = attribute.Document!;
        int si = src.AttrCheck(attribute);
        string local = src.AttrLocalName(si);
        AttributeNamespace ns = src.AttrNsOf(si);
        string? uri = src.AttrNamespaceUri(si);
        string? prefix = src.AttrPrefixOfNode(si);
        string value = src.AttrValueOfNode(si);
        int idx = NewExt(-1, ns == AttributeNamespace.Other ? UriIndex(uri) : 0, ns == AttributeNamespace.Other && prefix is not null ? InternName(prefix.AsSpan()) + 1 : 0, true);
        _aext[idx].Name = InternName(local);
        _aext[idx].Ns = ns;
        SetDetachedValue(ref _aext[idx], value);
        return MakeAttr(idx);
    }

    /// <summary>
    /// DOM <c>cloneNode</c> of a document node: a new <see cref="MutableDocument"/> with the same mode, content type and kind (HTML or XML). With
    /// <paramref name="deep"/> its children are copied too (clonable shadow roots included), without it the new document is empty.
    /// </summary>
    /// <param name="deep">Whether to copy the children.</param>
    /// <returns>The new document, version 0 committed.</returns>
    public MutableDocument CloneDocument(bool deep = true)
    {
        MutableDocument d = NewEmpty(_opt, _mode, _xml, _contentType);
        if (deep)
        {
            var pairs = new List<(int Old, int New)>();
            for (int c = _first[0]; c >= 0; c = _next[c])
            {
                int copy = d.TransferSubtree(this, c, true, true, pairs, null);
                d.AppendRaw(0, copy);
            }

            // The copy has a null registry: its elements keep a scoped registry or a kept-null one, and the others have none (DOM 4.5 "clone a node").
            foreach ((int old, int nw) in pairs)
            {
                if (d._kind[nw] is (byte)NodeKind.Element or (byte)NodeKind.ShadowRoot)
                {
                    RegSel sel = d.ImportedSel(this, old, nw, out bool keepNull, RegSel.Null);
                    d.CeSetSel(nw, sel);
                    if (keepNull)
                    {
                        d.CeEnsure(nw).KeepNull = true;
                    }
                }
            }
        }

        d.SealFirstVersion();
        return d;
    }
}
