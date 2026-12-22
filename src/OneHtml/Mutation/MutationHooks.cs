using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// Synchronous steps the DOM Standard runs while the tree changes, for other specifications to build on (DOM 4.2.3 insert and remove, 4.4
/// cloning, 4.9 attribute changes). Derive from it, override the steps you need and register the object with
/// <see cref="MutableDocument.AddMutationHooks(MutationHooks)"/>. Every step runs on the editing thread in the middle of the edit, in the
/// order the DOM Standard gives; a step may read and edit the tree (a node it removes and releases is valid for the rest of the edit
/// that removed it only as a stale handle). An exception thrown by a step leaves the edit as far as it had got and propagates to the caller.
/// A document with no hooks registered pays one field test per edit and allocates nothing.
/// </summary>
public class MutationHooks
{
    /// <summary>The insertion steps (DOM 4.2.3 "insert" step "run the insertion steps"): <paramref name="inserted"/> and each of its descendants, in tree order, once the node is in place and before the next inserted node is.</summary>
    /// <param name="inserted">An inserted node, or a descendant of one.</param>
    public virtual void InsertionSteps(MutableNode inserted)
    {
    }

    /// <summary>The post-connection steps: after the whole insertion (all nodes linked, the mutation record queued, the children changed steps run), for every inserted node that is connected, in tree order, skipping those no longer connected.</summary>
    /// <param name="connected">A node that is connected after the insertion.</param>
    public virtual void PostConnectionSteps(MutableNode connected)
    {
    }

    /// <summary>The removing steps: <paramref name="removed"/> has already left its parent. Run for the removed node (with its old parent) and then for each descendant (with the null node as old parent), in tree order.</summary>
    /// <param name="removed">The removed node or one of its descendants.</param>
    /// <param name="oldParent">The parent the removed node had; the null node for a descendant.</param>
    public virtual void RemovingSteps(MutableNode removed, MutableNode oldParent)
    {
    }

    /// <summary>The children changed steps, run on a node after one of its children was inserted or removed (once per insertion, once per removal).</summary>
    /// <param name="parent">The node whose children changed.</param>
    public virtual void ChildrenChangedSteps(MutableNode parent)
    {
    }

    /// <summary>
    /// The moving steps (DOM 4.2.3 "move", <see cref="MutableNode.MoveBefore"/>): runs for the moved node and then each of its shadow-including
    /// descendants in tree order, once the node is in its new place. A move runs no removing, insertion, children changed or post-connection
    /// steps, so a host carries per-node state (frames, focus, animations) across here. A registration with a name gets the step for matching elements only.
    /// </summary>
    /// <param name="moved">The moved node or one of its descendants; it has the identity it had before.</param>
    /// <param name="oldParent">The parent the root of the moved subtree had (the same value for every node of the subtree).</param>
    public virtual void MovingSteps(MutableNode moved, MutableNode oldParent)
    {
    }

    /// <summary>
    /// The adopting steps (DOM 4.5 adopt), run on the hooks of the document the node moved to, for the adopted node and each of its shadow-including
    /// descendants in tree order, after <see cref="NodeAdopted"/> for the same node. <paramref name="node"/> is the node's <b>new</b> handle.
    /// </summary>
    /// <param name="node">The adopted node.</param>
    /// <param name="oldDocument">The document it came from.</param>
    public virtual void AdoptingSteps(MutableNode node, MutableDocument oldDocument)
    {
    }

    /// <summary>
    /// A node moved to another document: <paramref name="oldNode"/> was freed and <paramref name="newNode"/> is the same node in this document. A
    /// runtime that keeps an object per node replaces its key here. Run for every adopted node, in tree order, just before <see cref="AdoptingSteps"/>.
    /// </summary>
    /// <param name="oldNode">The handle in the old document; stale, but its <see cref="MutableNode.Key"/> still names what the runtime stored.</param>
    /// <param name="newNode">The handle in this document.</param>
    public virtual void NodeAdopted(MutableNode oldNode, MutableNode newNode)
    {
    }

    /// <summary>An attribute node moved to another document together with its element, or was adopted by <see cref="MutableNode.SetAttributeNode"/>. Like <see cref="NodeAdopted"/> for attribute nodes.</summary>
    /// <param name="oldNode">The handle in the old document (stale).</param>
    /// <param name="newNode">The handle in this document.</param>
    /// <param name="oldDocument">The document it came from.</param>
    public virtual void AttributeAdopted(MutableAttrNode oldNode, MutableAttrNode newNode, MutableDocument oldDocument)
    {
    }

    /// <summary>The cloning steps (DOM 4.5 clone): <paramref name="copy"/> was made from <paramref name="source"/>. Run by <see cref="MutableDocument.CloneNode"/> for each copied node in tree order, after the whole copy tree is built (the DOM runs each step before the node's children are copied).</summary>
    /// <param name="copy">The new node.</param>
    /// <param name="source">The node it was copied from.</param>
    /// <param name="subtree">Whether the clone is deep.</param>
    public virtual void CloningSteps(MutableNode copy, MutableNode source, bool subtree)
    {
    }

    /// <summary>The attribute change steps (DOM 4.9 "handle attribute changes"), run after an attribute was added, changed (also to the same value) or removed.</summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The attribute's local name.</param>
    /// <param name="ns">The attribute's namespace.</param>
    /// <param name="oldValue">The value before; null when the attribute was added.</param>
    /// <param name="value">The value after; null when the attribute was removed.</param>
    public virtual void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value)
    {
    }

    /// <summary>
    /// The attribute change steps with the attribute's namespace URI, which <see cref="AttributeChangeSteps"/> cannot give for <see cref="AttributeNamespace.Other"/>. Run right after it, for every change, with the same values.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The attribute's local name.</param>
    /// <param name="namespaceUri">The attribute's namespace URI; <see langword="null"/> for none.</param>
    /// <param name="oldValue">The value before; null when the attribute was added.</param>
    /// <param name="value">The value after; null when the attribute was removed.</param>
    public virtual void AttributeChangeStepsNs(MutableNode element, string localName, string? namespaceUri, string? oldValue, string? value)
    {
    }

    /// <summary>
    /// The "fire a slotchange event" step of DOM 4.3.1 "notify mutation observers" (step 6): <paramref name="slot"/> was signalled during the round,
    /// and the observers have been notified. A script runtime dispatches an event named <c>slotchange</c> that bubbles at the slot. Registered with a local
    /// name, <c>slot</c> in the HTML namespace selects exactly these calls.
    /// </summary>
    /// <param name="slot">A slot whose assigned nodes changed.</param>
    public virtual void SlotChangeSteps(MutableNode slot)
    {
    }
}

public sealed partial class MutableDocument
{
    private sealed class HookReg(MutationHooks hooks, string? localName, ElementNamespace ns)
    {
        public MutationHooks Hooks { get; } = hooks;
        public string? LocalName { get; } = localName;
        public ElementNamespace Ns { get; } = ns;
    }

    // Copy-on-write, so a step may register or remove hooks while steps run.
    private HookReg[]? _hooks;
    private long _treeVersion;
    private long[] _attributeVersions = [];

    /// <summary>
    /// Registers <paramref name="hooks"/> for every node of this document: elements, text, comments and the rest, and also fragments and the document.
    /// </summary>
    /// <param name="hooks">The steps to run.</param>
    /// <returns>An object whose disposal removes the registration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hooks"/> is null.</exception>
    public IDisposable AddMutationHooks(MutationHooks hooks)
    {
        ArgumentNullException.ThrowIfNull(hooks);
        return AddHookReg(new HookReg(hooks, null, ElementNamespace.Html));
    }

    /// <summary>
    /// Registers <paramref name="hooks"/> for the elements with one local name and namespace. A step is run for a node when the node is such an
    /// element, and, for the children changed steps, when the node whose children changed is. Registrations run in the order they were made.
    /// </summary>
    /// <param name="hooks">The steps to run.</param>
    /// <param name="localName">The element's local name, compared exactly (HTML names are lower case).</param>
    /// <param name="ns">The element's namespace. Default HTML.</param>
    /// <returns>An object whose disposal removes the registration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hooks"/> or <paramref name="localName"/> is null.</exception>
    public IDisposable AddMutationHooks(MutationHooks hooks, string localName, ElementNamespace ns = ElementNamespace.Html)
    {
        ArgumentNullException.ThrowIfNull(hooks);
        ArgumentNullException.ThrowIfNull(localName);
        return AddHookReg(new HookReg(hooks, localName, ns));
    }

    private HookToken AddHookReg(HookReg reg)
    {
        HookReg[]? old = _hooks;
        var next = new HookReg[(old?.Length ?? 0) + 1];
        old?.CopyTo(next, 0);
        next[^1] = reg;
        _hooks = next;
        return new HookToken(this, reg);
    }

    private sealed class HookToken(MutableDocument d, HookReg reg) : IDisposable
    {
        public void Dispose()
        {
            HookReg[]? old = d._hooks;
            if (old is null || Array.IndexOf(old, reg) < 0)
            {
                return;
            }

            if (old.Length == 1)
            {
                d._hooks = null;
                return;
            }

            var next = new HookReg[old.Length - 1];
            int k = 0;
            foreach (HookReg r in old)
            {
                if (!ReferenceEquals(r, reg))
                {
                    next[k++] = r;
                }
            }

            d._hooks = next;
        }
    }

    // ---- tree version ----

    /// <summary>
    /// A counter that increases with every change to the tree: a node linked or unlinked, character data changed, an attribute added, changed
    /// (also to the same value) or removed. It is readable at any time, including in the middle of a transaction and from hooks and
    /// observers, in constant time. It starts at 0, never decreases, is not reset by <see cref="Commit"/>, and says nothing about
    /// <see cref="Version"/> (the commit counter). A cache that stores the value it was computed at is valid while the counter still equals it.
    /// </summary>
    public long TreeVersion => _treeVersion;

    /// <summary>
    /// A counter that increases when an attribute with this local name is added, changed (also to the same value) or removed on any element
    /// of the document, in constant time. Pair it with <see cref="TreeVersion"/>-style caches that depend on one attribute such as
    /// <c>id</c>, <c>class</c> or <c>name</c>: it does not change with structure edits.
    /// </summary>
    /// <param name="localName">The attribute name as stored (lower case for HTML attributes).</param>
    /// <returns>The counter; 0 for a name no attribute ever had.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    public long GetAttributeVersion(string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        int atom = _names.Find(localName.AsSpan());
        return atom >= 0 && atom < _attributeVersions.Length ? _attributeVersions[atom] : 0;
    }

    private void BumpAttribute(int atom)
    {
        _treeVersion++;
        if (atom >= _attributeVersions.Length)
        {
            Array.Resize(ref _attributeVersions, Math.Max(Math.Max(atom + 1, _attributeVersions.Length * 2), 16));
        }

        _attributeVersions[atom]++;
    }

    // ---- firing ----

    private bool HookMatches(HookReg reg, int slot) =>
        reg.LocalName is null
        || (_kind[slot] == (byte)NodeKind.Element && _ns[slot] == (byte)reg.Ns && string.Equals(_names.NameOf(_name[slot]), reg.LocalName, StringComparison.Ordinal));

    // Shadow-including inclusive descendants in tree order (template content is a separate tree and not included).
    private List<int> Subtree(int root)
    {
        var list = new List<int>();
        var stack = new Stack<int>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            list.Add(n);
            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }

            // Shadow-including tree order: a host's shadow root, with everything in it, comes before the host's children.
            int hostRoot = RootOfHost(n);
            if (hostRoot >= 0)
            {
                stack.Push(hostRoot);
            }
        }

        return list;
    }

    // DOM 4.2.3 insert, per node: link it (after a hook moved it elsewhere, taking it out of the way as an adoption does) and run the insertion steps.
    private void LinkInserted(int parent, int node, ref int reference, List<int>? post)
    {
        if (_hooks is not null)
        {
            if (_parent[node] >= 0)
            {
                MoRemoveNode(node, false);
            }

            if (reference >= 0 && _parent[reference] != parent)
            {
                reference = -1;
            }
        }

        LinkBefore(parent, node, reference);
        if (_scEver)
        {
            ScAfterInsert(node);
        }

        if (post is null)
        {
            return;
        }

        bool connected = IsConnectedSlot(node);
        bool savedConnected = CeEnterInsert(connected);
        try
        {
            foreach (int d in Subtree(node))
            {
                if ((_flags[d] & FLive) == 0)
                {
                    continue;
                }

                HookReg[]? regs = _hooks;
                if (regs is not null)
                {
                    foreach (HookReg r in regs)
                    {
                        if (HookMatches(r, d))
                        {
                            r.Hooks.InsertionSteps(Make(d));
                        }
                    }
                }

                if (connected)
                {
                    post.Add(d);
                }
            }
        }
        finally
        {
            _ceInsertConnected = savedConnected;
        }
    }

    private void FirePostConnection(List<int> nodes)
    {
        foreach (int d in nodes)
        {
            if ((_flags[d] & FLive) == 0 || !IsConnectedSlot(d))
            {
                continue;
            }

            HookReg[]? regs = _hooks;
            if (regs is null)
            {
                return;
            }

            foreach (HookReg r in regs)
            {
                if (HookMatches(r, d))
                {
                    r.Hooks.PostConnectionSteps(Make(d));
                }
            }
        }
    }

    private void FireRemoving(int node, int oldParent)
    {
        bool first = true;
        bool savedRemove = CeEnterRemove(oldParent >= 0 && IsConnectedSlot(oldParent));
        try
        {
            FireRemovingCore(node, oldParent, ref first);
        }
        finally
        {
            _ceRemoveConnected = savedRemove;
        }
    }

    private void FireRemovingCore(int node, int oldParent, ref bool first)
    {
        foreach (int d in Subtree(node))
        {
            HookReg[]? regs = _hooks;
            if (regs is null)
            {
                return;
            }

            if ((_flags[d] & FLive) != 0)
            {
                MutableNode parentHandle = first ? Make(oldParent) : default;
                foreach (HookReg r in regs)
                {
                    if (HookMatches(r, d))
                    {
                        r.Hooks.RemovingSteps(Make(d), parentHandle);
                    }
                }
            }

            first = false;
        }
    }

    private void FireChildrenChanged(int parent)
    {
        HookReg[]? regs = _hooks;
        if (regs is null || (_flags[parent] & FLive) == 0)
        {
            return;
        }

        foreach (HookReg r in regs)
        {
            if (HookMatches(r, parent))
            {
                r.Hooks.ChildrenChangedSteps(Make(parent));
            }
        }
    }

    private void FireSlotChange(int slot)
    {
        FireSlotChangeEvent(Make(slot));
        HookReg[]? regs = _hooks;
        if (regs is null)
        {
            return;
        }

        foreach (HookReg r in regs)
        {
            if (HookMatches(r, slot))
            {
                r.Hooks.SlotChangeSteps(Make(slot));
            }
        }
    }

    private static string? StandardAttributeUri(AttributeNamespace ns) => ns switch
    {
        AttributeNamespace.XLink => XmlNames.XLink,
        AttributeNamespace.Xml => XmlNames.Xml,
        AttributeNamespace.Xmlns => XmlNames.Xmlns,
        _ => null,
    };

    private void FireAttribute(int element, string localName, AttributeNamespace ns, string? oldValue, string? value, string? namespaceUri = null)
    {
        HookReg[]? regs = _hooks;
        if (regs is null)
        {
            return;
        }

        foreach (HookReg r in regs)
        {
            if (HookMatches(r, element))
            {
                r.Hooks.AttributeChangeSteps(Make(element), localName, ns, oldValue, value);
                r.Hooks.AttributeChangeStepsNs(Make(element), localName, namespaceUri ?? StandardAttributeUri(ns), oldValue, value);
            }
        }
    }

    // Walks the source tree and the copy in step: they have the same shape.
    private void FireCloning(int source, int copy, bool deep)
    {
        var stack = new Stack<(int Src, int Dst)>();
        stack.Push((source, copy));
        while (stack.Count > 0)
        {
            (int s, int d) = stack.Pop();
            HookReg[]? regs = _hooks;
            if (regs is null)
            {
                return;
            }

            foreach (HookReg r in regs)
            {
                if (HookMatches(r, d))
                {
                    r.Hooks.CloningSteps(Make(d), Make(s), deep);
                }
            }

            // DOM 4.5: a clonable shadow root was cloned with the host, children and all, whether or not the clone is deep; its steps run last.
            int sr = RootOfHost(s);
            int dr = RootOfHost(d);
            if (sr >= 0 && dr >= 0)
            {
                stack.Push((sr, dr));
            }

            if (!deep && _kind[s] != (byte)NodeKind.ShadowRoot)
            {
                continue;
            }

            var pairs = new List<(int, int)>();
            for (int cs = _first[s], cd = _first[d]; cs >= 0 && cd >= 0; cs = _next[cs], cd = _next[cd])
            {
                pairs.Add((cs, cd));
            }

            for (int i = pairs.Count - 1; i >= 0; i--)
            {
                stack.Push(pairs[i]);
            }
        }
    }
}
