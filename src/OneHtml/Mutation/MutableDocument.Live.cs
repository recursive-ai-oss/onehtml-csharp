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
    private bool _focusVisible = true;
    private Dictionary<ulong, (bool? Checked, bool? Disabled, bool? Indeterminate)>? _formStates;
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
    /// Overrides what the attributes say about an element's checkedness for <c>:checked</c> (and the radio group rules that follow from it); null
    /// goes back to the attribute. The override lives until set to null, the element is released or <see cref="ClearFormStateOverrides"/> runs.
    /// </summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="value">The checkedness, or null to read the attribute.</param>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public void SetCheckedOverride(MutableNode element, bool? value) => SetForm(element, value, 0);

    /// <summary>Overrides what the attributes and ancestor fieldsets say about whether an element is disabled; null reads them again.</summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="value">The disabledness, or null.</param>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public void SetDisabledOverride(MutableNode element, bool? value) => SetForm(element, value, 1);

    /// <summary>Overrides the <c>indeterminate</c> property of an element for <c>:indeterminate</c>; null reads the attributes again.</summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="value">The property value, or null.</param>
    /// <exception cref="DomException">The element is stale or belongs to another document.</exception>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public void SetIndeterminateOverride(MutableNode element, bool? value) => SetForm(element, value, 2);

    /// <summary>Drops every form state override.</summary>
    public void ClearFormStateOverrides()
    {
        _formStates = null;
        _formOverrides = null;
    }

    private void SetForm(MutableNode element, bool? value, int which)
    {
        int s = Check(element);
        if (_kind[s] != (byte)NodeKind.Element)
        {
            throw new ArgumentException("The node is not an element.", nameof(element));
        }

        _formStates ??= [];
        _formStates.TryGetValue(element.Key, out (bool? Checked, bool? Disabled, bool? Indeterminate) cur);
        cur = which switch
        {
            0 => (value, cur.Disabled, cur.Indeterminate),
            1 => (cur.Checked, value, cur.Indeterminate),
            _ => (cur.Checked, cur.Disabled, value),
        };
        if (cur.Checked is null && cur.Disabled is null && cur.Indeterminate is null)
        {
            _formStates.Remove(element.Key);
        }
        else
        {
            _formStates[element.Key] = cur;
        }

        _formOverrides = null;
    }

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
            if (nodes.Count > 0)
            {
                result[slot] = [.. nodes];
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
            LiveHandle(_target));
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

    private FormStateOverrides BuildFormOverrides()
    {
        var changes = new List<FormStateChange>();
        foreach (KeyValuePair<ulong, (bool? Checked, bool? Disabled, bool? Indeterminate)> kv in _formStates!)
        {
            if (!Alive(kv.Key))
            {
                continue;
            }

            var n = new Node(_liveDoc!, (int)(uint)kv.Key);
            if (kv.Value.Checked is { } c)
            {
                changes.Add(FormStateChange.Checked(n, c));
            }

            if (kv.Value.Disabled is { } d)
            {
                changes.Add(FormStateChange.Disabled(n, d));
            }

            if (kv.Value.Indeterminate is { } i)
            {
                changes.Add(FormStateChange.Indeterminate(n, i));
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
