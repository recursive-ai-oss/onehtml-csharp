using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    // DOM 4.2.6 moveBefore and the DOM 4.2.3 "move" algorithm. child is -1 for null and -2 for a node that cannot be a child here (it belongs to
    // another document); node is -1 for a node of another document, which cannot share a root with this one. A move is its own primitive: no
    // removing steps, insertion steps, children changed steps or focus changes.
    internal void MoveNode(int newParent, int node, int child)
    {
        if (MoOn)
        {
            MoPrecheck();
        }

        NodeKind pk = (NodeKind)_kind[newParent];
        if (pk is not (NodeKind.Document or NodeKind.DocumentFragment or NodeKind.Element or NodeKind.ShadowRoot))
        {
            throw new DomException(DomExceptionKind.HierarchyRequestError, "The parent cannot have children.");
        }

        // DOM 4.2.6: a child that is the node itself means the node's next sibling.
        if (child >= 0 && child == node)
        {
            child = _next[node];
        }

        if (node < 0 || ShadowIncludingRoot(node) != ShadowIncludingRoot(newParent))
        {
            throw new DomException(DomExceptionKind.HierarchyRequestError, "The node and the new parent are not in the same tree.");
        }

        CheckParentAndAncestor(newParent, node);
        if (child == -2 || (child >= 0 && _parent[child] != newParent))
        {
            throw new DomException(DomExceptionKind.NotFoundError, "The reference child is not a child of the parent.");
        }

        NodeKind nk = (NodeKind)_kind[node];
        if (nk is not (NodeKind.Element or NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction))
        {
            throw new DomException(DomExceptionKind.HierarchyRequestError, "Only an element or character data can be moved.");
        }

        if (pk == NodeKind.Document)
        {
            CheckMoveIntoDocument(newParent, nk, child);
        }

        CheckDepth(newParent, node);

        // Same root and not an ancestor of the new parent, so the node has a parent.
        int oldParent = _parent[node];
        List<int>? subtree = _hooks is not null || _first[node] >= 0 || nk == NodeKind.Element ? Subtree(node) : null;
        List<(MutableNode Radio, MutableNode Owner)>? radios = subtree is null ? null : CheckedRadios(subtree);

        bool observed = MoOn;
        int oldPrevious = _prev[node];
        int oldNext = _next[node];
        int newPrevious;
        MutableNode[]? handles = observed ? [Make(node)] : null;

        // A select's selectedcontent update rewrites children, so it waits until the node is in its new place.
        ScBeginDefer();
        try
        {
            // Runs the live range and NodeIterator pre-remove steps and the slot steps for the old place.
            UnlinkFromParent(node, moving: true);
            if (observed)
            {
                MoAddTransients(oldParent, node);
            }

            if (_lrOn)
            {
                LrInsert(newParent, child, 1);
            }

            newPrevious = child >= 0 ? _prev[child] : _last[newParent];
            LinkBefore(newParent, node, child);
            if (_scEver)
            {
                ScAfterInsert(node);
            }
        }
        finally
        {
            ScEndDefer();
        }

        if (subtree is not null)
        {
            FireMoving(subtree, oldParent);
        }

        // Moving any element with an id can change what a form attribute finds, without moving a form or a control.
        _ceFormsDirty |= _ceFaces is { Count: > 0 } && subtree is not null && subtree.Exists(n => _kind[n] == (byte)NodeKind.Element && AttrValueOf(n, "id") is not null);
        if (_ceFormsDirty)
        {
            _ceFormsDirty = false;
            CeRefreshFaces();
        }

        // HTML 4.10.5.1.16: a checked radio button whose form owner changed unchecks the others of its new group.
        if (radios is not null)
        {
            foreach ((MutableNode radio, MutableNode owner) in radios)
            {
                if (!radio.IsStale && radio.Checked && BuiltInActivation.FormOwner(radio) != owner)
                {
                    BuiltInActivation.UncheckGroupMembers(radio);
                }
            }
        }

        if (observed)
        {
            MoQueueChildList(oldParent, null, [node], oldPrevious, oldNext, handles);
            MoQueueChildList(newParent, [node], null, newPrevious, child);
        }
    }

    // The root that decides whether two nodes are in the same tree: parents, then a shadow root's host. Template contents are their own tree.
    private int ShadowIncludingRoot(int n)
    {
        while (true)
        {
            int p = _parent[n] >= 0 ? _parent[n] : (_kind[n] == (byte)NodeKind.ShadowRoot ? _owner[n] : -1);
            if (p < 0)
            {
                return n;
            }

            n = p;
        }
    }

    // DOM 4.2.3 "move" steps 5 and 6.
    private void CheckMoveIntoDocument(int parent, NodeKind nk, int child)
    {
        if (nk == NodeKind.Text)
        {
            throw new DomException(DomExceptionKind.HierarchyRequestError, "A document cannot have text children.");
        }

        if (nk != NodeKind.Element)
        {
            return;
        }

        bool blocked = IsDoctype(child);
        bool afterChild = false;
        for (int c = _first[parent]; c >= 0 && !blocked; c = _next[c])
        {
            blocked = _kind[c] == (byte)NodeKind.Element || (afterChild && IsDoctype(c));
            afterChild |= c == child;
        }

        if (blocked)
        {
            throw new DomException(DomExceptionKind.HierarchyRequestError, "A document can have one element child, after its doctype.");
        }
    }

    private List<(MutableNode Radio, MutableNode Owner)>? CheckedRadios(List<int> subtree)
    {
        List<(MutableNode, MutableNode)>? list = null;
        foreach (int s in subtree)
        {
            if (!ElementIs(s, N.Input))
            {
                continue;
            }

            MutableNode n = Make(s);
            if (BuiltInActivation.IsRadio(n) && n.Checked)
            {
                (list ??= []).Add((n, BuiltInActivation.FormOwner(n)));
            }
        }

        return list;
    }

    // DOM 4.2.3 "move": the moving steps of each shadow-including inclusive descendant, in tree order.
    private void FireMoving(List<int> subtree, int oldParent)
    {
        MutableNode old = Make(oldParent);
        foreach (int d in subtree)
        {
            HookReg[]? regs = _hooks;
            if (regs is null)
            {
                return;
            }

            if ((_flags[d] & FLive) == 0)
            {
                continue;
            }

            foreach (HookReg r in regs)
            {
                if (HookMatches(r, d, MutationSteps.Moving))
                {
                    r.Hooks.MovingSteps(Make(d), old);
                }
            }
        }
    }
}
