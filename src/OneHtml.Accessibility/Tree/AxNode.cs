using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility.Aria;
using RecursiveAI.OneHtml.Accessibility.Tree;

namespace RecursiveAI.OneHtml.Accessibility;

/// <summary>What a tree node stands for.</summary>
public enum AxNodeKind : byte
{
    /// <summary>The document: the root of the tree.</summary>
    Document,

    /// <summary>An element.</summary>
    Element,

    /// <summary>A text node, exposed as static text.</summary>
    Text,

    /// <summary>
    /// A node Chromium creates from layout rather than from a DOM node: a list marker. It exists only in a tree built with
    /// <see cref="AccessibilityOptions.Facts"/>. <see cref="AxNode.DomNode"/> is the element that owns it and <see cref="AccessibilityTree.Find"/>
    /// never returns it.
    /// </summary>
    Generated,
}

/// <summary>
/// One node of the accessibility tree: a document, an element that is rendered, or a text node. The tree holds nodes that
/// are ignored (hidden, presentational, uninteresting) as well as included ones, with the reason, so a consumer can
/// choose either view. Immutable once <see cref="AccessibilityTree.Build"/> returns, and safe to read from any thread.
/// </summary>
public sealed class AxNode
{
    private readonly AccessibilityTree _tree;
    private IReadOnlyList<AxNode> _children = [];
    private IReadOnlyList<AxRelation> _relations = [];
    private IReadOnlyList<AxDiagnostic> _diagnostics = [];
    private IReadOnlyList<string> _ignoredReasons = [];
    private AxStates? _states;
    private string _role = string.Empty;
    private AriaRole? _ariaRole;
    private RoleOrigin _roleOrigin;
    private string? _internalRole;
    private AxText _name = AxText.Empty;
    private AxText _description = AxText.Empty;
    private bool _isIgnored;
    private bool _ariaDisabledChain;
    private bool _isAutofocus;
    private IReadOnlyList<Node> _nativeLabels = [];

    // A tree built lazily leaves each node's values to be worked out the first time one is read. _need holds the groups of values not final yet
    // (readers check it without a lock); _done is touched only under the tree's lock and holds the groups started, so a computation that
    // reads the node it is computing sees the values so far instead of starting again. Both are zero in every other tree.
    internal const int NeedShape = 1;
    internal const int NeedProps = 2;
    internal const int NeedText = 4;
    internal const int NeedDiagnostics = 8;
    internal const int NeedFocus = 16;
    internal const int NeedAutofocus = 32;
    private int _need;
    internal int Started;

    /// <summary>The groups of values (<c>Need…</c> bits) this node of a lazily built tree has not published yet.</summary>
    internal int Pending
    {
        get => Volatile.Read(ref _need);
        set => Volatile.Write(ref _need, value);
    }

    internal void Publish(int bits) => Interlocked.And(ref _need, ~bits);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Need(int bit)
    {
        if ((Volatile.Read(ref _need) & bit) != 0)
        {
            _tree.ResolveLazy(this, bit);
        }
    }

    private bool _hasBaseIgnored;
    private bool _baseIgnored;

    /// <summary>Whether the node was ignored before the rule for the label of a checkbox or radio button took effect, as the value stands.</summary>
    internal bool BaseIgnoredRaw => _hasBaseIgnored ? _baseIgnored : _isIgnored;

    internal void SetIgnoredByLabel(IReadOnlyList<string> reasons)
    {
        _hasBaseIgnored = true;
        _baseIgnored = _isIgnored;
        _isIgnored = true;
        _ignoredReasons = reasons;
    }
    private bool _lazyChildren;
    private bool _lazyParent;
    private int _id;
    private bool _stale;
    private AxFocus _focus;
    private AxNode? _parent;

    internal AxNode(AccessibilityTree tree, int id, AxNodeKind kind, Node dom)
    {
        _tree = tree;
        Id = id;
        Kind = kind;
        DomNode = dom;
    }

    /// <summary>The node's position in <see cref="AccessibilityTree.Nodes"/>; ids are consecutive from 0 for the document, in tree order.</summary>
    public int Id
    {
        get
        {
            if (Volatile.Read(ref _stale))
            {
                _tree.Place(this);
            }

            return _id;
        }

        internal set => _id = value;
    }

    /// <summary>The id as it stands, without working out the order of a patched tree first (the sign of the focus index and the identity are right, the numbers may be old).</summary>
    internal int IdRaw => _id;

    /// <summary>True for a node of a patched tree whose position and focus order are worked out the first time they are read.</summary>
    internal bool OrderStale
    {
        set => Volatile.Write(ref _stale, value);
    }

    internal bool IsOrderStale => Volatile.Read(ref _stale);

    /// <summary>What the node stands for.</summary>
    public AxNodeKind Kind { get; }

    /// <summary>The document node, element or text node this node comes from.</summary>
    public Node DomNode { get; }

    /// <summary>The parent in the tree after <c>aria-owns</c> re-parenting; null for the document.</summary>
    public AxNode? Parent
    {
        get => Volatile.Read(ref _lazyParent) ? LoadParent() : _parent;
        internal set
        {
            _parent = value;
            Volatile.Write(ref _lazyParent, false);
        }
    }

    /// <summary>True for a node of a patched tree whose parent is looked up from the document the first time it is read.</summary>
    internal bool LazyParent
    {
        set => Volatile.Write(ref _lazyParent, value);
    }

    private AxNode? LoadParent()
    {
        AxNode? p = _tree.ParentOf(this);
        _parent = p;
        Volatile.Write(ref _lazyParent, false);
        return p;
    }

    /// <summary>The children in tree order: the DOM children that were not adopted by another element, then the elements this one owns, in the order of <c>aria-owns</c>.</summary>
    public IReadOnlyList<AxNode> Children
    {
        get => Volatile.Read(ref _lazyChildren) ? LoadChildren() : _children;
        internal set
        {
            _children = value;
            Volatile.Write(ref _lazyChildren, false);
        }
    }

    /// <summary>True for a node of an updated tree whose children are worked out from the document the first time they are read.</summary>
    internal bool LazyChildren
    {
        set => Volatile.Write(ref _lazyChildren, value);
    }

    /// <summary>The tree the node belongs to.</summary>
    internal AccessibilityTree Tree => _tree;

    private IReadOnlyList<AxNode> LoadChildren()
    {
        IReadOnlyList<AxNode> list = _tree.ChildrenOf(this);
        _children = list;
        Volatile.Write(ref _lazyChildren, false);
        return list;
    }

    /// <summary>
    /// The role as Core-AAM's computed role names it (<c>image</c>, <c>none</c>, <c>generic</c>, <c>button</c>, …); static text
    /// is <c>StaticText</c> and the document <c>RootWebArea</c>. Empty for an element with no role.
    /// </summary>
    public string Role { get { Need(NeedShape); return _role; } internal set => _role = value; }

    /// <summary>The ARIA role record, or null for text, the document and elements with no role.</summary>
    public AriaRole? AriaRole { get { Need(NeedShape); return _ariaRole; } internal set => _ariaRole = value; }

    /// <summary>How the role was derived: explicit, implicit, presentational-conflict and so on.</summary>
    public RoleOrigin RoleOrigin { get { Need(NeedShape); return _roleOrigin; } internal set => _roleOrigin = value; }

    /// <summary>
    /// The name of the role Chromium gives the node when it is not a WAI-ARIA role (<c>LabelText</c>, <c>Legend</c>, <c>LineBreak</c>,
    /// <c>Iframe</c>, <c>DisclosureTriangle</c>, <c>Date</c>, <c>InputTime</c>, <c>DateTime</c>, <c>ColorWell</c>, <c>SvgRoot</c>, <c>DescriptionList</c>, <c>Figcaption</c>,
    /// <c>MathMLMath</c> and so on) or a WAI-ARIA role it gives in place of the computed one (<c>listitem</c> for a <c>li</c> outside a list,
    /// <c>generic</c> for a nested unnamed <c>aside</c>), or null. The
    /// node keeps its Core-AAM <see cref="Role"/> (empty for elements with no role); an element with an internal role is not
    /// ignored as uninteresting. See profile entry <c>internal-roles</c>.
    /// </summary>
    public string? InternalRole { get { Need(NeedShape); return _internalRole; } internal set => _internalRole = value; }

    /// <summary>The accessible name and the step that produced it.</summary>
    public AxText Name { get { Need(NeedText); return _name; } internal set => _name = value; }

    /// <summary>The accessible description and its source.</summary>
    public AxText Description { get { Need(NeedText); return _description; } internal set => _description = value; }

    /// <summary>True when the node is left out of what assistive technology walks: hidden, presentational or uninteresting.</summary>
    public bool IsIgnored { get { Need(NeedShape); return _isIgnored; } internal set => _isIgnored = value; }

    /// <summary>Why the node is ignored; empty when it is not. The values follow the spelling of Chrome's <c>ignoredReasons</c> names, such as <c>ariaHiddenElement</c>, <c>notVisible</c>, <c>presentationalRole</c>, <c>uninteresting</c>.</summary>
    public IReadOnlyList<string> IgnoredReasons { get { Need(NeedShape); return _ignoredReasons; } internal set => _ignoredReasons = value; }

    /// <summary>Hidden status with its reasons and origin. Layout-dependent hiding is not known (see <see cref="HiddenInfo.LayoutDependent"/>).</summary>
    public HiddenInfo Hidden { get; internal set; }

    /// <summary>States and properties (null members are absent).</summary>
    public AxStates States
    {
        // Most nodes are given their states while the tree is built; creating one here for the rest, once, avoids a throw-away object per node.
        get
        {
            Need(NeedProps);
            return Volatile.Read(ref _states) ?? Interlocked.CompareExchange(ref _states, new AxStates(), null) ?? _states!;
        }

        internal set => _states = value;
    }

    /// <summary>The ID-reference relations of the node that it has, resolved.</summary>
    public IReadOnlyList<AxRelation> Relations { get { Need(NeedProps); return _relations; } internal set => _relations = value; }

    /// <summary>Keyboard focus facts.</summary>
    public AxFocus Focus
    {
        get
        {
            Need(NeedFocus);
            if (Volatile.Read(ref _stale))
            {
                _tree.Place(this);
            }

            return _focus;
        }

        internal set => _focus = value;
    }

    /// <summary>The focus facts as they stand: whether the node is focusable or tabbable is right, its place in the sequence may be old on a patched tree.</summary>
    internal AxFocus FocusRaw
    {
        get
        {
            Need(NeedFocus);
            return _focus;
        }
    }

    /// <summary>The focus facts as the first pass left them, before the options of a select were counted as focusable and without waiting for either.</summary>
    internal AxFocus FocusSkeleton => _focus;

    // The values as they stand, for the code that works them out: it must not wait for itself.
    internal bool IgnoredRaw => _isIgnored;
    internal string RoleRaw => _role;
    internal string? InternalRoleRaw => _internalRole;
    internal AriaRole? AriaRoleRaw => _ariaRole;

    /// <summary>Findings about this node, in the order they were found.</summary>
    public IReadOnlyList<AxDiagnostic> Diagnostics { get { Need(NeedDiagnostics); return _diagnostics; } internal set => _diagnostics = value; }

    /// <summary>Adds a finding while a lazily built node is being worked out.</summary>
    internal void AddDiagnostic(AxDiagnostic d)
    {
        if (_diagnostics is not List<AxDiagnostic> list)
        {
            _diagnostics = list = [];
        }

        list.Add(d);
    }

    /// <summary>The byte range of the node in the original input, or none for the document and parser-made nodes without a source.</summary>
    public SourceRange SourceBytes
    {
        get
        {
            SourceRange r = DomNode.Source.Range;
            return r.IsPresent ? DomNode.Document!.ToByteRange(r) : SourceRange.None;
        }
    }

    /// <summary>A selector that matches exactly this element in the document, generated on demand; null for text and the document, or when none can be built.</summary>
    public string? Locator => Kind == AxNodeKind.Element ? _tree.LocatorOf(DomNode) : null;

    /// <summary>
    /// The live region this node is part of: itself when it states <c>aria-live</c> as <c>polite</c> or <c>assertive</c> (an alert, log or
    /// status by role too), else the nearest ancestor that does; null outside a live region. Its <see cref="AxStates.Live"/>,
    /// <see cref="AxStates.Atomic"/>, <see cref="AxStates.Relevant"/> and <see cref="AxStates.Busy"/> are the container-live, container-atomic,
    /// container-relevant and container-busy of WAI-ARIA 1.2. A nested region with <c>aria-live="off"</c> ends the outer one.
    /// </summary>
    public AxNode? LiveRegion
    {
        get
        {
            for (AxNode? n = this; n is not null; n = n.Parent)
            {
                if (n.Kind == AxNodeKind.Element && n.States.Live is not null)
                {
                    return n;
                }

                if (n.Kind == AxNodeKind.Element && n.DomNode.Namespace == ElementNamespace.Html && n.DomNode.GetAttribute("aria-live") is { } v
                    && TreeText.EqualsIgnoreCase(TreeText.Trim(v), "off"))
                {
                    return null;
                }
            }

            return null;
        }
    }

    /// <summary>True when the node or an ancestor is busy (<c>aria-busy="true"</c>), so assistive technology holds back changes inside it (WAI-ARIA 1.2 container-busy).</summary>
    public bool ContainerBusy
    {
        get
        {
            for (AxNode? n = this; n is not null; n = n.Parent)
            {
                if (n.Kind == AxNodeKind.Element && n.States.Busy)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The relation of a kind, or null when the node has none.</summary>
    /// <param name="kind">Which relation.</param>
    public AxRelation? GetRelation(AxRelationKind kind)
    {
        foreach (AxRelation r in Relations)
        {
            if (r.Kind == kind)
            {
                return r;
            }
        }

        return null;
    }

    internal bool AriaDisabledChain { get { Need(NeedProps); return _ariaDisabledChain; } set => _ariaDisabledChain = value; }

    /// <summary>True for the element that has focus when the page has loaded: the first focusable, exposed element with an <c>autofocus</c> attribute (HTML section 6.6.4).</summary>
    internal bool IsAutofocus { get { Need(NeedAutofocus); return _isAutofocus; } set => _isAutofocus = value; }

    /// <summary>The label elements of a labelable control (HTML section 4.10.4), in tree order; empty for other nodes. The Chrome-shaped export reports them as <c>labelledby</c>.</summary>
    internal IReadOnlyList<Node> NativeLabels { get { Need(NeedProps); return _nativeLabels; } set => _nativeLabels = value; }

    /// <inheritdoc />
    public override string ToString() => Kind == AxNodeKind.Text ? "StaticText \"" + Name.Value + "\"" : Role + (Name.IsEmpty ? string.Empty : " \"" + Name.Value + "\"");
}
