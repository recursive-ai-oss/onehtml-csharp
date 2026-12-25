using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>What <see cref="MutableNode.AttachShadow"/> creates a shadow root with (DOM 4.9 <c>ShadowRootInit</c>).</summary>
public sealed class ShadowRootInit
{
    /// <summary>Starts an initializer.</summary>
    /// <param name="mode">The root's mode; it is required, as in the DOM.</param>
    public ShadowRootInit(ShadowRootMode mode) => Mode = mode;

    /// <summary>A shadow root as an initializer (WebIDL lets <c>attachShadow</c> take a <c>ShadowRoot</c>, which has the same members): its mode, delegates focus, slot assignment, clonable and serializable.</summary>
    /// <param name="root">A shadow root.</param>
    /// <exception cref="ArgumentException">The node is not a shadow root.</exception>
    public static ShadowRootInit Of(MutableNode root)
    {
        if (!root.IsShadowRoot)
        {
            throw new ArgumentException("The node is not a shadow root.", nameof(root));
        }

        return new ShadowRootInit(root.ShadowRootMode)
        {
            DelegatesFocus = root.DelegatesFocus,
            SlotAssignment = root.SlotAssignment,
            Clonable = root.Clonable,
            Serializable = root.Serializable,
            ReferenceTarget = root.ReferenceTarget,
        };
    }

    /// <summary>The mode of the root.</summary>
    public ShadowRootMode Mode { get; }

    /// <summary>The root's delegates focus flag. Default <see langword="false"/>.</summary>
    public bool DelegatesFocus { get; init; }

    /// <summary>The root's slot assignment mode. Default <see cref="SlotAssignmentMode.Named"/>.</summary>
    public SlotAssignmentMode SlotAssignment { get; init; }

    /// <summary>
    /// The root's reference target (<c>ShadowRootInit.referenceTarget</c>): the id of the element in the root that a reference to the host
    /// stands for. <see langword="null"/> (the default) means none; the empty string makes references to the host unresolved.
    /// </summary>
    public string? ReferenceTarget { get; init; }

    /// <summary>The root's clonable flag. Default <see langword="false"/>.</summary>
    public bool Clonable { get; init; }

    /// <summary>
    /// The <c>customElementRegistry</c> member of <c>ShadowRootInit</c> (HTML 4.13.4, DOM 4.9): the registry the new root gives to the elements that
    /// have none. Used only when <see cref="CustomElementRegistryIsSet"/> is true; null then means a null registry.
    /// </summary>
    public CustomElementRegistry? CustomElementRegistry { get; init; }

    /// <summary>True when the dictionary member <c>customElementRegistry</c> was given (even as null). When false the root uses the document's global registry.</summary>
    public bool CustomElementRegistryIsSet { get; init; }

    /// <summary>The root's serializable flag. Default <see langword="false"/>.</summary>
    public bool Serializable { get; init; }
}

public sealed partial class MutableDocument
{
    // Live slot assignment (DOM 4.2.2). Everything here stays empty, and every hook below is one comparison, until the document
    // has a shadow root.
    private int _rootCount;
    private bool _quiet;
    private readonly int _atomSlot;
    private readonly int _atomNameAttr;
    private readonly int _atomSlotAttr;
    private Dictionary<int, int>? _assignedOf;
    private Dictionary<int, List<int>>? _assignedLists;
    private Dictionary<int, int>? _manualOf;
    private Dictionary<int, List<int>>? _manualLists;
    private Dictionary<int, Dictionary<string, int>>? _slotMaps;
    private readonly List<int> _signalSlots = [];
    private readonly HashSet<int> _signalSet = [];
    private readonly HashSet<int> _txnSlots = [];
    private readonly HashSet<int> _txnFlat = [];
    // Slots signalled because their fallback content changed (reported while the slot has no assigned nodes), and the assigned nodes
    // each signalled slot had when the transaction first changed it, so a slot whose nodes end as they began is not reported as flat-tree change.
    private readonly HashSet<int> _txnFallback = [];
    private readonly Dictionary<int, int[]> _txnAssignedBase = [];
    private readonly List<int> _txnRoots = [];

    /// <summary>
    /// A seam for custom element definitions that disable shadow roots (HTML 4.13, "disable shadow"). It is called with the local name of
    /// an element whose name is a valid custom element name, and <see cref="MutableNode.AttachShadow"/> throws
    /// <see cref="DomExceptionKind.NotSupportedError"/> when it returns true. <see langword="null"/>, the default, never refuses.
    /// </summary>
    public Func<string, bool>? CustomElementDisablesShadow { get; set; }

    /// <summary>
    /// The slots whose assigned nodes changed, or whose fallback content may have changed, since the list was last taken: DOM "signal slots"
    /// (4.2.2.5), each slot once, in the order it was signalled. The script runtime or event dispatcher fires <c>slotchange</c> at each; the
    /// library only keeps the list.
    /// </summary>
    public IReadOnlyList<MutableNode> PendingSlotChanges
    {
        get
        {
            var list = new List<MutableNode>(_signalSlots.Count);
            foreach (int s in _signalSlots)
            {
                if ((_flags[s] & FLive) != 0)
                {
                    list.Add(Make(s));
                }
            }

            return list;
        }
    }

    /// <summary>Returns <see cref="PendingSlotChanges"/> and empties the list. For a caller that fires <c>slotchange</c> itself; <see cref="NotifyMutationObservers"/> takes the same list and calls <see cref="MutationHooks.SlotChangeSteps"/> instead.</summary>
    public IReadOnlyList<MutableNode> TakeSlotChanges()
    {
        IReadOnlyList<MutableNode> list = PendingSlotChanges;
        _signalSlots.Clear();
        _signalSet.Clear();
        return list;
    }

    private bool HasShadow => _rootCount > 0;

    internal int RootOfHost(int s)
    {
        if (_kind[s] != (byte)NodeKind.Element)
        {
            return -1;
        }

        int r = _aux[s];
        return r >= 0 && _kind[r] == (byte)NodeKind.ShadowRoot ? r : -1;
    }

    internal int ShadowIncludingDepth(int s)
    {
        int d = 0;
        int x = s;
        while (d <= _opt.MaxDepth + 1)
        {
            int p = _parent[x];
            if (p < 0)
            {
                if (_kind[x] == (byte)NodeKind.ShadowRoot && _owner[x] >= 0)
                {
                    p = _owner[x];
                }
                else
                {
                    break;
                }
            }

            x = p;
            d++;
        }

        return d;
    }

    internal int HostOfRoot(int s) => _kind[s] == (byte)NodeKind.ShadowRoot ? _owner[s] : -1;

    private Dictionary<int, string>? _adoptedSpecs;

    internal string? AdoptedSpecsOf(int s) => _adoptedSpecs is not null && _adoptedSpecs.TryGetValue(s, out string? v) ? v : null;

    // Records the shadowrootadoptedstylesheets value of a root and, when a resolver is set, adopts the sheets its specifiers name.
    internal void SetAdoptedSpecs(int s, string? value)
    {
        if (value is null)
        {
            _adoptedSpecs?.Remove(s);
            return;
        }

        (_adoptedSpecs ??= [])[s] = value;
        _resolveSpecs?.Invoke(this, s, value);
    }

    private Dictionary<int, string>? _refTargets;

    internal string? RefTargetOf(int s) => _refTargets is not null && _refTargets.TryGetValue(s, out string? v) ? v : null;

    internal void SetRefTarget(int s, string? value)
    {
        if (value is null)
        {
            _refTargets?.Remove(s);
            return;
        }

        (_refTargets ??= [])[s] = value;
    }

    /// <summary>Sets the reference target of a root; the commit that follows reports the change through a new snapshot.</summary>
    internal void ChangeRefTarget(int root, string? value)
    {
        if (_kind[root] != (byte)NodeKind.ShadowRoot)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only a shadow root has a reference target.");
        }

        if (string.Equals(RefTargetOf(root), value, StringComparison.Ordinal))
        {
            return;
        }

        SetRefTarget(root, value);
        _dirty = true;
        _liveEpoch++; // the live view caches what reference targets resolve to
    }

    internal bool RootFlag(int s, int bit) => _kind[s] == (byte)NodeKind.ShadowRoot && (_dataOff[s] & bit) != 0;

    internal bool IsRootSlot(int s) => _kind[s] == (byte)NodeKind.ShadowRoot;

    internal int TreeRootOf(int s)
    {
        int x = s;
        int steps = 0;
        while (_parent[x] >= 0 && ++steps <= _count)
        {
            x = _parent[x];
        }

        return x;
    }

    internal bool IsSlotElement(int s) => _kind[s] == (byte)NodeKind.Element && _ns[s] == (byte)ElementNamespace.Html && _name[s] == _atomSlot;

    private static bool IsSlottable(NodeKind k) => k is NodeKind.Element or NodeKind.Text;

    private string AttrOrEmpty(int e, int atom)
    {
        int i = FindAttr(e, AttributeNamespace.None, atom);
        return i < 0 ? string.Empty : new string(_pool, _aOff[i], _aLen[i]);
    }

    // The slot name of a slot, or the slottable name of a slottable (DOM 4.2.2.1).
    private string SlotNameOf(int slot) => AttrOrEmpty(slot, _atomNameAttr);

    private string SlottableName(int s) => _kind[s] == (byte)NodeKind.Element ? AttrOrEmpty(s, _atomSlotAttr) : string.Empty;

    private Dictionary<string, int> SlotMap(int root)
    {
        _slotMaps ??= [];
        if (_slotMaps.TryGetValue(root, out Dictionary<string, int>? map))
        {
            return map;
        }

        map = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = NextPreorder(root, root); i >= 0; i = NextPreorder(i, root))
        {
            if (IsSlotElement(i))
            {
                map.TryAdd(SlotNameOf(i), i);
            }
        }

        _slotMaps[root] = map;
        return map;
    }

    private int NextPreorder(int i, int scope)
    {
        int c = _first[i];
        if (c >= 0)
        {
            return c;
        }

        while (i >= 0 && i != scope)
        {
            int n = _next[i];
            if (n >= 0)
            {
                return n;
            }

            i = _parent[i];
        }

        return -1;
    }

    /// <summary>DOM "find a slot" with the open flag unset.</summary>
    private int FindSlot(int slottable)
    {
        int p = _parent[slottable];
        if (p < 0)
        {
            return -1;
        }

        int shadow = RootOfHost(p);
        if (shadow < 0)
        {
            return -1;
        }

        if ((_dataOff[shadow] & ShadowBits.Manual) != 0)
        {
            return _manualOf is not null && _manualOf.TryGetValue(slottable, out int slot) && TreeRootOf(slot) == shadow ? slot : -1;
        }

        return SlotMap(shadow).TryGetValue(SlottableName(slottable), out int s) ? s : -1;
    }

    /// <summary>DOM "find slottables".</summary>
    private List<int> FindSlottables(int slot)
    {
        var result = new List<int>();
        int root = TreeRootOf(slot);
        if (_kind[root] != (byte)NodeKind.ShadowRoot)
        {
            return result;
        }

        int host = _owner[root];
        if (host < 0)
        {
            return result;
        }

        if ((_dataOff[root] & ShadowBits.Manual) != 0)
        {
            if (_manualLists is not null && _manualLists.TryGetValue(slot, out List<int>? nodes))
            {
                foreach (int n in nodes)
                {
                    if (n >= 0 && _parent[n] == host)
                    {
                        result.Add(n);
                    }
                }
            }

            return result;
        }

        string name = SlotNameOf(slot);
        if (!SlotMap(root).TryGetValue(name, out int first) || first != slot)
        {
            return result;
        }

        for (int c = _first[host]; c >= 0; c = _next[c])
        {
            if (IsSlottable((NodeKind)_kind[c]) && string.Equals(SlottableName(c), name, StringComparison.Ordinal))
            {
                result.Add(c);
            }
        }

        return result;
    }

    private void SignalSlot(int slot, bool fallback = false)
    {
        _txnSlots.Add(slot);
        if (fallback)
        {
            _txnFallback.Add(slot);
        }
        if (_quiet)
        {
            return;
        }

        if (_signalSet.Add(slot))
        {
            _signalSlots.Add(slot);
        }

        // DOM 4.2.2.5: signalling queues the mutation observer microtask, which is also where slotchange is fired.
        if (!_moQueued)
        {
            _moQueued = true;
            MutationObserverMicrotaskRequested?.Invoke();
        }
    }

    private int AssignedCount(int slot) => _assignedLists is not null && _assignedLists.TryGetValue(slot, out List<int>? l) ? l.Count : 0;

    /// <summary>DOM "assign slottables" for a slot.</summary>
    private void AssignSlottables(int slot)
    {
        List<int> now = FindSlottables(slot);
        List<int>? before = null;
        _assignedLists?.TryGetValue(slot, out before);
        bool same = before is null ? now.Count == 0 : before.Count == now.Count;
        if (same && before is not null)
        {
            for (int i = 0; i < now.Count; i++)
            {
                if (before[i] != now[i])
                {
                    same = false;
                    break;
                }
            }
        }

        if (same)
        {
            return;
        }

        _txnAssignedBase.TryAdd(slot, before is null ? [] : before.ToArray());
        SignalSlot(slot);
        _assignedOf ??= [];
        _assignedLists ??= [];
        if (before is not null)
        {
            foreach (int n in before)
            {
                if (_assignedOf.TryGetValue(n, out int s) && s == slot)
                {
                    _assignedOf.Remove(n);
                }
            }
        }

        if (now.Count == 0)
        {
            _assignedLists.Remove(slot);
        }
        else
        {
            _assignedLists[slot] = now;
            foreach (int n in now)
            {
                _assignedOf[n] = slot;
            }
        }
    }

    /// <summary>DOM "assign slottables for a tree".</summary>
    private void AssignForTree(int root)
    {
        _slotMaps?.Remove(root);
        for (int i = root; i >= 0; i = NextPreorder(i, root))
        {
            if (IsSlotElement(i))
            {
                AssignSlottables(i);
            }
        }
    }

    private void AssignSlot(int slottable)
    {
        int slot = FindSlot(slottable);
        if (slot >= 0)
        {
            AssignSlottables(slot);
        }
    }

    private bool SubtreeHasSlot(int node)
    {
        for (int i = node; i >= 0; i = NextPreorder(i, node))
        {
            if (IsSlotElement(i))
            {
                return true;
            }
        }

        return false;
    }

    // ---- hooks from the structure and attribute primitives ----

    // After node was linked under parent: the insert steps of DOM 4.2.3 that concern slots.
    private void OnLinked(int parent, int node)
    {
        // DOM 4.2.3 says "named" here; browsers (and the WPT imperative slot tests) also give a node back to the slot that still holds it
        // by manual assignment when it is put under the host again, so both modes assign on insertion.
        int r = RootOfHost(parent);
        if (r >= 0 && IsSlottable((NodeKind)_kind[node]))
        {
            AssignSlot(node);
        }

        if (IsSlotElement(parent) && _kind[TreeRootOf(parent)] == (byte)NodeKind.ShadowRoot && AssignedCount(parent) == 0)
        {
            SignalSlot(parent, true);
        }

        if (SubtreeHasSlot(node))
        {
            AssignForTree(TreeRootOf(node));
        }

        AssignNestedRoots(node);
    }

    // A subtree built without hooks (a parsed or cloned fragment) may hold hosts whose roots have never been assigned.
    private void AssignNestedRoots(int node)
    {
        var stack = new Stack<int>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            int r = RootOfHost(n);
            if (r >= 0)
            {
                AssignForTree(r);
                stack.Push(r);
            }

            for (int c = _first[n]; c >= 0; c = _next[c])
            {
                stack.Push(c);
            }
        }
    }

    // A slot outside any shadow tree takes manual assignments too, and the last shadow root can be released before the nodes it assigned.
    private bool HasShadowSlotState => _rootCount > 0 || _manualOf is { Count: > 0 } || _manualLists is { Count: > 0 } || _assignedOf is { Count: > 0 } || _assignedLists is { Count: > 0 };

    // Assignments are kept from both ends, so releasing either end clears the other: the slot number is used again, and a list still naming it
    // would hand the new node to a slot it was never assigned to.
    private void ForgetShadowSlot(int s)
    {
        if (_assignedOf is not null && _assignedOf.Remove(s, out int assigned) && _assignedLists!.TryGetValue(assigned, out List<int>? slotted))
        {
            slotted.Remove(s);
        }

        if (_assignedLists is not null && _assignedLists.Remove(s, out List<int>? children))
        {
            foreach (int n in children)
            {
                if (_assignedOf!.TryGetValue(n, out int of) && of == s)
                {
                    _assignedOf.Remove(n);
                }
            }
        }

        if (_manualOf is not null && _manualOf.Remove(s, out int holder) && _manualLists!.TryGetValue(holder, out List<int>? held))
        {
            held.Remove(s);
        }

        if (_manualLists is not null && _manualLists.Remove(s, out List<int>? named))
        {
            foreach (int n in named)
            {
                // A negative entry stands for a node now in another document, which remembers this list.
                if (n < 0)
                {
                    TokenOfEntry(n)?.Holders.Remove((this, s));
                }
                else if (_manualOf!.TryGetValue(n, out int of) && of == s)
                {
                    _manualOf.Remove(n);
                }
            }
        }

        _slotMaps?.Remove(s);
        _txnFlat.Remove(s);
        _txnSlots.Remove(s);
        _txnFallback.Remove(s);
        _txnAssignedBase.Remove(s);
        if (_signalSet.Remove(s))
        {
            _signalSlots.Remove(s);
        }
    }

    // After node was unlinked from parent: the remove steps.
    private void OnUnlinked(int parent, int node)
    {
        if (_assignedOf is not null && _assignedOf.TryGetValue(node, out int slot))
        {
            AssignSlottables(slot);
        }

        if (IsSlotElement(parent) && _kind[TreeRootOf(parent)] == (byte)NodeKind.ShadowRoot && AssignedCount(parent) == 0)
        {
            SignalSlot(parent, true);
        }

        if (SubtreeHasSlot(node))
        {
            AssignForTree(TreeRootOf(parent));
            AssignForTree(node);
        }
    }

    // After an attribute of e changed from oldValue to newValue (null: absent): the attribute change steps for slot and name.
    private void OnAttributeChanged(int e, int atom, string? oldValue, string? newValue)
    {
        if (atom == _atomNameAttr && IsSlotElement(e))
        {
            if ((oldValue ?? string.Empty) == (newValue ?? string.Empty))
            {
                return;
            }

            AssignForTree(TreeRootOf(e));
        }
        else if (atom == _atomSlotAttr)
        {
            if ((oldValue ?? string.Empty) == (newValue ?? string.Empty))
            {
                return;
            }

            if (_assignedOf is not null && _assignedOf.TryGetValue(e, out int slot))
            {
                AssignSlottables(slot);
            }

            AssignSlot(e);
        }
    }

    // ---- attach, assign ----

    internal static bool IsValidShadowHostName(string name) => name switch
    {
        "article" or "aside" or "blockquote" or "body" or "div" or "footer" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "header" or "main" or "nav" or "p" or "section" or "span" => true,
        _ => IsValidCustomName(name),
    };

    internal static bool IsValidCustomName(string name) => Dom.TreeBuilder.IsValidCustomElementName(name);

    internal MutableNode AttachShadowRoot(int e, ShadowRootInit init, bool declarative)
    {
        if (_kind[e] != (byte)NodeKind.Element || _ns[e] != (byte)ElementNamespace.Html)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "Only an HTML element can host a shadow root.");
        }

        if (init.CustomElementRegistryIsSet)
        {
            CeCheckRegistryArgument(init.CustomElementRegistry);
        }

        string name = _names.NameOf(_name[e]);
        if (!IsValidShadowHostName(name))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "<" + name + "> cannot host a shadow root.");
        }

        if ((IsValidCustomName(name) && CustomElementDisablesShadow is { } disables && disables(name)) || CeShadowDisabled(e))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "The custom element definition for <" + name + "> disables shadow roots.");
        }

        int existing = RootOfHost(e);
        if (existing >= 0)
        {
            // DOM 4.9: a host whose root came from declarative markup with the same mode keeps it, emptied and no longer declarative.
            bool existingClosed = (_dataOff[existing] & ShadowBits.Closed) != 0;
            if ((_dataOff[existing] & ShadowBits.Declarative) == 0 || existingClosed != (init.Mode == ShadowRootMode.Closed))
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The element already has a shadow root.");
            }

            RemoveShadowChildren(existing);
            if ((_flags[existing] & FLive) == 0)
            {
                throw new DomException(DomExceptionKind.StaleNode, "The shadow root was released while it was being emptied.");
            }

            _dataOff[existing] &= ~ShadowBits.Declarative;
            if (init.ReferenceTarget is not null)
            {
                SetRefTarget(existing, init.ReferenceTarget);
            }

            _dirty = true;
            return Make(existing);
        }

        // Nesting through shadow roots counts toward MaxDepth like any other nesting.
        if (ShadowIncludingDepth(e) + 1 > _opt.MaxDepth)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxDepth (" + _opt.MaxDepth + ") would be exceeded.");
        }

        int root = NewSlot(NodeKind.ShadowRoot, ElementNamespace.Html, 0);
        int bits = 0;
        if (init.Mode == ShadowRootMode.Closed)
        {
            bits |= ShadowBits.Closed;
        }

        if (init.DelegatesFocus)
        {
            bits |= ShadowBits.DelegatesFocus;
        }

        if (init.Clonable)
        {
            bits |= ShadowBits.Clonable;
        }

        if (init.Serializable)
        {
            bits |= ShadowBits.Serializable;
        }

        if (init.SlotAssignment == SlotAssignmentMode.Manual)
        {
            bits |= ShadowBits.Manual;
        }

        if (declarative)
        {
            bits |= ShadowBits.Declarative;
        }

        // DOM 4.9 "attach a shadow root": a precustomized or custom host makes its root available to its element internals.
        if (CeState(e) is CustomElementState.Precustomized or CustomElementState.Custom)
        {
            bits |= ShadowBits.AvailableToInternals;
        }

        _dataOff[root] = bits;
        if (init.CustomElementRegistryIsSet)
        {
            CeSetSel(root, RegSel.Of(init.CustomElementRegistry));
        }
        SetRefTarget(root, init.ReferenceTarget);

        // The root did not exist when the transaction began, so nodes put into it are not "attached" in the baseline.
        Rec(root);
        _owner[root] = e;
        _aux[e] = root;
        _aux[root] = e;
        _rootCount++;
        _txnRoots.Add(root);
        _txnFlat.Add(e);
        _height[e] = Math.Max(_height[e], 1);
        _dirty = true;

        // A host's light children now have a root to be slotted into (named mode); the new root has no slots yet, so there is nothing to assign.
        return Make(root);
    }

    // DOM 4.9 "attach a shadow root" on a declarative root: each child is removed in tree order, as any removal, with its record and steps.
    private void RemoveShadowChildren(int root)
    {
        if (MoOn)
        {
            MoPrecheck();
        }

        var children = new List<int>();
        for (int c = _first[root]; c >= 0; c = _next[c])
        {
            children.Add(c);
        }

        bool own = CeBegin(false);
        ScBeginDefer();
        try
        {
            foreach (int c in children)
            {
                if (_parent[c] == root)
                {
                    MoRemoveNode(c, false);
                }
            }
        }
        finally
        {
            ScEndDefer();
            CeEnd(own);
        }
    }

    // DOM 4.2.2.4 "assign": any slottables are accepted. A node of another document cannot be a child of this document's host yet, so the list keeps a
    // token entry for it (see ManualTransfer) that turns into a local index when the node is adopted here.
    internal void AssignManually(int slot, MutableNode[] nodes)
    {
        if (!IsSlotElement(slot))
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only a slot element can take manually assigned nodes.");
        }

        var owners = new MutableDocument[nodes.Length];
        var slots = new int[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsNull)
            {
                throw new ArgumentException("The node is the null node.", nameof(nodes));
            }

            owners[i] = nodes[i].Document!;
            slots[i] = owners[i].Check(nodes[i]);
            if (!IsSlottable((NodeKind)owners[i]._kind[slots[i]]))
            {
                throw new ArgumentException("Only an element or a text node can be assigned to a slot.", nameof(nodes));
            }
        }

        _manualOf ??= [];
        _manualLists ??= [];
        int[] oldList = _manualLists.TryGetValue(slot, out List<int>? previous) ? previous.ToArray() : [];
        if (_manualLists.TryGetValue(slot, out List<int>? old))
        {
            foreach (int n in old)
            {
                if (n < 0)
                {
                    TokenOfEntry(n)?.Holders.Remove((this, slot));
                }
                else if (_manualOf.TryGetValue(n, out int s) && s == slot)
                {
                    _manualOf.Remove(n);
                }
            }
        }

        var set = new List<int>();
        for (int i = 0; i < nodes.Length; i++)
        {
            int n = slots[i];
            if (!ReferenceEquals(owners[i], this))
            {
                ManualToken t = owners[i].TokenFor(n);
                int entry = EntryFor(t);
                if (!set.Contains(entry))
                {
                    set.Add(entry);
                    t.Holders.Add((this, slot));
                }

                continue;
            }

            if (!set.Contains(n))
            {
                set.Add(n);
            }
        }

        // DOM 4.2.2 "assign slottables for a tree" also runs for the tree of every slot that lost a node, since that slot may be elsewhere.
        List<int>? priorTrees = null;
        foreach (int n in set)
        {
            if (n < 0)
            {
                continue;
            }

            if (_manualOf.TryGetValue(n, out int prior) && _manualLists.TryGetValue(prior, out List<int>? pl))
            {
                pl.Remove(n);
                if (prior != slot)
                {
                    (priorTrees ??= []).Add(TreeRootOf(prior));
                }
            }

            _manualOf[n] = slot;
        }

        _manualLists[slot] = set;
        _dirty = true;
        _liveEpoch++; // the live view caches the manual lists
        int tree = TreeRootOf(slot);
        AssignForTree(tree);
        if (priorTrees is not null)
        {
            foreach (int t in priorTrees.Distinct())
            {
                if (t != tree)
                {
                    AssignForTree(t);
                }
            }
        }

        // Browsers fire slotchange on a slot whose manually assigned nodes changed even when none of them is a child of the host, so nothing was slotted
        // (WPT shadow-dom/imperative-slot-api-cross-shadow-root.html, which Chrome passes). DOM only signals when the assigned nodes change. The signal is
        // idempotent, so a slot already signalled by the tree run keeps its place in the order.
        if (!oldList.AsSpan().SequenceEqual(set.ToArray()))
        {
            SignalSlot(slot);
        }
    }

    // For a snapshot: slot index to the indices of its manually assigned nodes, for slots and nodes in the arena.
    internal Dictionary<int, int[]>? ManualAssignmentsFor(int[]? idx, Dictionary<int, int>? dict)
    {
        if (_manualLists is null || _manualLists.Count == 0)
        {
            return null;
        }

        var result = new Dictionary<int, int[]>();
        foreach ((int slot, List<int> nodes) in _manualLists)
        {
            int si = idx is not null ? idx[slot] : (dict!.TryGetValue(slot, out int v) ? v : -1);
            if (si < 0)
            {
                continue;
            }

            var list = new List<int>();
            foreach (int n in nodes)
            {
                if (n < 0)
                {
                    continue;
                }

                int ni = idx is not null ? idx[n] : (dict!.TryGetValue(n, out int w) ? w : -1);
                if (ni >= 0)
                {
                    list.Add(ni);
                }
            }

            if (list.Count > 0)
            {
                result[si] = [.. list];
            }
        }

        return result.Count == 0 ? null : result;
    }

    internal void InitializeShadowState()
    {
        int roots = 0;
        for (int i = 0; i < _count; i++)
        {
            if ((_flags[i] & FLive) != 0 && _kind[i] == (byte)NodeKind.ShadowRoot)
            {
                roots++;
            }
        }

        if (roots == 0)
        {
            return;
        }

        _rootCount = roots;
        _quiet = true;
        try
        {
            for (int i = 0; i < _count; i++)
            {
                if ((_flags[i] & FLive) != 0 && _kind[i] == (byte)NodeKind.ShadowRoot && _owner[i] >= 0)
                {
                    AssignForTree(i);
                }
            }
        }
        finally
        {
            _quiet = false;
            _txnSlots.Clear();
            _txnFlat.Clear();
            _txnFallback.Clear();
            _txnAssignedBase.Clear();
        }
    }

    // ---- reads ----

    internal int AssignedSlotOf(int s) => _assignedOf is not null && _assignedOf.TryGetValue(s, out int slot) ? slot : -1;

    internal List<MutableNode> AssignedNodesOf(int slot, bool flatten)
    {
        var result = new List<MutableNode>();
        if (!IsSlotElement(slot) || _kind[TreeRootOf(slot)] != (byte)NodeKind.ShadowRoot)
        {
            return result;
        }

        if (!flatten)
        {
            if (_assignedLists is not null && _assignedLists.TryGetValue(slot, out List<int>? l))
            {
                foreach (int n in l)
                {
                    result.Add(Make(n));
                }
            }

            return result;
        }

        // DOM "find flattened slottables", iteratively: a stack of (list, position) frames.
        var stack = new Stack<(List<int> Items, int Pos)>();
        stack.Push((SlottablesOrChildren(slot), 0));
        while (stack.Count > 0)
        {
            (List<int> items, int pos) = stack.Pop();
            if (pos >= items.Count)
            {
                continue;
            }

            stack.Push((items, pos + 1));
            int n = items[pos];
            if (IsSlotElement(n) && _kind[TreeRootOf(n)] == (byte)NodeKind.ShadowRoot)
            {
                stack.Push((SlottablesOrChildren(n), 0));
            }
            else
            {
                result.Add(Make(n));
            }
        }

        return result;
    }

    private List<int> SlottablesOrChildren(int slot)
    {
        if (_assignedLists is not null && _assignedLists.TryGetValue(slot, out List<int>? l) && l.Count > 0)
        {
            return l;
        }

        var kids = new List<int>();
        for (int c = _first[slot]; c >= 0; c = _next[c])
        {
            if (IsSlottable((NodeKind)_kind[c]))
            {
                kids.Add(c);
            }
        }

        return kids;
    }

    // ---- what a commit reports ----

    // The shadow related lists of the transaction being committed, as handles; clears the transaction's records.
    private readonly List<MutableNode> _tsFlat = [];
    private readonly List<MutableNode> _tsSlots = [];
    private readonly List<MutableNode> _tsRoots = [];
    private readonly HashSet<int> _tsSeen = [];

    private (IReadOnlyList<MutableNode> Flat, IReadOnlyList<MutableNode> Slots, IReadOnlyList<MutableNode> Roots) TakeShadowTxn(IReadOnlyList<MutableNode> childListChanged)
    {
        // The work lists are kept between commits (nothing here calls user code); what is returned is exact-size arrays.
        List<MutableNode> flat = _tsFlat;
        HashSet<int> seen = _tsSeen;
        flat.Clear();
        seen.Clear();
        void AddFlat(int s)
        {
            if (s >= 0 && (_flags[s] & FLive) != 0 && seen.Add(s))
            {
                flat.Add(Make(s));
            }
        }

        for (int ci = 0; ci < childListChanged.Count; ci++)
        {
            MutableNode p = childListChanged[ci];
            int s = p.Slot;
            if (s < 0 || !Alive(p.Key))
            {
                continue;
            }

            if (_kind[s] == (byte)NodeKind.ShadowRoot)
            {
                AddFlat(_owner[s]);
            }
            else if (RootOfHost(s) >= 0 || (IsSlotElement(s) && AssignedCount(s) > 0))
            {
                // Light children of a host and fallback content of a filled slot are not in the flat tree; slot assignment reports the rest.
                continue;
            }
            else
            {
                AddFlat(s);
            }
        }

        foreach (int s in _txnFlat)
        {
            AddFlat(s);
        }

        List<MutableNode> slots = _tsSlots;
        slots.Clear();
        foreach (int s in _txnSlots)
        {
            // A slot is a flat-tree change when its assigned nodes differ from the start of the transaction, or when it is unfilled and its
            // fallback content changed. A slot given nodes and then back its old ones (or assigned the same nodes) is not.
            if (_txnFallback.Contains(s) && AssignedCount(s) == 0)
            {
                AddFlat(s);
            }
            else if (!_txnAssignedBase.TryGetValue(s, out int[]? baseline) || !AssignedEquals(s, baseline))
            {
                AddFlat(s);
            }

            if ((_flags[s] & FLive) != 0)
            {
                slots.Add(Make(s));
            }
        }

        List<MutableNode> roots = _tsRoots;
        roots.Clear();
        foreach (int r in _txnRoots)
        {
            if ((_flags[r] & FLive) != 0)
            {
                roots.Add(Make(r));
            }
        }

        _txnFlat.Clear();
        _txnSlots.Clear();
        _txnFallback.Clear();
        _txnAssignedBase.Clear();
        _txnRoots.Clear();
        return (TakeAll(flat), TakeAll(slots), TakeAll(roots));
    }

    private bool AssignedEquals(int slot, int[] baseline)
    {
        if (_assignedLists is null || !_assignedLists.TryGetValue(slot, out List<int>? now))
        {
            return baseline.Length == 0;
        }

        if (now.Count != baseline.Length)
        {
            return false;
        }

        for (int i = 0; i < baseline.Length; i++)
        {
            if (now[i] != baseline[i])
            {
                return false;
            }
        }

        return true;
    }
}
