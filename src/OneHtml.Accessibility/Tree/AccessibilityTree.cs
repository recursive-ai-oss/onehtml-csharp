using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility.Aria;
using RecursiveAI.OneHtml.Accessibility.Rendered;
using RecursiveAI.OneHtml.Accessibility.Tree;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Locators;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Accessibility;

/// <summary>
/// The accessibility tree of a document under a style context: the objects a browser exposes to assistive technology, with
/// roles, accessible names and descriptions, states, relations, focus and hidden status. Built eagerly; immutable and safe to
/// read from any number of threads afterwards.
/// </summary>
public sealed partial class AccessibilityTree
{
    private Chunked<AxNode?> _byDom;
    private readonly bool _patched;
    private System.Collections.Concurrent.ConcurrentDictionary<int, AxNode>? _wrapped;
    private readonly object _lazyLock = new();
    private IReadOnlyList<AxNode>? _nodes;
    private IReadOnlyList<AxNode>? _focusOrder;
    private IReadOnlyList<AxDiagnostic>? _diagnostics;
    private readonly HiddenMap _hidden;
    private readonly RoleMap _roles;
    private readonly OwnsMap _owns;
    private readonly Lazy<LocatorGenerator> _locators;
    private DependencyIndex? _deps;

    internal AccessibilityTree(Document document, DocumentStyles styles, AccessibilityOptions options, HiddenMap hidden, RoleMap roles, OwnsMap owns)
    {
        _owns = owns;
        Document = document;
        Styles = styles;
        Options = options;
        _hidden = hidden;
        _roles = roles;
        _byDom = new Chunked<AxNode?>(document.NodeCount);
        _locators = new Lazy<LocatorGenerator>(() => new LocatorGenerator(document), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>
    /// A tree made by patching an earlier one: its node slots start as the earlier tree's nodes, which are wrapped into nodes of this tree
    /// when they are first asked for, and the lists of all nodes, the focus order and the findings are worked out when first read.
    /// </summary>
    internal AccessibilityTree(Document document, DocumentStyles styles, AccessibilityOptions options, HiddenMap hidden, RoleMap roles, OwnsMap owns, Chunked<AxNode?> byDom)
        : this(document, styles, options, hidden, roles, owns, byDom, true)
    {
    }

    private AccessibilityTree(Document document, DocumentStyles styles, AccessibilityOptions options, HiddenMap hidden, RoleMap roles, OwnsMap owns, Chunked<AxNode?> byDom, bool patched)
    {
        _owns = owns;
        Document = document;
        Styles = styles;
        Options = options;
        _hidden = hidden;
        _roles = roles;
        _byDom = byDom;
        _patched = patched;
        _wrapped = patched ? new() : null;
        _locators = new Lazy<LocatorGenerator>(() => new LocatorGenerator(document), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>What a later update needs to know about this tree to patch it instead of rebuilding; set by the builder.</summary>
    private PatchProfile? _profile;
    private bool _profilePending;
    private bool _usedCounters;
    private TreeBuilder? _lazy;

    /// <summary>The builder of a tree whose nodes are worked out on first read, kept for as long as the tree lives; null for every other tree.</summary>
    internal TreeBuilder? Lazy => _lazy;

    /// <summary>The lock every lazy computation of this tree runs under.</summary>
    internal object LazyLock => _lazyLock;

    /// <summary>Marks the tree as built lazily by <paramref name="builder"/>; whether CSS counters took part in a name is found out when the profile is first read.</summary>
    internal void MarkLazy(TreeBuilder builder)
    {
        _lazy = builder;
        _profilePending = true;
    }

    internal void ResolveLazy(AxNode node, int bit) => _lazy!.Resolve(node, bit);

    internal PatchProfile? Profile
    {
        get
        {
            if (Volatile.Read(ref _profilePending))
            {
                lock (_lazyLock)
                {
                    if (_profilePending)
                    {
                        // Whether a name used CSS counters is what a patch cannot follow. Names of a lazy tree are not all computed, so the profile
                        // says so when any element could have: a tree that is patched only where this is certain is always patched correctly.
                        if (_profile is { Patchable: true } p && UsedCounters)
                        {
                            _profile = new PatchProfile { Patchable = false, HasLabels = p.HasLabels, HasOwns = p.HasOwns, ElementCount = p.ElementCount };
                        }

                        Volatile.Write(ref _profilePending, false);
                    }
                }
            }

            return _profile;
        }

        set
        {
            _profile = value;
            Volatile.Write(ref _profilePending, false);
        }
    }

    /// <summary>The index of the elements that refer to an ID, for patching: built the first time it is needed and derived from there by each patch.</summary>
    internal DependencyIndex PatchRefs(CancellationToken ct)
    {
        if (Profile?.Refs is { } known)
        {
            return known;
        }

        lock (_lazyLock)
        {
            DependencyIndex built = DependencyIndex.ForPatching(Document, Options.MaxIdReferences, ct);
            if (Profile is { } p)
            {
                p.Refs = built;
            }

            return built;
        }
    }

    /// <summary>The document the tree describes.</summary>
    public Document Document { get; }

    /// <summary>The styles it was computed with, under <see cref="Context"/>.</summary>
    public DocumentStyles Styles { get; }

    /// <summary>The style context: viewport, media features and interaction state.</summary>
    public StyleContext Context => Styles.Context;

    /// <summary>The limits the tree was built with.</summary>
    public AccessibilityOptions Options { get; }

    /// <summary>The document node's tree node.</summary>
    public AxNode Root { get; internal set; } = null!;

    /// <summary>Every node in tree order (depth first, children in order), the root first. <see cref="AxNode.Id"/> is the index.</summary>
    public IReadOnlyList<AxNode> Nodes
    {
        get => _nodes ?? LoadNodes();
        internal set => _nodes = value;
    }

    /// <summary>The nodes sequential keyboard navigation visits, in order (positive <c>tabindex</c> first, then document order).</summary>
    public IReadOnlyList<AxNode> FocusOrder
    {
        get => _focusOrder ?? LoadFocusOrder();
        internal set => _focusOrder = value;
    }

    /// <summary>Every finding, in tree order, those of the tree as a whole last.</summary>
    public IReadOnlyList<AxDiagnostic> Diagnostics
    {
        get => _diagnostics ?? LoadDiagnostics();
        internal set => _diagnostics = value;
    }

    /// <summary>True when a limit stopped some computation, so some names are incomplete; see the <see cref="AxDiagnosticKind.LimitExceeded"/> diagnostics.</summary>
    public bool LimitReached { get; internal set; }

    // The characters of the names and descriptions the tree holds, or more: a patched tree counts the replaced ones too.
    internal long NameLength { get; set; }

    /// <summary>
    /// Builds the tree. Roles, hidden status, <c>aria-owns</c> re-parenting, names, states, relations and focus are all
    /// computed here, in time linear in the document (name computations are bounded by <see cref="AccessibilityOptions.MaxNameWork"/>), or, for
    /// a document of <see cref="AccessibilityOptions.LazyBuildThreshold"/> nodes or more, when first read; the values are the same.
    /// No step recurses on the depth of the input.
    /// </summary>
    /// <param name="document">A parsed document.</param>
    /// <param name="styles">The cascade of the same document.</param>
    /// <param name="context">A style context to compute under; <see langword="null"/> uses the context of <paramref name="styles"/>. A different context is applied as an overlay that restyles only what it reaches.</param>
    /// <param name="options">Limits; defaults when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="styles"/> belongs to another document.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static AccessibilityTree Build(Document document, DocumentStyles styles, StyleContext? context = null, AccessibilityOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(styles);
        if (!ReferenceEquals(styles.Document, document))
        {
            throw new ArgumentException("The styles belong to another document.", nameof(styles));
        }

        if (context is not null && !context.Equals(styles.Context))
        {
            styles = styles.WithContext(context, cancellationToken);
        }

        options ??= new AccessibilityOptions();
        CheckFacts(options.Facts, document, styles);
        return new TreeBuilder(document, styles, options, null, cancellationToken).Run();
    }

    private static void CheckFacts(RenderedFacts? facts, Document document, DocumentStyles styles)
    {
        if (facts is null)
        {
            return;
        }

        if (facts.DocumentId != document.Id || facts.NodeCount != document.NodeCount)
        {
            throw new ArgumentException("The rendered facts were built for another document.", nameof(facts));
        }

        if (facts.Context is { } captured && !captured.Equals(styles.Context))
        {
            throw new ArgumentException("The rendered facts were captured under another style context.", nameof(facts));
        }
    }

    /// <summary>The rendered facts the tree was built with (<see cref="AccessibilityOptions.Facts"/>), or null.</summary>
    public RenderedFacts? Facts => Options.Facts;


    /// <summary>What <see cref="Update(EditResult, RestyleResult, CancellationToken)"/> or <see cref="WithContext(StyleContext, CancellationToken)"/> did to make this tree; null for a tree made by <see cref="Build"/>.</summary>
    public TreeUpdateInfo? UpdateInfo { get; internal set; }

    internal bool UsedCounters
    {
        get
        {
            if (_lazy is { } builder && !_usedCountersKnown)
            {
                lock (_lazyLock)
                {
                    if (!_usedCountersKnown)
                    {
                        _usedCounters = builder.CountersMayBeUsed();
                        _usedCountersKnown = true;
                    }
                }
            }

            return _usedCounters;
        }

        set => _usedCounters = value;
    }

    private bool _usedCountersKnown;

    internal HiddenMap HiddenMap => _hidden;

    internal OwnsMap OwnsMap => _owns;

    internal AxNode? FindByIndex(int domIndex) => domIndex >= 0 && domIndex < _byDom.Length ? Get(domIndex) : null;

    /// <summary>The slots of the DOM nodes' tree nodes, shared, for a patch to start from.</summary>
    internal Chunked<AxNode?> ShareSlots() => _byDom.Share();

    /// <summary>The slots in the numbering of a document whose nodes were renumbered.</summary>
    internal Chunked<AxNode?> RemapSlots(int[] newToOld, int newLength) => _byDom.Remap(newToOld, newLength);

    // The tree this one was patched from and how its node indices became this one's (null: the same), so a node carried over from further
    // back can be mapped: the nodes the slots hold may belong to any earlier tree of the chain.
    private AccessibilityTree? _prev;
    private int[]? _prevMap;
    private readonly Dictionary<int, AxNode> _pending = [];
    private readonly List<(int Index, AxNode Node)> _done = [];
    private int _wrapDepth;

    /// <summary>Records the tree this one is a patch of and the map from its node indices to this tree's (null when they are the same).</summary>
    internal void SetPrevious(AccessibilityTree previous, int[]? oldToNew, int[]? newToOld)
    {
        _prev = previous;
        _prevMap = oldToNew;
        _prevInverse = newToOld;
    }

    private int[]? _prevInverse;

    /// <summary>The index in this tree's document of the node that had index <paramref name="index"/> in the earlier tree's, or -1 when it is gone.</summary>
    private int MapPrev(int index) => _prevMap is { } m ? (index >= 0 && index < m.Length ? m[index] : -1) : index;

    /// <summary>The tree node of a DOM node of this document, wrapping an earlier tree's node into this tree the first time.</summary>
    internal AxNode? Get(int domIndex)
    {
        AxNode? x = _byDom[domIndex];
        if (x is null || ReferenceEquals(x.Tree, this))
        {
            return x;
        }

        if (_wrapped!.TryGetValue(domIndex, out AxNode? w))
        {
            return w;
        }

        lock (_lazyLock)
        {
            if (_wrapped.TryGetValue(domIndex, out w) || _pending.TryGetValue(domIndex, out w))
            {
                return w;
            }

            // The earlier tree's node of the same DOM node: its latest version, which that tree has wrapped or made itself.
            AxNode? f = _prev?.Get(_prevInverse is { } inv ? inv[domIndex] : domIndex);
            if (f is null)
            {
                return x;
            }

            _wrapDepth++;
            try
            {
                w = Wrap(domIndex, f);
                _done.Add((domIndex, w));
            }
            finally
            {
                // Nodes are published once the outermost wrap is complete, so another thread never sees one whose relations are not yet set
                // (a labelled element and its label point at each other).
                if (--_wrapDepth == 0)
                {
                    foreach ((int i, AxNode d) in _done)
                    {
                        _wrapped[i] = d;
                    }

                    _done.Clear();
                    _pending.Clear();
                }
            }

            return w;
        }
    }

    /// <summary>The parent of a node of this tree: the node of the flat parent.</summary>
    internal AxNode? ParentOf(AxNode node)
    {
        if (node.Kind == AxNodeKind.Document)
        {
            return null;
        }

        if (node.Kind == AxNodeKind.Element && _owns.OwnerOf(node.DomNode.Index) is >= 0 and int owner)
        {
            return Get(owner);
        }

        Node parent = node.DomNode.FlatParent;
        return parent.IsNull ? null : Get(parent.Index);
    }

    private List<Node> MapNodes(IReadOnlyList<Node> nodes)
    {
        var list = new List<Node>(nodes.Count);
        foreach (Node r in nodes)
        {
            int i = MapPrev(r.Index);
            if (i >= 0)
            {
                list.Add(Document.GetNode(i));
            }
        }

        return list;
    }

    private AxText MapText(AxText t) =>
        t.RelatedElements.Count == 0 ? t : t with { RelatedElements = MapNodes(t.RelatedElements) };

    /// <summary>
    /// A node of this tree for an earlier tree's node of the same DOM node, whose computed values still hold: the roles, names, states and
    /// the rest are the earlier node's, with the nodes they name mapped into this tree and the hidden status read from this tree's map.
    /// The parent and the children come from the document when first read.
    /// </summary>
    private AxNode Wrap(int domIndex, AxNode f)
    {
        Node dom = Document.GetNode(domIndex);
        var n = new AxNode(this, f.IdRaw, f.Kind, dom)
        {
            Role = f.Role,
            AriaRole = f.AriaRole,
            RoleOrigin = f.RoleOrigin,
            InternalRole = f.InternalRole,
            Name = MapText(f.Name),
            Description = MapText(f.Description),
            IsIgnored = f.IsIgnored,
            IgnoredReasons = f.IgnoredReasons,
            Hidden = _hidden.Get(dom),
            Focus = f.FocusRaw,
            AriaDisabledChain = f.AriaDisabledChain,
            IsAutofocus = f.IsAutofocus,
        };
        n.States = WrapStates(n, f);
        _pending[domIndex] = n;
        n.OrderStale = _orderStale;
        n.LazyChildren = true;
        n.LazyParent = true;
        if (f.NativeLabels.Count > 0)
        {
            n.NativeLabels = MapNodes(f.NativeLabels);
        }

        if (f.Relations.Count > 0)
        {
            var rels = new List<AxRelation>(f.Relations.Count);
            foreach (AxRelation r in f.Relations)
            {
                var targets = new List<AxNode>(r.Targets.Count);
                foreach (AxNode t in r.Targets)
                {
                    int i = MapPrev(t.DomNode.Index);
                    if (i >= 0 && Get(i) is { } mapped)
                    {
                        targets.Add(mapped);
                    }
                }

                rels.Add(new AxRelation(r.Kind, r.Attribute, MapNodes(r.Elements), targets, r.BrokenIds));
            }

            n.Relations = rels;
        }

        if (f.Diagnostics.Count > 0)
        {
            // The findings of a node name the node itself, which is a node of the other document in the copy.
            var list = new List<AxDiagnostic>(f.Diagnostics.Count);
            foreach (AxDiagnostic d in f.Diagnostics)
            {
                list.Add(d with { Node = dom });
            }

            n.Diagnostics = list;
        }

        return n;
    }

    /// <summary>The children of a node of a patched tree: the nodes of the DOM children that have one, in document order.</summary>
    internal IReadOnlyList<AxNode> ChildrenOf(AxNode parent)
    {
        var list = new List<AxNode>();
        for (Node c = parent.DomNode.FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
        {
            // An element another one owns is that one's child, after its own DOM children.
            if ((!c.IsElement || _owns.OwnerOf(c.Index) < 0) && Get(c.Index) is { } a)
            {
                list.Add(a);
            }
        }

        if (parent.Kind == AxNodeKind.Element && _owns.OwnedBy(parent.DomNode.Index) is { } owned)
        {
            foreach (int idx in owned)
            {
                if (Get(idx) is { } a)
                {
                    list.Add(a);
                }
            }
        }

        return list;
    }

    /// <summary>Gives every node its own object in this tree and its own slots, so the earlier trees the slots pointed into can go.</summary>
    internal void Flatten()
    {
        var own = new Chunked<AxNode?>(_byDom.Length);
        for (int i = 0; i < _byDom.Length; i++)
        {
            own[i] = Get(i);
        }

        _byDom = own;
        _wrapped = new();
        _prev = null;
        _prevMap = null;
        _prevInverse = null;
    }

    private bool _orderStale;

    /// <summary>True when the positions of the nodes and their places in the focus order are not yet worked out (a patch changed the shape of the tree).</summary>
    internal bool OrderStale
    {
        get => _orderStale;
        set => _orderStale = value;
    }

    private int[]? _idRank;
    private int[]? _focusRank;

    /// <summary>
    /// Works out the position and the place in the focus order of one node of a tree a patch changed the shape of, without walking the tree: the
    /// nodes stand in the order of their DOM nodes (a patched tree has no <c>aria-owns</c>, shadow tree or positive <c>tabindex</c>), so a node's
    /// position is the number of nodes whose DOM node comes before its own. The counts are one pass over the slots, made the first time a position is
    /// read, and then every read is a lookup, so reading a few nodes after an edit does not wrap or visit the rest of the page.
    /// </summary>
    internal void Place(AxNode n)
    {
        if (!n.IsOrderStale)
        {
            return;
        }

        lock (_lazyLock)
        {
            if (!n.IsOrderStale)
            {
                return;
            }

            if (_nodes is not null)
            {
                // The full list was made: it has numbered every node already.
                n.OrderStale = false;
                return;
            }

            int[] idRank = _idRank ??= CountSlots(false);
            int at = n.DomNode.Index;
            n.Id = idRank[at];
            if (n.Kind == AxNodeKind.Element && n.FocusRaw.SequentialIndex >= 0)
            {
                int[] focusRank = _focusRank ??= CountSlots(true);
                n.Focus = n.FocusRaw with { SequentialIndex = focusRank[at] };
            }

            n.OrderStale = false;
        }
    }

    // For each DOM index, how many earlier slots hold a node (or, for the focus order, a node that takes part in it).
    private int[] CountSlots(bool focus)
    {
        var rank = new int[_byDom.Length];
        int count = 0;
        for (int i = 0; i < rank.Length; i++)
        {
            rank[i] = count;
            if (_byDom[i] is { } x && (!focus || (x.Kind == AxNodeKind.Element && x.FocusRaw.SequentialIndex >= 0)))
            {
                count++;
            }
        }

        return rank;
    }

    private IReadOnlyList<AxNode> LoadNodes()
    {
        if (!_patched)
        {
            return [];
        }

        lock (_lazyLock)
        {
            if (_nodes is null)
            {
                var order = new List<AxNode>();
                var stack = new Stack<AxNode>();
                stack.Push(Root);
                while (stack.Count > 0)
                {
                    AxNode n = stack.Pop();
                    n.Id = order.Count;
                    order.Add(n);
                    IReadOnlyList<AxNode> ch = n.Children;
                    for (int i = ch.Count - 1; i >= 0; i--)
                    {
                        stack.Push(ch[i]);
                    }
                }

                if (_orderStale)
                {
                    // No positive tabindex is kept on a patched tree, so the sequential order is the tree order.
                    var focus = new List<AxNode>();
                    foreach (AxNode n in order)
                    {
                        if (n.Kind == AxNodeKind.Element && n.FocusRaw.SequentialIndex >= 0)
                        {
                            n.Focus = n.FocusRaw with { SequentialIndex = focus.Count };
                            focus.Add(n);
                        }
                    }

                    _focusOrder = focus;
                    foreach (AxNode n in order)
                    {
                        n.OrderStale = false;
                    }

                    _orderStale = false;
                }

                _nodes = order;
            }

            return _nodes;
        }
    }

    private IReadOnlyList<AxNode> LoadFocusOrder()
    {
        if (!_patched)
        {
            return [];
        }

        lock (_lazyLock)
        {
            _ = Nodes;
            if (_focusOrder is null)
            {
                var list = new List<AxNode>();
                foreach (AxNode n in Nodes)
                {
                    if (n.Kind == AxNodeKind.Element && n.FocusRaw.SequentialIndex >= 0)
                    {
                        list.Add(n);
                    }
                }

                list.Sort((a, b) => a.FocusRaw.SequentialIndex.CompareTo(b.FocusRaw.SequentialIndex));
                _focusOrder = list;
            }

            return _focusOrder;
        }
    }

    private IReadOnlyList<AxDiagnostic> LoadDiagnostics()
    {
        if (!_patched && _lazy is null)
        {
            return [];
        }

        lock (_lazyLock)
        {
            if (_diagnostics is null)
            {
                var all = new List<AxDiagnostic>();
                foreach (AxNode n in Nodes)
                {
                    all.AddRange(n.Diagnostics);
                }

                if (_lazy is { } builder)
                {
                    all.AddRange(builder.TreeDiagnostics());
                }

                _diagnostics = all;
            }

            return _diagnostics;
        }
    }

    internal DependencyIndex Dependencies(int maxReferences, CancellationToken ct)
    {
        lock (_locators)
        {
            return _deps ??= new DependencyIndex(Document, maxReferences, ct);
        }
    }

    /// <summary>
    /// The tree of the document an edit produced, equal to <see cref="Build"/> on the new document with the same styles and
    /// options, computed by carrying over the accessible name and description of every element whose inputs the edit did not
    /// touch. The inputs are the element's own attributes, its contents, the elements its ID references and label association
    /// reach, the elements that reference it, its hidden status and role, its place under its parent or <c>aria-owns</c> owner,
    /// its style and its pseudo-element styles (<see cref="RestyleResult.PseudoElementsMayDiffer"/>). Roles, hidden status,
    /// <c>aria-owns</c> structure, states, relations, focus order and diagnostics are linear passes and are computed afresh.
    /// The tree is built afresh, as <see cref="Build"/> does, when the restyle was a full recompute, when this tree reached a
    /// limit, or when CSS counters took part in a name; <see cref="UpdateInfo"/> says which.
    /// </summary>
    /// <param name="edit">A successful result of <c>Document.Apply</c> on <see cref="Document"/>.</param>
    /// <param name="restyle">The result of restyling <see cref="Styles"/> with the same edit (<c>styles.Restyle(edit)</c>).</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The edit failed, was not applied to this tree's document, or the restyle is not of the edit's document.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree Update(EditResult edit, RestyleResult restyle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (!edit.Succeeded || edit.Changes is null || edit.Document is null)
        {
            throw new ArgumentException("The edit did not succeed, so there is no new document.", nameof(edit));
        }

        return UpdateCore(edit.Document, edit.Changes, restyle, null, cancellationToken);
    }

    /// <summary>
    /// <see cref="Update(EditResult, RestyleResult, CancellationToken)"/> for a tree built with <see cref="AccessibilityOptions.Facts"/>.
    /// Rendered facts describe one snapshot of one page, so an edit makes them stale: an update never keeps the previous facts. With
    /// <paramref name="facts"/> (captured from the edited document under the restyle's context) the tree is built afresh with them,
    /// equal to <see cref="Build"/> with the same facts; without them the result has no facts, and when this tree had some it is also
    /// built afresh, so the result equals <see cref="Build"/> without facts. <see cref="UpdateInfo"/> says so.
    /// </summary>
    /// <param name="edit">A successful result of <c>Document.Apply</c> on <see cref="Document"/>.</param>
    /// <param name="restyle">The result of restyling <see cref="Styles"/> with the same edit.</param>
    /// <param name="facts">Facts captured from the edited document, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="facts"/> is null.</exception>
    /// <exception cref="ArgumentException">As for the overload without facts, or the facts are not of the edited document and the restyle's context.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree Update(EditResult edit, RestyleResult restyle, RenderedFacts? facts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (!edit.Succeeded || edit.Changes is null || edit.Document is null)
        {
            throw new ArgumentException("The edit did not succeed, so there is no new document.", nameof(edit));
        }

        return UpdateCore(edit.Document, edit.Changes, restyle, facts, cancellationToken);
    }

    /// <summary>
    /// The tree after a batch of document and stylesheet edits; see <see cref="Update(EditResult, RestyleResult, CancellationToken)"/>.
    /// A batch with no document change (only stylesheets) keeps the document and updates the elements the restyle reached.
    /// </summary>
    /// <param name="batch">A successful result of <c>EditBatch.Apply</c> on <see cref="Document"/>.</param>
    /// <param name="restyle">The result of restyling <see cref="Styles"/> with the same batch.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The batch failed, or does not belong to this tree's document or the restyle.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree Update(BatchResult batch, RestyleResult restyle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (!batch.Succeeded)
        {
            throw new ArgumentException("The batch did not succeed, so there is no new document.", nameof(batch));
        }

        return UpdateCore(batch.Document ?? Document, batch.Changes, restyle, null, cancellationToken);
    }

    /// <summary>The batch form of <see cref="Update(EditResult, RestyleResult, RenderedFacts, CancellationToken)"/>.</summary>
    /// <param name="batch">A successful result of <c>EditBatch.Apply</c> on <see cref="Document"/>.</param>
    /// <param name="restyle">The result of restyling <see cref="Styles"/> with the same batch.</param>
    /// <param name="facts">Facts captured from the edited document, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="facts"/> is null.</exception>
    /// <exception cref="ArgumentException">As for the overload without facts, or the facts are not of the edited document and the restyle's context.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree Update(BatchResult batch, RestyleResult restyle, RenderedFacts? facts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (!batch.Succeeded)
        {
            throw new ArgumentException("The batch did not succeed, so there is no new document.", nameof(batch));
        }

        return UpdateCore(batch.Document ?? Document, batch.Changes, restyle, facts, cancellationToken);
    }

    /// <summary>
    /// The tree of the snapshot a commit of a <see cref="MutableDocument"/> produced; see <see cref="Update(EditResult, RestyleResult, CancellationToken)"/>
    /// for what is carried over and when the tree is built afresh. The commit must lead from the snapshot this tree was built for. A commit with no
    /// edits (there is nothing to restyle, so <paramref name="restyle"/> is not looked at) returns this tree. Nothing updates the tree on its own: committing, taking snapshots and restyling do no accessibility work.
    /// <c>AxNode.Node</c> points into the new snapshot; <see cref="WorkingSnapshot.ToMutable"/> gives its stable identity.
    /// </summary>
    /// <param name="commit">A commit of the working document whose previous snapshot is <see cref="Document"/>.</param>
    /// <param name="restyle">The result of restyling <see cref="Styles"/> with the same commit (<c>styles.Restyle(commit)</c>).</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The commit does not lead from this tree's document, or the restyle is not of the commit's snapshot.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree Update(DocumentCommit commit, RestyleResult restyle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commit);
        if (commit.IsEmpty)
        {
            return this;
        }

        ArgumentNullException.ThrowIfNull(restyle);

        WorkingSnapshot? previous = commit.PreviousSnapshot;
        if (previous is null || !ReferenceEquals(previous.Document, Document))
        {
            throw new ArgumentException("The commit does not lead from this tree's document.", nameof(commit));
        }

        WorkingSnapshot to = commit.GetSnapshot(cancellationToken);
        return UpdateCore(to.Document, commit.Changes.ToChangeSet(previous, to, cancellationToken), restyle, null, cancellationToken);
    }

    /// <summary>
    /// The tree of the snapshot <paramref name="to"/>, over the net changes between two snapshots of a working document: one commit, or several
    /// merged by <c>MutableDocument.ChangesSince</c>. Exact within the document's journal; when the changes are approximate (<see cref="DocumentChanges.IsApproximate"/>)
    /// every surviving element counts as changed, which is correct and slower. Equal to <see cref="Build"/> on <paramref name="to"/> with the restyle's styles.
    /// </summary>
    /// <param name="changes">The changes from <paramref name="from"/> to <paramref name="to"/>.</param>
    /// <param name="from">The snapshot this tree was built for.</param>
    /// <param name="to">The snapshot to build the tree of.</param>
    /// <param name="restyle">The restyle of the same changes: a restyle of <see cref="Styles"/> into <paramref name="to"/>.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The snapshots or changes do not belong together, <paramref name="from"/> is not this tree's document, or the restyle is not of <paramref name="to"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree Update(DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to, RestyleResult restyle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(restyle);
        if (!ReferenceEquals(from.Document, Document))
        {
            throw new ArgumentException("The first snapshot is not this tree's document.", nameof(from));
        }

        if (ReferenceEquals(from, to) && changes.IsEmpty)
        {
            return this;
        }

        return UpdateCore(to.Document, changes.ToChangeSet(from, to, cancellationToken), restyle, null, cancellationToken);
    }

    /// <summary>
    /// The tree of the same document under another style context (focus, hover, target, active), recomputing the names of the
    /// elements whose style the context changes; equal to <see cref="Build"/> with that context. A context with other media
    /// features, or a pseudo-element rule that reads an interaction state, builds the tree afresh.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    /// <exception cref="ArgumentException">The context names a node of another document.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree WithContext(StyleContext context, CancellationToken cancellationToken = default) => WithContext(context, null, cancellationToken);

    /// <summary>
    /// <see cref="WithContext(StyleContext, CancellationToken)"/> with facts captured under <paramref name="context"/>. Facts belong to
    /// one context, so the previous facts are never kept; without <paramref name="facts"/> the result has none.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="facts">Facts of this document captured under <paramref name="context"/>, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    /// <exception cref="ArgumentException">The context names a node of another document, or the facts are not of this document and context.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree WithContext(StyleContext context, RenderedFacts? facts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        DocumentStyles styles = Styles.WithContext(context, cancellationToken);
        string? reason = null;
        if (!context.Media.Equals(Context.Media))
        {
            reason = "the media features changed";
        }
        else if (Styles.HasInteractivePseudoElementRules)
        {
            reason = "a pseudo-element rule reads an interaction state";
        }

        // What a tree reads of the form state is not style: a select's value reads its options, and a control's own state is read directly. The
        // controls whose state differs are seeds as well, with the select an option belongs to.
        IReadOnlyList<int> seeds = styles.ChangedElements;
        if (!Context.FormState.Equals(context.FormState))
        {
            var all = new List<int>(seeds);
            foreach (Node e in Context.FormState.GetDifferences(context.FormState))
            {
                all.Add(e.Index);
                if (e.Namespace == ElementNamespace.Html && e.LocalName is "option" or "optgroup")
                {
                    for (Node a = e.ParentElement; !a.IsNull; a = a.ParentElement)
                    {
                        if (a.Namespace == ElementNamespace.Html && a.LocalName == "select")
                        {
                            all.Add(a.Index);
                            break;
                        }
                    }
                }
            }

            seeds = all;
        }

        return Next(Document, null, styles, seeds, reason, facts, cancellationToken);
    }

    /// <summary>
    /// The tree of the same document with other form state (checkedness, selectedness, disabled state and values a user or script set): the
    /// names of what the state reaches are computed again, equal to <see cref="Build"/> under the same context with <see cref="StyleContext.FormState"/> replaced.
    /// This is how a tree follows <c>LiveDocumentStyles.ApplyFormState</c> or a mutable document's <c>GetFormStateOverrides</c>, which no edit change set reports.
    /// </summary>
    /// <param name="formState">The form state of this tree's document.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException"><paramref name="formState"/> is null.</exception>
    /// <exception cref="ArgumentException">The state names a node of another document.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AccessibilityTree WithFormState(FormStateOverrides formState, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(formState);
        return Context.FormState.Equals(formState) ? this : WithContext(Context.WithFormState(formState), cancellationToken);
    }

    private AccessibilityTree UpdateCore(Document newDocument, ChangeSet? changes, RestyleResult restyle, RenderedFacts? facts, CancellationToken ct) =>
        UpdateCore(newDocument, changes, restyle, facts, ct, out _);

    private AccessibilityTree UpdateCore(Document newDocument, ChangeSet? changes, RestyleResult restyle, RenderedFacts? facts, CancellationToken ct, out PatchResult? patched)
    {
        patched = null;
        ArgumentNullException.ThrowIfNull(restyle);
        if (!ReferenceEquals(restyle.Styles.Document, newDocument))
        {
            throw new ArgumentException("The restyle is not of the edited document.", nameof(restyle));
        }

        if (changes is not null ? !ReferenceEquals(changes.OldDocument, Document) : !ReferenceEquals(newDocument, Document))
        {
            throw new ArgumentException("The edit was not applied to this tree's document.");
        }

        string? reason = restyle.FullRecompute ? "the restyle recomputed every style" : null;
        string? declined = null;
        if (reason is null && changes is not null && facts is null && Options.Facts is null)
        {
            AccessibilityTree? p = TreeBuilder.TryPatch(this, newDocument, changes, restyle, ct, out declined, out patched);
            if (p is not null)
            {
                return p;
            }
        }

        var seeds = new List<int>(restyle.RestyledElements);
        if (restyle.PseudoElementsMayDiffer is { } pseudo)
        {
            seeds.AddRange(pseudo);
        }

        AccessibilityTree next = Next(newDocument, changes, restyle.Styles, seeds, reason, facts, ct);
        if (declined is not null && next.UpdateInfo is { } info)
        {
            next.UpdateInfo = info with { PatchDeclined = declined };
        }

        return next;
    }

    internal static bool UsesReferenceTargets(Document doc)
    {
        for (int i = 1; i < doc.NodeCount; i++)
        {
            Node n = doc.GetNode(i);
            if (n.IsShadowRoot && n.ReferenceTarget is not null)
            {
                return true;
            }
        }

        return false;
    }

    private AccessibilityTree Next(Document newDocument, ChangeSet? changes, DocumentStyles styles, IReadOnlyList<int> seeds, string? fullReason, RenderedFacts? facts, CancellationToken ct)
    {
        // Facts describe one snapshot under one context, so none carry over; a tree whose names were computed with facts is not a
        // base for reuse once they are gone, and one built with new facts is built afresh.
        AccessibilityOptions options = Options;
        if (facts is not null)
        {
            CheckFacts(facts, newDocument, styles);
            options = Options.WithFacts(facts);
            fullReason ??= "rendered facts were supplied";
        }
        else if (Options.Facts is not null)
        {
            options = Options.WithFacts(null);
            fullReason ??= "the previous tree used rendered facts, which do not describe the new snapshot";
        }

        // An ID reference that stands for the element inside a host depends on that element, which the dependency index does not follow
        // (the reader names the host's id, the target is another node), so a document that uses reference targets is rebuilt.
        fullReason ??= UsesReferenceTargets(Document) || UsesReferenceTargets(newDocument) ? "the document uses shadow root reference targets" : null;
        fullReason ??= LimitReached ? "the previous tree reached a limit" : UsedCounters ? "CSS counters took part in a name" : null;
        if (fullReason is not null)
        {
            AccessibilityTree full = new TreeBuilder(newDocument, styles, options, null, ct).Run();
            full.UpdateInfo = new TreeUpdateInfo(false, fullReason, CountElements(full), CountElements(full), 0);
            return full;
        }

        var plan = new UpdatePlan(this, newDocument, changes, seeds);
        AccessibilityTree tree = new TreeBuilder(newDocument, styles, options, plan, ct).Run();
        tree.UpdateInfo = plan.Exhausted
            ? new TreeUpdateInfo(false, "the dependency walk reached its work bound", CountElements(tree), plan.Recomputed, plan.Reused)
            : new TreeUpdateInfo(true, null, CountElements(tree), plan.Recomputed, plan.Reused);
        return tree;
    }

    private static int CountElements(AccessibilityTree t)
    {
        int c = 0;
        foreach (AxNode n in t.Nodes)
        {
            if (n.Kind == AxNodeKind.Element)
            {
                c++;
            }
        }

        return c;
    }

    /// <summary>The tree node of a DOM node, or <see langword="null"/> when it has none (not rendered, a comment, a whitespace-only text between blocks).</summary>
    /// <param name="node">A node of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node is not from this document.</exception>
    public AxNode? Find(Node node)
    {
        if (node.IsNull || !ReferenceEquals(node.Document, Document))
        {
            throw new ArgumentException("The node is not from this tree's document.", nameof(node));
        }

        return Get(node.Index);
    }

    /// <summary>Hidden status of any element or text node of the document, including nodes that have no tree node because they are not rendered.</summary>
    /// <param name="node">A node of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node is not from this document.</exception>
    public HiddenInfo GetHidden(Node node)
    {
        if (node.IsNull || !ReferenceEquals(node.Document, Document))
        {
            throw new ArgumentException("The node is not from this tree's document.", nameof(node));
        }

        return _hidden.Get(node);
    }

    /// <summary>The role-layer result for an element (explicit and implicit role, origin, role diagnostics), with names resolved.</summary>
    public RoleMap Roles => _roles;

    /// <summary>What differs between this tree and a later one; see <see cref="TreeDiff"/>.</summary>
    /// <param name="after">The later tree.</param>
    /// <param name="changes">The change set of the edit that produced the later snapshot; <see langword="null"/> when both trees are of the same document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="after"/> is null.</exception>
    /// <exception cref="ArgumentException">The trees are of different documents and <paramref name="changes"/> does not relate them.</exception>
    public TreeDiff Diff(AccessibilityTree after, ChangeSet? changes = null) => TreeDiff.Compute(this, after, changes);

    /// <summary>The records of what differs between this tree and a later one, for a bridge to apply one by one; see <see cref="AxChanges"/>.</summary>
    /// <param name="after">The later tree.</param>
    /// <param name="changes">The change set of the edit that produced the later snapshot; <see langword="null"/> when both trees are of the same document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="after"/> is null.</exception>
    /// <exception cref="ArgumentException">The trees are of different documents and <paramref name="changes"/> does not relate them.</exception>
    public AxChanges ChangesTo(AccessibilityTree after, ChangeSet? changes = null) => AxChanges.Compute(this, after, changes);

    /// <summary>
    /// <see cref="Update(DocumentCommit, RestyleResult, CancellationToken)"/> with the records of what the commit changed in the tree. The records
    /// equal the comparison of a fresh tree of the previous snapshot with a fresh tree of the new one. An empty commit returns this tree and no records.
    /// </summary>
    /// <param name="commit">A commit of the working document whose previous snapshot is <see cref="Document"/>.</param>
    /// <param name="restyle">The result of restyling <see cref="Styles"/> with the same commit.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The commit does not lead from this tree's document, or the restyle is not of the commit's snapshot.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AxUpdate UpdateWithChanges(DocumentCommit commit, RestyleResult restyle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commit);
        if (commit.IsEmpty)
        {
            return new AxUpdate(this, AxChanges.Compute(this, this));
        }

        ArgumentNullException.ThrowIfNull(restyle);
        WorkingSnapshot? previous = commit.PreviousSnapshot;
        if (previous is null || !ReferenceEquals(previous.Document, Document))
        {
            throw new ArgumentException("The commit does not lead from this tree's document.", nameof(commit));
        }

        WorkingSnapshot to = commit.GetSnapshot(cancellationToken);
        ChangeSet set = commit.Changes.ToChangeSet(previous, to, cancellationToken);
        AccessibilityTree next = UpdateCore(to.Document, set, restyle, null, cancellationToken, out PatchResult? pairs);
        return new AxUpdate(next, WithInfo(pairs is not null ? AxChanges.FromPatch(this, next, pairs) : AxChanges.Compute(this, next, set), next));
    }

    /// <summary>
    /// <see cref="Update(DocumentChanges, WorkingSnapshot, WorkingSnapshot, RestyleResult, CancellationToken)"/> with the records of what the changes did to
    /// the tree, over one commit or several merged by <c>MutableDocument.ChangesSince</c>.
    /// </summary>
    /// <param name="changes">The changes from <paramref name="from"/> to <paramref name="to"/>.</param>
    /// <param name="from">The snapshot this tree was built for.</param>
    /// <param name="to">The snapshot to build the tree of.</param>
    /// <param name="restyle">The restyle of the same changes.</param>
    /// <param name="cancellationToken">Observed periodically.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The snapshots or changes do not belong together, or the restyle is not of <paramref name="to"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public AxUpdate UpdateWithChanges(DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to, RestyleResult restyle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(restyle);
        if (!ReferenceEquals(from.Document, Document))
        {
            throw new ArgumentException("The first snapshot is not this tree's document.", nameof(from));
        }

        if (ReferenceEquals(from, to) && changes.IsEmpty)
        {
            return new AxUpdate(this, AxChanges.Compute(this, this));
        }

        ChangeSet set = changes.ToChangeSet(from, to, cancellationToken);
        AccessibilityTree next = UpdateCore(to.Document, set, restyle, null, cancellationToken, out PatchResult? pairs);
        return new AxUpdate(next, WithInfo(pairs is not null ? AxChanges.FromPatch(this, next, pairs) : AxChanges.Compute(this, next, set), next));
    }

    private static AxChanges WithInfo(AxChanges changes, AccessibilityTree next)
    {
        changes.Incremental = next.UpdateInfo?.Incremental == true;
        return changes;
    }

    /// <summary>The reading view of this tree; see <see cref="ReadingView"/>.</summary>
    /// <param name="cancellationToken">Observed periodically.</param>
    public ReadingView CreateReadingView(CancellationToken cancellationToken = default) => ReadingView.Create(this, cancellationToken);

    /// <summary>The navigation lists of this tree; see <see cref="NavigationLists"/>.</summary>
    /// <param name="cancellationToken">Observed periodically.</param>
    public NavigationLists CreateNavigationLists(CancellationToken cancellationToken = default) => NavigationLists.Create(this, cancellationToken);

    /// <summary>The Chrome-shaped export (<c>Accessibility.getFullAXTree</c> nodes) as JSON; see <c>docs/accessibility-tree.md</c>.</summary>
    public string ToChromeJson() => ChromeAxExport.ToJson(this);

    /// <summary>
    /// The accessible name of any element of the document, including one that is not in the tree (not rendered, so it has no
    /// <see cref="AxNode"/>), computed the same way as a tree node's name.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    public AxText ComputeName(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, Document) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this tree's document.", nameof(element));
        }

        return NewNames().ComputeName(element);
    }

    /// <summary>The accessible description of any element of the document; see <see cref="ComputeName"/>.</summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    public AxText ComputeDescription(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, Document) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this tree's document.", nameof(element));
        }

        NameComputer names = NewNames();
        return names.ComputeDescription(element, names.ComputeName(element).Source);
    }

    private NameComputer NewNames() =>
        new(Document, Styles, _hidden, _roles, _owns, Options, new CounterResolver(Document, Styles, _hidden), default);

    internal void Register(Node dom, AxNode node) => _byDom[dom.Index] = node;

    /// <summary>Takes a document node out of the tree: it has no tree node any more.</summary>
    internal void Unregister(int domIndex) => _byDom[domIndex] = null;

    internal string? LocatorOf(Node element)
    {
        lock (_locators)
        {
            return _locators.Value.TryGenerate(element, out string? l) ? l : null;
        }
    }
}
