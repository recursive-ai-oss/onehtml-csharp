using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>The steps a <see cref="MutationHooks"/> object asks for, in <see cref="MutationHooks.Steps"/>.</summary>
[Flags]
public enum MutationSteps
{
    /// <summary>No step.</summary>
    None = 0,

    /// <summary><see cref="MutationHooks.InsertionSteps"/>.</summary>
    Insertion = 1,

    /// <summary><see cref="MutationHooks.PostConnectionSteps"/>.</summary>
    PostConnection = 2,

    /// <summary><see cref="MutationHooks.RemovingSteps"/>.</summary>
    Removing = 4,

    /// <summary><see cref="MutationHooks.ChildrenChangedSteps"/>.</summary>
    ChildrenChanged = 8,

    /// <summary><see cref="MutationHooks.MovingSteps"/>.</summary>
    Moving = 16,

    /// <summary><see cref="MutationHooks.AdoptingSteps"/>, <see cref="MutationHooks.NodeAdopted"/> and <see cref="MutationHooks.AttributeAdopted"/>.</summary>
    Adopting = 32,

    /// <summary><see cref="MutationHooks.CloningSteps"/>.</summary>
    Cloning = 64,

    /// <summary><see cref="MutationHooks.AttributeChangeSteps"/> and <see cref="MutationHooks.AttributeChangeStepsNs"/>.</summary>
    AttributeChange = 128,

    /// <summary><see cref="MutationHooks.SlotChangeSteps"/>.</summary>
    SlotChange = 256,

    /// <summary><see cref="MutationHooks.CustomElementStateChangeSteps"/>.</summary>
    CustomElementStateChange = 512,

    /// <summary>Every step.</summary>
    All = Insertion | PostConnection | Removing | ChildrenChanged | Moving | Adopting | Cloning | AttributeChange | SlotChange | CustomElementStateChange,
}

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
    /// <summary>
    /// The steps this object wants; <see cref="MutationSteps.All"/> unless overridden. A step left out is not run, and a document whose hooks
    /// all leave one out does none of the work of preparing it (walking an inserted subtree, copying an old attribute value). The value is
    /// read once, when the object is registered.
    /// </summary>
    public virtual MutationSteps Steps => MutationSteps.All;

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

    /// <summary>The children changed steps, run on a node after one of its children was inserted or removed (once per insertion, once per removal), or had its character data replaced, also by the same data (DOM 4.10 "replace data").</summary>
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
    /// A node that leaves a <c>template</c>'s content for its document is adopted too, but keeps its handle: the step runs without
    /// <see cref="NodeAdopted"/>, with <see cref="MutableDocument.TemplateContentsOwnerDocument"/> as <paramref name="oldDocument"/>.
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

    /// <summary>The attribute change steps (DOM 4.9 "handle attribute changes"), run after an attribute was added, changed (also to the same value) or removed. The elements that cloning, importing and fragment parsing make run them for each attribute, with a null old value, while they are still detached.</summary>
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

    /// <summary>
    /// An upgrade changed an element's custom element state (HTML 4.13.5 "upgrade an element"): <paramref name="state"/> is
    /// <see cref="CustomElementState.Custom"/>, after the constructor returned and a form-associated element got its form owner, or
    /// <see cref="CustomElementState.Failed"/>, before the constructor's exception goes on. An element that is created already defined, or
    /// already failed, changes no state and gets no call: the insertion steps show it.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="state">The state it has now.</param>
    public virtual void CustomElementStateChangeSteps(MutableNode element, CustomElementState state)
    {
    }
}

public sealed partial class MutableDocument
{
    private sealed class HookReg(MutationHooks hooks, string? localName, ElementNamespace ns)
    {
        public MutationHooks Hooks { get; } = hooks;
        public MutationSteps Steps { get; } = hooks.Steps;
        public string? LocalName { get; } = localName;

        // LocalName in the document's name table, so that matching a node is one number to compare. -1 with no name.
        public int Atom { get; init; } = -1;
        public ElementNamespace Ns { get; } = ns;
    }

    // Copy-on-write, so a step may register or remove hooks while steps run.
    private HookReg[]? _hooks;

    // The registrations for every element, in order, and a bit for each name the others ask for (by its atom, so bits are shared): a node whose
    // name has no bit can only be heard by the first list, and the others need not be looked at.
    private HookReg[] _hooksForAll = [];
    private ulong _hookNames;
    // Set by the first registration and never cleared: a step may dispose the last one in the middle of an insertion, whose later nodes
    // must still be checked against what the step did.
    private bool _hooksEver;
    // The steps any registration asks for.
    private MutationSteps _hookSteps;

    private bool Wanted(MutationSteps step) => (_hookSteps & step) != 0;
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
        return AddHookReg(new HookReg(hooks, localName, ns) { Atom = _names.Intern(localName) });
    }

    private HookToken AddHookReg(HookReg reg)
    {
        HookReg[]? old = _hooks;
        var next = new HookReg[(old?.Length ?? 0) + 1];
        old?.CopyTo(next, 0);
        next[^1] = reg;
        _hooks = next;
        _hookSteps |= reg.Steps;
        _hooksEver = true;
        IndexHooks();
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
                d._hookSteps = MutationSteps.None;
                d.IndexHooks();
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
            d._hookSteps = MutationSteps.None;
            foreach (HookReg r in next)
            {
                d._hookSteps |= r.Steps;
            }

            d.IndexHooks();
        }
    }

    private void IndexHooks()
    {
        HookReg[] all = _hooks ?? [];
        _hooksForAll = Array.FindAll(all, r => r.LocalName is null);
        _hookNames = 0;
        foreach (HookReg r in all)
        {
            if (r.LocalName is not null)
            {
                _hookNames |= 1UL << (r.Atom & 63);
            }
        }
    }

    // The registrations that may hear of a node: all of them, or those for every element; null with none at all. HookMatches still decides.
    private HookReg[]? HooksFor(int slot) => _hooks is null ? null : (_hookNames & (1UL << (_name[slot] & 63))) != 0 ? _hooks : _hooksForAll;

    // ---- tree version ----

    /// <summary>
    /// A counter that increases with every change to the tree: a node linked or unlinked, character data changed, an attribute added, changed
    /// (also to the same value) or removed. It is readable at any time, including in the middle of a transaction and from hooks and
    /// observers, in constant time. It starts at 0, never decreases, is not reset by <see cref="Commit"/>, and says nothing about
    /// <see cref="Version"/> (the commit counter). A cache that stores the value it was computed at is valid while the counter still equals it.
    /// </summary>
    public long TreeVersion => _treeVersion;

    private bool _copying;

    /// <summary>
    /// True while <see cref="MutationHooks.AttributeChangeSteps"/>, <see cref="MutationHooks.AttributeChangeStepsNs"/> or
    /// <see cref="MutationHooks.CloningSteps"/> run for a copy: the elements made by <see cref="CloneNode"/>, <see cref="ImportNode(MutableNode, bool, CustomElementRegistry?)"/>,
    /// <see cref="Import"/> and the copies into a <c>selectedcontent</c> element, whose attributes are not new writes. False for the
    /// attributes of parsed markup and of every other change, also one a step makes while a copy's steps run.
    /// </summary>
    public bool IsCopying => _copying;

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

    private bool HookMatches(HookReg reg, int slot, MutationSteps step) =>
        (reg.Steps & step) != 0
        && (reg.LocalName is null
        || (_name[slot] == reg.Atom && _kind[slot] == (byte)NodeKind.Element && _ns[slot] == (byte)reg.Ns));

    // Shadow-including inclusive descendants in tree order (template content is a separate tree and not included).
    private List<int> Subtree(int root)
    {
        var list = new List<int>();
        AppendSubtree(list, root);
        return list;
    }

    private readonly Stack<int> _subtreeStack = new();

    // The lists the hook calls walk are shared: each user appends its nodes at the end and takes them off again when done, so a hook that
    // changes the tree, and so walks again in the middle of a walk, leaves the outer one's nodes alone. No list is made per change.
    private readonly List<int> _walk = [];
    private readonly List<int> _post = [];
    private readonly List<(string Name, AttributeNamespace Ns, string Value, string? Uri)> _appended = [];

    private void AppendSubtree(List<int> list, int root)
    {
        if (_first[root] < 0 && RootOfHost(root) < 0)
        {
            list.Add(root);
            return;
        }

        // Nothing is called out to while this runs, so one stack serves every walk.
        Stack<int> stack = _subtreeStack;
        stack.Clear();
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
    }

    private static void CutBack(List<int> list, int start)
    {
        list.RemoveRange(start, list.Count - start);
        if (start == 0 && list.Capacity > 4096)
        {
            list.Capacity = 0;
        }
    }

    private bool ContainsHostIncluding(int node, int descendant)
    {
        for (int p = descendant; p >= 0; p = HostIncludingParent(p))
        {
            if (p == node)
            {
                return true;
            }
        }

        return false;
    }

    // DOM 4.2.3 insert, per node: link it (after a hook moved it elsewhere, taking it out of the way as an adoption does) and run the insertion steps.
    private void LinkInserted(int parent, int node, ref int reference)
    {
        // A node that comes out of a template's content is adopted into this document before it is linked (DOM 4.2.3 "insert", 4.5
        // "adopt"). The parser moves only nodes it made for the tree they are in, also while it holds them in an element not yet inserted.
        if (_ceData is not null && CeGet(node) is { TemplateDocument: true } data && !CeInTemplateContent(parent))
        {
            if (node == _scParserNode)
            {
                data.TemplateDocument = false;
            }
            else
            {
                LeaveTemplateDocument(node);
            }
        }

        if (_hooksEver)
        {
            if (_parent[node] >= 0)
            {
                MoRemoveNode(node, false);
            }

            if (reference >= 0 && _parent[reference] != parent)
            {
                reference = -1;
            }

            // The insertion was checked before any step ran. A step may since have released the node or the parent, or put the parent
            // inside the node; linked then, a released slot or a node that is its own ancestor would make every walk of the tree go round.
            if ((_flags[node] & _flags[parent] & FLive) == 0 || ((_first[node] >= 0 || _aux[node] >= 0) && ContainsHostIncluding(node, parent)))
            {
                return;
            }
        }

        LinkBefore(parent, node, reference);
        if (_scEver)
        {
            ScAfterInsert(node);
        }

        if (!Wanted(MutationSteps.Insertion | MutationSteps.PostConnection))
        {
            return;
        }

        bool connected = IsConnectedSlot(node);
        bool savedConnected = CeEnterInsert(connected);
        int start = _walk.Count;
        try
        {
            AppendSubtree(_walk, node);
            int end = _walk.Count;
            for (int i = start; i < end; i++)
            {
                int d = _walk[i];
                if ((_flags[d] & FLive) == 0)
                {
                    continue;
                }

                HookReg[]? regs = HooksFor(d);
                if (regs is not null)
                {
                    foreach (HookReg r in regs)
                    {
                        if (HookMatches(r, d, MutationSteps.Insertion))
                        {
                            r.Hooks.InsertionSteps(Make(d));
                        }
                    }
                }

                if (connected)
                {
                    _post.Add(d);
                }
            }
        }
        finally
        {
            _ceInsertConnected = savedConnected;
            CutBack(_walk, start);
        }
    }

    // Runs the post-connection steps for the nodes put on _post from start on.
    private void FirePostConnection(int start)
    {
        int end = _post.Count;
        for (int i = start; i < end; i++)
        {
            int d = _post[i];
            if ((_flags[d] & FLive) == 0 || !IsConnectedSlot(d))
            {
                continue;
            }

            HookReg[]? regs = HooksFor(d);
            if (regs is null)
            {
                return;
            }

            foreach (HookReg r in regs)
            {
                if (HookMatches(r, d, MutationSteps.PostConnection))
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
        int start = _walk.Count;
        try
        {
            AppendSubtree(_walk, node);
            int end = _walk.Count;
            for (int i = start; i < end; i++)
            {
                int d = _walk[i];
                HookReg[]? regs = HooksFor(d);
                if (regs is null)
                {
                    return;
                }

                if ((_flags[d] & FLive) != 0)
                {
                    MutableNode parentHandle = first ? Make(oldParent) : default;
                    foreach (HookReg r in regs)
                    {
                        if (HookMatches(r, d, MutationSteps.Removing))
                        {
                            r.Hooks.RemovingSteps(Make(d), parentHandle);
                        }
                    }
                }

                first = false;
            }
        }
        finally
        {
            CutBack(_walk, start);
        }
    }

    private void FireChildrenChanged(int parent)
    {
        HookReg[]? regs = HooksFor(parent);
        if (regs is null || (_flags[parent] & FLive) == 0)
        {
            return;
        }

        foreach (HookReg r in regs)
        {
            if (HookMatches(r, parent, MutationSteps.ChildrenChanged))
            {
                r.Hooks.ChildrenChangedSteps(Make(parent));
            }
        }
    }

    private void FireSlotChange(int slot)
    {
        FireSlotChangeEvent(Make(slot));
        HookReg[]? regs = HooksFor(slot);
        if (regs is null)
        {
            return;
        }

        foreach (HookReg r in regs)
        {
            if (HookMatches(r, slot, MutationSteps.SlotChange))
            {
                r.Hooks.SlotChangeSteps(Make(slot));
            }
        }
    }

    private void LeaveTemplateDocument(int node)
    {
        CeGet(node)!.TemplateDocument = false;
        if (!Wanted(MutationSteps.Adopting))
        {
            return;
        }

        MutableDocument old = TemplateContentsOwnerDocument;
        foreach (int d in Subtree(node))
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
                if (HookMatches(r, d, MutationSteps.Adopting))
                {
                    r.Hooks.AdoptingSteps(Make(d), old);
                }
            }
        }
    }

    private void FireCustomElementState(int element, CustomElementState state)
    {
        HookReg[]? regs = HooksFor(element);
        if (regs is null || (_flags[element] & FLive) == 0)
        {
            return;
        }

        foreach (HookReg r in regs)
        {
            if (HookMatches(r, element, MutationSteps.CustomElementStateChange))
            {
                r.Hooks.CustomElementStateChangeSteps(Make(element), state);
            }
        }
    }

    // Copies and parsed fragments get their attributes without the change steps while they are built. DOM 4.9 "append an attribute" runs
    // them, so they run here once the element is whole. The custom element hooks are left out: a new element is not custom yet, and
    // the forms it may belong to are looked at when it is inserted.
    private bool WantsAppendedAttributes()
    {
        if (!Wanted(MutationSteps.AttributeChange))
        {
            return false;
        }

        foreach (HookReg r in _hooks!)
        {
            if (r.Hooks is not CeHooks && (r.Steps & MutationSteps.AttributeChange) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private void FireAppendedAttributes(int element)
    {
        if ((_flags[element] & FLive) == 0 || _kind[element] != (byte)NodeKind.Element || _attrCount[element] == 0 || !WantsAppendedAttributes())
        {
            return;
        }

        // Read first: a step may change the element's attributes. The list is shared as _walk is: each caller takes off what it put on.
        int start = _appended.Count;
        int count = _attrCount[element];
        for (int k = 0; k < count; k++)
        {
            AttrRec a = AttrRecAt(_attrStart[element] + k);
            string? uri = a.Ns == AttributeNamespace.None ? null : AttrUriOfRow(a, 0);
            _appended.Add((_names.NameOf(a.Name), a.Ns, new string(_pool, a.Off, a.Len), uri));
        }

        try
        {
            for (int k = start; k < start + count; k++)
            {
                (string name, AttributeNamespace ns, string value, string? uri) = _appended[k];
                HookReg[]? regs = HooksFor(element);
                if (regs is null || (_flags[element] & FLive) == 0)
                {
                    return;
                }

                foreach (HookReg r in regs)
                {
                    if (r.Hooks is not CeHooks && HookMatches(r, element, MutationSteps.AttributeChange))
                    {
                        r.Hooks.AttributeChangeSteps(Make(element), name, ns, null, value);
                        r.Hooks.AttributeChangeStepsNs(Make(element), name, uri ?? StandardAttributeUri(ns), null, value);
                    }
                }
            }
        }
        finally
        {
            _appended.RemoveRange(start, _appended.Count - start);
        }
    }

    // The same for every element of a new subtree, with its shadow trees and template contents, in tree order.
    private void FireAppendedAttributesInTree(int root, HashSet<int>? copies = null)
    {
        if (!WantsAppendedAttributes())
        {
            return;
        }

        var elements = new List<int>();
        var stack = new Stack<int>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }

            if (_kind[n] == (byte)NodeKind.Element)
            {
                elements.Add(n);
                if (_aux[n] >= 0)
                {
                    stack.Push(_aux[n]);
                }
            }
        }

        bool copying = _copying;
        try
        {
            foreach (int n in elements)
            {
                _copying = copying || copies?.Contains(n) == true;
                FireAppendedAttributes(n);
            }
        }
        finally
        {
            _copying = copying;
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
        HookReg[]? regs = HooksFor(element);
        if (regs is null)
        {
            return;
        }

        // A change made by a step that runs for a copy is not part of the copy.
        bool copying = _copying;
        _copying = false;
        try
        {
            foreach (HookReg r in regs)
            {
                if (HookMatches(r, element, MutationSteps.AttributeChange))
                {
                    r.Hooks.AttributeChangeSteps(Make(element), localName, ns, oldValue, value);
                    r.Hooks.AttributeChangeStepsNs(Make(element), localName, namespaceUri ?? StandardAttributeUri(ns), oldValue, value);
                }
            }
        }
        finally
        {
            _copying = copying;
        }
    }

    // Walks the source tree and the copy in step: they have the same shape, but for the elements the copy left out.
    private void FireCloning(int source, int copy, bool deep, bool forSelectedContent)
    {
        bool copying = _copying;
        _copying = true;
        try
        {
            FireCloningCore(source, copy, deep, forSelectedContent);
        }
        finally
        {
            _copying = copying;
        }
    }

    private void FireCloningCore(int source, int copy, bool deep, bool forSelectedContent)
    {
        var stack = new Stack<(int Src, int Dst, bool Children)>();
        var pairs = new List<(int Src, int Dst)>();
        stack.Push((source, copy, deep));
        while (stack.Count > 0)
        {
            (int s, int d, bool children) = stack.Pop();
            if (_hooks is null)
            {
                return;
            }

            // The copy's attributes are appended before its cloning steps run (DOM 4.5 "clone a single node").
            FireAppendedAttributes(d);
            HookReg[]? regs = HooksFor(d);
            if (regs is null)
            {
                return;
            }

            foreach (HookReg r in regs)
            {
                if (HookMatches(r, d, MutationSteps.Cloning))
                {
                    r.Hooks.CloningSteps(Make(d), Make(s), deep);
                }
            }

            // Pushed in the reverse of the order the steps run in: the contents of a template (HTML 4.12.3, its cloning steps), the
            // children, then a clonable shadow root, which was cloned with the host, children and all, whether or not the clone is deep.
            int sr = RootOfHost(s);
            int dr = RootOfHost(d);
            if (sr >= 0 && dr >= 0)
            {
                stack.Push((sr, dr, true));
            }

            if (!children)
            {
                continue;
            }

            PushChildPairs(stack, pairs, s, d, forSelectedContent);
            if (sr < 0 && _kind[s] == (byte)NodeKind.Element && _aux[s] >= 0 && _aux[d] >= 0)
            {
                PushChildPairs(stack, pairs, _aux[s], _aux[d], forSelectedContent);
            }
        }
    }

    private void PushChildPairs(Stack<(int Src, int Dst, bool Children)> stack, List<(int Src, int Dst)> pairs, int source, int copy, bool forSelectedContent)
    {
        pairs.Clear();
        for (int cs = _first[source], cd = _first[copy]; cs >= 0 && cd >= 0; cs = _next[cs])
        {
            if (forSelectedContent && ScExcluded(this, cs))
            {
                continue;
            }

            pairs.Add((cs, cd));
            cd = _next[cd];
        }

        for (int i = pairs.Count - 1; i >= 0; i--)
        {
            stack.Push((pairs[i].Src, pairs[i].Dst, true));
        }
    }
}
