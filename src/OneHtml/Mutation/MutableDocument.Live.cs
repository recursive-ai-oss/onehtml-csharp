using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>What <c>:defined</c> and <c>:state()</c> ask the host about a custom element of a live tree.</summary>
public interface ICustomElementStates
{
    /// <summary>Whether <c>:defined</c> matches the element: true for built-in elements, and for custom elements that have been upgraded (or never will be).</summary>
    /// <param name="element">An element of the document.</param>
    bool IsDefined(MutableNode element);

    /// <summary>Whether the element's custom state set contains <paramref name="state"/> (<c>:state(state)</c>).</summary>
    /// <param name="element">An element of the document.</param>
    /// <param name="state">The state name as written in the selector.</param>
    bool HasState(MutableNode element, string state);
}

public sealed partial class MutableDocument
{
    private Arena? _liveArena;
    private Document? _liveDoc;
    private long _liveTreeVersion = -1;
    private int _liveCount = -1;
    private int _liveEpoch;
    private int _liveSeenEpoch = -1;
    private long _structVersion;
    private InteractionState? _liveState;
    private SelectorMatchOptions? _liveOptions;
    private ICustomElementProbe? _probe;
    private ICustomElementStates? _customStates;
    private readonly Dictionary<string, SelectorList> _selectorCache = new(StringComparer.Ordinal);
    private Dictionary<int, Dictionary<string, List<int>>>? _idIndexes;

    private MutableNode _hover;
    private MutableNode _active;
    private MutableNode _target;
    private MutableNode _targetCurrent;
    private List<MutableNode>? _targetCurrentSet;
    private HashSet<int>? _targetCurrentSlots;
    private bool _focusVisible = true;
    // Form state the host or an activation set, two bits per FormStateKind (as FormStateOverrides packs it): 0 none, 1 true, 2 false.
    private Dictionary<ulong, uint>? _formStates;
    private FormStateOverrides? _formOverrides;

    private const int SelectorCacheLimit = 512;

    // ---- host-fed state ----

    /// <summary>
    /// The element the pointer is over; it and its ancestors match <c>:hover</c> in queries on the live tree. Default the null node. Set by the
    /// host (the library sees no pointer). A released node reads as none.
    /// </summary>
    /// <exception cref="DomException">The node belongs to another document (<see cref="DomExceptionKind.WrongDocument"/>).</exception>
    public MutableNode HoverElement
    {
        get => _hover;
        set => _hover = CheckOwn(value);
    }

    /// <summary>The element being activated; it and its ancestors match <c>:active</c>. Default the null node. Set by the host.</summary>
    /// <exception cref="DomException">The node belongs to another document.</exception>
    public MutableNode ActiveElement
    {
        get => _active;
        set => _active = CheckOwn(value);
    }

    /// <summary>The element the URL fragment names; it matches <c>:target</c> and its ancestors <c>:target-within</c>. Default the null node. Set by the host.</summary>
    /// <exception cref="DomException">The node belongs to another document.</exception>
    public MutableNode TargetElement
    {
        get => _target;
        set => _target = CheckOwn(value);
    }

    /// <summary>
    /// The scroll target whose scroll marker is the active one (CSS Overflow 5 section 3.3.1); it matches <c>:target-current</c>, and so does its
    /// <c>::scroll-marker</c> in a rule such as <c>::scroll-marker:target-current</c>. Default the null node. Set by the host, which does the scrolling.
    /// </summary>
    /// <exception cref="DomException">The node belongs to another document.</exception>
    public MutableNode TargetCurrentElement
    {
        get => _targetCurrent;
        set => _targetCurrent = CheckOwn(value);
    }

    /// <summary>
    /// Adds an element to, or removes it from, the set of current scroll targets: one per scroll marker group when a page has several (CSS Overflow 5 section 3.3.1).
    /// Every member matches <c>:target-current</c> in queries on the live tree, like <see cref="TargetCurrentElement"/>, which stays as the one-element case.
    /// Adding a member twice, or removing a node that is not in the set, changes nothing. A released node leaves the set by itself. Set by the host.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="current">True to add it, false to remove it.</param>
    /// <exception cref="DomException">The node belongs to another document. The null node is ignored.</exception>
    public void SetTargetCurrent(MutableNode element, bool current)
    {
        MutableNode n = CheckOwn(element);
        if (n.IsNull)
        {
            return;
        }

        _targetCurrentSet ??= [];
        int at = _targetCurrentSet.FindIndex(x => x.Key == n.Key);
        if (current && at < 0)
        {
            _targetCurrentSet.Add(n);
        }
        else if (!current && at >= 0)
        {
            _targetCurrentSet.RemoveAt(at);
        }
    }

    /// <summary>Removes every element from the set of current scroll targets (see <see cref="SetTargetCurrent"/>); <see cref="TargetCurrentElement"/> is not touched.</summary>
    public void ClearTargetCurrent() => _targetCurrentSet?.Clear();

    /// <summary>The members of the set of current scroll targets (see <see cref="SetTargetCurrent"/>) that are still alive, in the order they were added. Builds a new list.</summary>
    public IReadOnlyList<MutableNode> TargetCurrentElements
    {
        get
        {
            var list = new List<MutableNode>();
            if (_targetCurrentSet is not null)
            {
                foreach (MutableNode n in _targetCurrentSet)
                {
                    if (Alive(n.Key))
                    {
                        list.Add(n);
                    }
                }
            }

            return list;
        }
    }

    /// <summary>
    /// Whether the focused element matches <c>:focus-visible</c> (focus that came from the keyboard or from script). The focused element
    /// itself is the one the focus helpers keep (<c>Focus.FocusedElement</c>). Default <see langword="true"/>, as for focus moved by script.
    /// </summary>
    public bool FocusVisible
    {
        get => _focusVisible;
        set => _focusVisible = value;
    }

    /// <summary>
    /// The host's answer to <c>:defined</c> and <c>:state()</c> in queries on the live tree. With none (the default) the document's own custom
    /// element registry state answers, so a live query agrees with the same query on a snapshot of the document.
    /// </summary>
    public ICustomElementStates? CustomElementStates
    {
        get => _customStates;
        set
        {
            _customStates = value;
            _probe = value is null ? new DocumentProbe(this) : new CustomProbe(this, value);
        }
    }

    /// <summary>
    /// Sets the checkedness of an <c>input</c> checkbox or radio button, or the selectedness of an <c>option</c>, to a value that no longer follows the
    /// <c>checked</c> or <c>selected</c> attribute: the element's dirty checkedness flag is set (HTML 4.10.5.4). <see langword="null"/> clears the
    /// flag and goes back to the attribute. The state lives until cleared, the element is released or <see cref="ClearFormStateOverrides"/> runs.
    /// This sets the one element only; <see cref="MutableNode.Checked"/> also unchecks the rest of a radio group.
    /// </summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="value">The checkedness, or null to read the attribute.</param>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public void SetCheckedOverride(MutableNode element, bool? value)
    {
        SetFormState(element, FormStateKind.Checked, value);
        SetDirtyChecked(element, value is not null);
    }

    /// <summary>Overrides what the attributes and ancestor fieldsets say about whether an element is disabled; null reads them again.</summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="value">The disabledness, or null.</param>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public void SetDisabledOverride(MutableNode element, bool? value) => SetFormState(element, FormStateKind.Disabled, value);

    /// <summary>Overrides the <c>indeterminate</c> property of an element for <c>:indeterminate</c>; null reads the attributes again.</summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="value">The property value, or null.</param>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public void SetIndeterminateOverride(MutableNode element, bool? value) => SetFormState(element, FormStateKind.Indeterminate, value);

    /// <summary>Drops every form state override, host-fed validity, interaction, popover, modal and fullscreen state, and every dirty flag.</summary>
    public void ClearFormStateOverrides()
    {
        if (_formStates is not null)
        {
            foreach ((ulong key, uint flags) in _formStates)
            {
                for (var kind = FormStateKind.PopoverOpen; kind <= FormStateKind.Fullscreen; kind++)
                {
                    if (IsTopLayer(kind) && DecodeForm(flags, kind) is true)
                    {
                        NoteTopLayerChange(key, kind, false);
                    }
                }

                NoteFormChange(key);
            }
        }

        _formStates = null;
        ForgetFormOverrides();
        _formDirty = null;
        _formValues = null;
        _endsOnRemoval?.Clear();
    }

    /// <summary>
    /// One piece of form state of an element: the dirty-checkedness-aware checkedness, a disabled or indeterminate override, the validity and
    /// user-interacted flag the host fed, or the popover, modal and fullscreen state the host fed. Null means no state is set, so the attributes (or the default) apply.
    /// </summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="kind">Which state.</param>
    /// <returns>The state, or null.</returns>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    public bool? GetFormState(MutableNode element, FormStateKind kind)
    {
        Check(element);
        return _formStates is not null && _formStates.TryGetValue(element.Key, out uint f) ? DecodeForm(f, kind) : null;
    }

    /// <summary>
    /// Sets one piece of form state of an element, literally (nothing else changes with it), and records the change for
    /// <see cref="TakeFormStateChanges"/>. For <see cref="FormStateKind.Valid"/> and <see cref="FormStateKind.UserInteracted"/> this is how the host reports constraint
    /// validation and user edits; for <see cref="FormStateKind.PopoverOpen"/>, <see cref="FormStateKind.Modal"/> and <see cref="FormStateKind.Fullscreen"/>, the top layer.
    /// The document ends these three itself when the element or an ancestor of it is removed
    /// (<see cref="MutableNode.MoveBefore"/> keeps them); setting one to false after that changes nothing.
    /// </summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="kind">Which state.</param>
    /// <param name="value">The value, or null to clear it.</param>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public void SetFormState(MutableNode element, FormStateKind kind, bool? value)
    {
        int s = Check(element);
        if (_kind[s] != (byte)NodeKind.Element)
        {
            throw new ArgumentException("The node is not an element.", nameof(element));
        }

        if (kind == FormStateKind.Value)
        {
            if (value is not null)
            {
                throw new ArgumentException("A value is text: set MutableNode.Value.", nameof(value));
            }

            SetFormValue(element, null);
            return;
        }

        SetFormFlag(element.Key, kind, value);
    }

    internal bool HasFormStates => _formStates is { Count: > 0 };

    private void SetFormFlag(ulong key, FormStateKind kind, bool? value)
    {
        uint cur = 0;
        _formStates?.TryGetValue(key, out cur);
        uint now = FormStateOverrides.Encode(cur, kind, value);
        if (now == cur)
        {
            return;
        }

        // What removal has ended is not set, so a host that also ends it itself changes nothing.
        if (value is false && _endedAt is not null && DecodeForm(cur, kind) is null && _endedAt.ContainsKey((key, kind)))
        {
            return;
        }

        if (now == 0)
        {
            _formStates!.Remove(key);
        }
        else
        {
            (_formStates ??= [])[key] = now;
        }

        if (IsTopLayer(kind) && (value is true) != (DecodeForm(cur, kind) is true))
        {
            NoteTopLayerChange(key, kind, value is true);
        }

        if (IsTopLayer(kind))
        {
            NoteEndable(key, kind, value is true);
        }

        ForgetFormOverrides();
        NoteFormChange(key);
    }

    private static bool? DecodeForm(uint flags, FormStateKind kind) => FormStateOverrides.Decode(flags, kind);

    // The state of an element for the code that reads it (activation, focusability): the override, or null.
    internal bool? FormFlag(MutableNode element, FormStateKind kind) =>
        _formStates is not null && _formStates.TryGetValue(element.Key, out uint f) ? DecodeForm(f, kind) : null;

    private MutableNode CheckOwn(MutableNode node)
    {
        if (!node.IsNull && !ReferenceEquals(node.Document, this))
        {
            throw new DomException(DomExceptionKind.WrongDocument, "The node belongs to another document.");
        }

        return node;
    }

    // ---- the live view ----

    internal int LiveDocumentElementSlot()
    {
        for (int c = _first[0]; c >= 0; c = _next[c])
        {
            if (_kind[c] == (byte)NodeKind.Element)
            {
                return c;
            }
        }

        return -1;
    }

    internal int LiveDoctypeSlot()
    {
        for (int c = _first[0]; c >= 0; c = _next[c])
        {
            if (_kind[c] == (byte)NodeKind.DocumentType)
            {
                return c;
            }
        }

        return -1;
    }

    /// <summary>
    /// The working tree as a <see cref="Document"/> whose columns are the tree's own, indexed by slot. Matching and the node read API run on it
    /// unchanged; nothing is copied. Its side tables (sibling positions, id table, slot assignments) are dropped whenever the tree changed since
    /// they were built, so they are rebuilt only for the selectors that need them.
    /// </summary>
    internal Document LiveDocument()
    {
        Arena a = _liveArena ??= new Arena();
        a.Count = _count;
        a.Kind = _kind;
        a.Ns = _ns;
        a.Flags = _flags;
        a.Name = _name;
        a.Parent = _parent;
        a.First = _first;
        a.Last = _last;
        a.Next = _next;
        a.Prev = _prev;
        a.AttrStart = _attrStart;
        a.AttrCount = _attrCount;
        a.DataOff = _dataOff;
        a.DataLen = _dataLen;
        a.Aux = _aux;
        a.AName = _aName;
        a.AFlags = _aFlags;
        a.AValOff = _aOff;
        a.AValLen = _aLen;
        a.AttrTotal = _attrLen;
        // Namespaces beyond the three of the parser: the columns exist only once a document has used one, and the arena reads them as they are.
        a.NodeUri = _uriOf;
        a.NodePrefix = _pfxOf;
        a.AttrUri = _aUri;
        a.AttrPrefix = _aPfx;
        a.Uris = UrisForArena();
        a.Side = _pool;
        // Reference targets are read by the node read API (the form owner, labels, ID references), so the live arena shares the table.
        a.RefTargets = _refTargets;
        a.SideLen = _poolLen;
        (string livePublicId, string liveSystemId) = DocumentDoctypeIds();
        Document d = _liveDoc ??= new Document(a, _names, s_emptySource, _mode, _kind[0] == (byte)NodeKind.DocumentFragment, -1, -1, livePublicId, liveSystemId, [])
        {
            ScriptingEnabled = _scripting,
            LiveOwner = this,
        };
        if (_liveTreeVersion != _treeVersion || _liveCount != _count || _liveSeenEpoch != _liveEpoch)
        {
            d.ResetLiveTables();
            // The state overrides are by slot and stay; what they worked out from the tree (radio group counts) does not.
            _formOverrides?.ForgetTreeFacts();
            d.ManualSlotAssignments = _manualLists is { Count: > 0 } ? LiveManualAssignments() : null;
            _liveTreeVersion = _treeVersion;
            _liveCount = _count;
            _liveSeenEpoch = _liveEpoch;
        }

        return d;
    }

    private Dictionary<int, int[]> LiveManualAssignments()
    {
        var result = new Dictionary<int, int[]>();
        foreach ((int slot, List<int> nodes) in _manualLists!)
        {
            if (nodes.Exists(n => n >= 0))
            {
                result[slot] = [.. nodes.FindAll(n => n >= 0)];
            }
        }

        return result;
    }

    private string?[]? _urisArray;

    // The URI table as the arena wants it (a copy that grows when the table does); null while no namespace was used.
    private string?[]? UrisForArena()
    {
        if (_uris.Count <= 1)
        {
            return null;
        }

        if (_urisArray is null || _urisArray.Length != _uris.Count)
        {
            _urisArray = _uris.ToArray();
        }

        return _urisArray;
    }

    // The identifiers of the document's doctype child (the parser records them on the document as it reads the token).
    private (string Public, string System) DocumentDoctypeIds()
    {
        for (int c = _first[0]; c >= 0; c = _next[c])
        {
            if (_kind[c] == (byte)NodeKind.DocumentType)
            {
                return DoctypeIdsOf(c);
            }
        }

        return (_publicId, _systemId);
    }

    internal Node LiveNode(MutableNode node) => new(LiveDocument(), Check(node));

    internal bool HasShadowRoots => _rootCount > 0;

    /// <summary>The options a query on the live tree runs with: the host-fed interaction state and the custom element probe.</summary>
    internal SelectorMatchOptions LiveOptions(Node scope)
    {
        _liveState ??= new InteractionState();
        MutableNode focus = RecursiveAI.OneHtml.Events.Focus.FocusedElement(this);
        _liveState.Set(
            focus.IsNull ? default : new Node(_liveDoc!, focus.Slot),
            _focusVisible,
            LiveHandle(_hover),
            default,
            LiveHandle(_active),
            default,
            LiveHandle(_target),
            LiveHandle(_targetCurrent));
        if (_targetCurrentSet is { Count: > 0 })
        {
            _targetCurrentSlots ??= [];
            _targetCurrentSlots.Clear();
            _targetCurrentSet.RemoveAll(x => !Alive(x.Key));
            foreach (MutableNode n in _targetCurrentSet)
            {
                _targetCurrentSlots.Add(n.Slot);
            }

            _liveState.SetCurrentIndices(_targetCurrentSlots);
        }
        else
        {
            _liveState.SetCurrentIndices(null);
        }

        FormStateOverrides? form = null;
        if (_formStates is { Count: > 0 })
        {
            form = _formOverrides ??= BuildFormOverrides();
        }

        _liveState.SetForm(form);
        SelectorMatchOptions o = _liveOptions ??= new SelectorMatchOptions { State = _liveState };
        o.ScopeOverride = scope;
        o.Custom = _probe ??= new DocumentProbe(this);
        return o;
    }

    private Node LiveHandle(MutableNode n) => n.IsNull || !Alive(n.Key) ? default : new Node(_liveDoc!, n.Slot);

    private FormStateOverrides BuildFormOverrides() => BuildFormOverrides(_liveDoc!, null);

    // The overrides as a document's nodes see them: through a snapshot's map when one is given, else by slot on the live view.
    internal FormStateOverrides BuildFormOverrides(Document doc, WorkingSnapshot? via)
    {
        var changes = new List<FormStateChange>();
        foreach (KeyValuePair<ulong, uint> kv in _formStates!)
        {
            if (!Alive(kv.Key))
            {
                continue;
            }

            int index = via is null ? (int)(uint)kv.Key : via.IndexOf(kv.Key);
            if (index < 0)
            {
                continue;
            }

            var n = new Node(doc, index);
            for (int k = 0; k <= (int)FormStateKind.Fullscreen; k++)
            {
                if (k == (int)FormStateKind.Value)
                {
                    continue; // carried as text below
                }

                if (DecodeForm(kv.Value, (FormStateKind)k) is { } v)
                {
                    changes.Add(new FormStateChange(n, (FormStateKind)k, v));
                }
            }

            if (_formValues is not null && _formValues.TryGetValue(kv.Key, out string? text))
            {
                changes.Add(FormStateChange.InputValue(n, text));
            }
        }

        return FormStateOverrides.Empty.With(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
    }

    // The default: the document's own element states (HTML 4.13.5 custom element state, ElementInternals states), as a snapshot's facts carry them.
    private sealed class DocumentProbe(MutableDocument doc) : ICustomElementProbe
    {
        public bool IsDefined(Node element) => doc.CeIsDefined(doc.Make(element.Index));

        public bool HasCustomState(Node element, string state) => doc.CeHasStateSlot(element.Index, state);
    }

    private sealed class CustomProbe(MutableDocument doc, ICustomElementStates states) : ICustomElementProbe
    {
        public bool IsDefined(Node element) => states.IsDefined(doc.Make(element.Index));

        public bool HasCustomState(Node element, string state) => states.HasState(doc.Make(element.Index), state);
    }

    // ---- compiled selector cache ----

    /// <summary>The compiled list for a selector string; the last few hundred distinct strings are kept. A bad string is a <see cref="DomExceptionKind.SyntaxError"/>.</summary>
    internal SelectorList CompileSelector(string selectors)
    {
        ArgumentNullException.ThrowIfNull(selectors);
        if (_selectorCache.TryGetValue(selectors, out SelectorList? list))
        {
            return list;
        }

        try
        {
            list = SelectorList.Parse(selectors);
        }
        catch (SelectorSyntaxException e)
        {
            throw new DomException(DomExceptionKind.SyntaxError, "'" + (selectors.Length > 64 ? selectors[..64] + "…" : selectors) + "' is not a valid selector: " + e.Message);
        }

        if (_selectorCache.Count >= SelectorCacheLimit)
        {
            _selectorCache.Clear();
        }

        _selectorCache[selectors] = list;
        return list;
    }

    // ---- id table per tree scope ----

    private int RootOf(int s)
    {
        while (_parent[s] >= 0)
        {
            s = _parent[s];
        }

        return s;
    }

    private string? IdOf(int e)
    {
        int i = FindAttr(e, AttributeNamespace.None, N.Id);
        return i < 0 || _aLen[i] == 0 ? null : new string(_pool, _aOff[i], _aLen[i]);
    }

    private Dictionary<string, List<int>> IdMapFor(int root)
    {
        _idIndexes ??= [];
        if (_idIndexes.TryGetValue(root, out Dictionary<string, List<int>>? map))
        {
            return map;
        }

        map = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (int c = _first[root]; c >= 0; c = _next[c])
        {
            IdWalk(map, c, add: true);
        }

        _idIndexes[root] = map;
        return map;
    }

    // Adds or removes every element id in the subtree at n (not crossing into template content or shadow roots, which are other tree scopes).
    private void IdWalk(Dictionary<string, List<int>> map, int n, bool add)
    {
        int x = n;
        while (x >= 0)
        {
            if (_kind[x] == (byte)NodeKind.Element && IdOf(x) is { } id)
            {
                if (add)
                {
                    if (!map.TryGetValue(id, out List<int>? list))
                    {
                        map[id] = list = new List<int>(1);
                    }

                    list.Add(x);
                }
                else if (map.TryGetValue(id, out List<int>? list))
                {
                    list.Remove(x);
                    if (list.Count == 0)
                    {
                        map.Remove(id);
                    }
                }
            }

            if (_first[x] >= 0)
            {
                x = _first[x];
                continue;
            }

            while (x >= 0 && x != n && _next[x] < 0)
            {
                x = _parent[x];
            }

            x = x < 0 || x == n ? -1 : _next[x];
        }
    }

    // n was just linked: its own id table (it was a tree root) is gone, and the tree it joined, if indexed, learns its ids.
    private void IdLinked(int n)
    {
        _idIndexes!.Remove(n);
        int root = RootOf(n);
        if (root != n && _idIndexes.TryGetValue(root, out Dictionary<string, List<int>>? map))
        {
            IdWalk(map, n, add: true);
        }
    }

    // n is about to be unlinked from oldParent.
    private void IdUnlinking(int oldParent, int n)
    {
        int root = RootOf(oldParent);
        if (_idIndexes!.TryGetValue(root, out Dictionary<string, List<int>>? map))
        {
            IdWalk(map, n, add: false);
        }
    }

    // The id attribute of e is about to change from oldId to newId (null: none).
    private void IdChanging(int e, string? oldId, string? newId)
    {
        int root = RootOf(e);
        if (!_idIndexes!.TryGetValue(root, out Dictionary<string, List<int>>? map))
        {
            return;
        }

        if (oldId is not null && map.TryGetValue(oldId, out List<int>? old))
        {
            old.Remove(e);
            if (old.Count == 0)
            {
                map.Remove(oldId);
            }
        }

        if (newId is not null)
        {
            if (!map.TryGetValue(newId, out List<int>? list))
            {
                map[newId] = list = new List<int>(1);
            }

            list.Add(e);
        }
    }

    /// <summary>The slot of the one element with this id in the tree scope at <paramref name="root"/>, -1 for none, -2 when several have it.</summary>
    internal int LiveIdCandidate(int root, string id)
    {
        if (id.Length == 0)
        {
            return -1;
        }

        if (!IdMapFor(root).TryGetValue(id, out List<int>? list))
        {
            return -1;
        }

        return list.Count == 1 ? list[0] : -2;
    }

    internal int FirstElementWithId(int root, string id)
    {
        if (id.Length == 0 || !IdMapFor(root).TryGetValue(id, out List<int>? list))
        {
            return -1;
        }

        int best = list[0];
        for (int i = 1; i < list.Count; i++)
        {
            if (PrecedesInTree(list[i], best))
            {
                best = list[i];
            }
        }

        return best;
    }

    // Whether a comes before b in tree order; both are in the same tree.
    private bool PrecedesInTree(int a, int b)
    {
        int da = 0;
        for (int x = a; _parent[x] >= 0; x = _parent[x])
        {
            da++;
        }

        int db = 0;
        for (int x = b; _parent[x] >= 0; x = _parent[x])
        {
            db++;
        }

        int da0 = da;
        int db0 = db;
        int ua = a;
        int ub = b;
        while (da > db)
        {
            ua = _parent[ua];
            da--;
        }

        while (db > da)
        {
            ub = _parent[ub];
            db--;
        }

        if (ua == ub)
        {
            // One is an ancestor of the other (or they are the same): the ancestor comes first.
            return db0 > da0;
        }

        while (_parent[ua] != _parent[ub])
        {
            ua = _parent[ua];
            ub = _parent[ub];
        }

        for (int x = ua; x >= 0; x = _next[x])
        {
            if (x == ub)
            {
                return true;
            }
        }

        return false;
    }
}
