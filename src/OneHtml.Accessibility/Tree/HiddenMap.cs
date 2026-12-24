using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// Hidden status of every element and text node: what the cascade and the markup hide, computed in one walk with no
/// recursion. Layout-dependent hiding is part of it only when rendered facts are given (see <see cref="LayoutHiding"/>).
/// </summary>
internal sealed class HiddenMap
{
    // Looked up once; the value is read for every child of every element.
    private static readonly int ContentVisibilityId = Css.PropertyTable.IdOf("content-visibility");

    internal const HiddenReasons NotRenderedMask = HiddenReasons.DisplayNone | HiddenReasons.HiddenAttribute | HiddenReasons.Template | HiddenReasons.ClosedDetails | HiddenReasons.ContentVisibilityHidden;

    private readonly Document _doc;
    private readonly Chunked<HiddenReasons> _all;
    private readonly Chunked<HiddenReasons> _own;
    private readonly Chunked<int> _hardOrigin;
    private readonly Chunked<int> _ariaOrigin;
    private readonly Chunked<int> _inertOrigin;
    private Rendered.RenderedFacts? _facts;
    private bool _noscriptFollowsStyle;

    private HiddenMap(Document doc, Chunked<HiddenReasons> all, Chunked<HiddenReasons> own, Chunked<int> hard, Chunked<int> aria, Chunked<int> inert)
    {
        _doc = doc;
        _all = all;
        _own = own;
        _hardOrigin = hard;
        _ariaOrigin = aria;
        _inertOrigin = inert;
    }

    private HiddenMap(Document doc)
    {
        _doc = doc;
        int n = doc.NodeCount;
        _all = new Chunked<HiddenReasons>(n);
        _own = new Chunked<HiddenReasons>(n);
        _hardOrigin = new Chunked<int>(n);
        _ariaOrigin = new Chunked<int>(n);
        _inertOrigin = new Chunked<int>(n);
    }

    /// <summary>
    /// A copy of this map for a document of the same shape (same node count, same positions), to be patched with <see cref="Revisit"/>; it shares what it does not change.
    /// </summary>
    public HiddenMap CloneFor(Document doc)
    {
        return new HiddenMap(doc, _all.Share(), _own.Share(), _hardOrigin.Share(), _ariaOrigin.Share(), _inertOrigin.Share()) { _noscriptFollowsStyle = _noscriptFollowsStyle };
    }

    /// <summary>This map for a document whose nodes were renumbered: each node keeps its result and its origins move with the numbering; new nodes have none until revisited.</summary>
    public HiddenMap Remap(Document doc, int[] newToOld, int[] oldToNew)
    {
        int n = doc.NodeCount;
        int Origin(int v) => v >= 0 && v < oldToNew.Length && oldToNew[v] >= 0 ? oldToNew[v] : 0;
        return new HiddenMap(doc, _all.Remap(newToOld, n), _own.Remap(newToOld, n), _hardOrigin.Remap(newToOld, n, Origin), _ariaOrigin.Remap(newToOld, n, Origin), _inertOrigin.Remap(newToOld, n, Origin)) { _noscriptFollowsStyle = _noscriptFollowsStyle };
    }

    /// <summary>
    /// Works out one node again, as <see cref="Compute"/> does, from the parent's stored result (so parents are revisited first). Returns true
    /// when the node's result, with its origins, differs from the one it had. Origins are cleared first, as a fresh map has none for a node
    /// that is not hidden.
    /// </summary>
    public bool Revisit(Node n, DocumentStyles styles)
    {
        int i = n.Index;
        HiddenReasons all = _all[i];
        HiddenReasons own = _own[i];
        int hard = _hardOrigin[i];
        int aria = _ariaOrigin[i];
        int inert = _inertOrigin[i];
        _hardOrigin[i] = 0;
        _ariaOrigin[i] = 0;
        _inertOrigin[i] = 0;
        Visit(n, styles, false);
        return all != _all[i] || own != _own[i] || hard != _hardOrigin[i] || aria != _ariaOrigin[i] || inert != _inertOrigin[i];
    }

    public static HiddenMap Compute(Document doc, DocumentStyles styles, System.Threading.CancellationToken ct, Rendered.RenderedFacts? facts = null, bool noscriptFollowsStyle = false)
    {
        var map = new HiddenMap(doc) { _noscriptFollowsStyle = noscriptFollowsStyle };
        map._facts = facts is not null && new System.Collections.Generic.HashSet<string>(facts.ComputedStyleNames, StringComparer.Ordinal).Contains("display") ? facts : null;
        // The flat tree is walked in preorder, so a parent is visited before its children. Light children that no slot took
        // (and fallback content of a slot that has assigned nodes) have no box: each such subtree is walked afterwards with a
        // root that is not rendered, so everything in it is too, yet its names and ids stay reachable.
        var detached = new System.Collections.Generic.List<Node>();
        int visited = 0;
        map.WalkTree(doc.Root, doc.Root.FlatFirstChild, styles, detached, false, ct, ref visited);
        for (int d = 0; d < detached.Count; d++)
        {
            map.WalkTree(detached[d], detached[d], styles, detached, true, ct, ref visited);
        }

        return map;
    }

    private void WalkTree(Node scope, Node start, DocumentStyles styles, System.Collections.Generic.List<Node> detached, bool detachedRoot, System.Threading.CancellationToken ct, ref int visited)
    {
        Node cur = start;
        while (!cur.IsNull)
        {
            if ((++visited & 1023) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (cur.IsElement || cur.Kind == NodeKind.Text)
            {
                Visit(cur, styles, detachedRoot && cur.Index == start.Index);
            }

            if (cur.IsElement)
            {
                FlatTree.AddDetachedChildren(cur, detached);
            }

            cur = FlatTree.NextInOrder(cur, scope, true);
        }
    }


    private void Visit(Node n, DocumentStyles styles, bool unslotted)
    {
        int i = n.Index;
        Node parent = n.FlatParent;
        int p = parent.Index;
        HiddenReasons inherited = parent.IsElement ? _all[p] & ~HiddenReasons.VisibilityHidden : HiddenReasons.None;
        HiddenReasons own = unslotted ? HiddenReasons.DisplayNone : HiddenReasons.None;

        if (n.IsElement)
        {
            ComputedStyle style = styles.GetStyle(n);
            if (!style.Display.IsRendered)
            {
                bool html = n.Namespace == ElementNamespace.Html;
                string? hidden = html ? n.GetAttribute("hidden") : null;
                if (n.LocalName == "template" && html)
                {
                    own |= HiddenReasons.Template;
                }
                else if (hidden is not null && !string.Equals(hidden, "until-found", StringComparison.OrdinalIgnoreCase)
                    && style.GetSource(CssIds.Display) is { Origin: StyleOrigin.UserAgent })
                {
                    own |= HiddenReasons.HiddenAttribute;
                }
                else if (!(html && n.LocalName == "area" && style.GetSource(CssIds.Display) is { Origin: StyleOrigin.UserAgent } && HasMapAncestor(n)))
                {
                    // An area of an image map is exposed although the rendering rules give it display: none.
                    own |= HiddenReasons.DisplayNone;
                }
            }

            if (!_noscriptFollowsStyle && n.Namespace == ElementNamespace.Html && n.LocalName == "noscript" && (own & NotRenderedMask) == 0)
            {
                // HTML section 15.3.1: noscript is display: none when scripting is enabled, as it is in a browser (profile entry noscript-not-rendered).
                own |= HiddenReasons.DisplayNone;
            }

            // SVG 2 and MathML: style and script are never rendered, whatever display computes to (Chromium computes inline or block
            // for them and still leaves them out; profile entry svg-unrendered-elements).
            if (n.Namespace is ElementNamespace.Svg or ElementNamespace.MathMl && n.LocalName is "style" or "script")
            {
                own |= HiddenReasons.DisplayNone;
            }

            if ((own & NotRenderedMask) == 0 && (inherited & NotRenderedMask) == 0 && NoBoxDespiteStyle(n, style))
            {
                // Profile entry layout-hidden: the capture says the element has no box although the cascade renders it.
                own |= HiddenReasons.DisplayNone;
            }

            if (style.Visibility != VisibilityValue.Visible)
            {
                own |= HiddenReasons.VisibilityHidden;
            }

            if (HasToken(n.GetAttribute("aria-hidden"), "true"))
            {
                own |= HiddenReasons.AriaHidden;
            }

            if (n.Namespace == ElementNamespace.Html && n.HasAttribute("inert"))
            {
                own |= HiddenReasons.Inert;
            }
        }

        if (parent.IsElement)
        {
            // HTML section 4.11.1: the contents of a details element that is not open are not rendered, but its first summary is.
            if (parent.Namespace == ElementNamespace.Html && parent.LocalName == "details" && !parent.HasAttribute("open") && !IsFirstSummary(n))
            {
                own |= HiddenReasons.ClosedDetails;
            }

            // CSS Containment 2 section 4.2: content-visibility: hidden skips the contents of the element.
            if (inherited == HiddenReasons.None || (inherited & NotRenderedMask) == 0)
            {
                if (styles.GetStyle(parent).GetValue(ContentVisibilityId) is { Text: "hidden" })
                {
                    own |= HiddenReasons.ContentVisibilityHidden;
                }
            }
        }

        _own[i] = own;
        _all[i] = own | inherited;
        HiddenReasons all = _all[i];
        if ((all & NotRenderedMask) != 0)
        {
            _hardOrigin[i] = (own & NotRenderedMask) != 0 ? OriginForOwnHard(n, own, p) : _hardOrigin[p];
        }

        if ((all & HiddenReasons.AriaHidden) != 0)
        {
            _ariaOrigin[i] = (own & HiddenReasons.AriaHidden) != 0 ? i : _ariaOrigin[p];
        }

        if ((all & HiddenReasons.Inert) != 0)
        {
            _inertOrigin[i] = (own & HiddenReasons.Inert) != 0 ? i : _inertOrigin[p];
        }

        if (n.Kind == NodeKind.Text)
        {
            // A text node is as visible as its parent element.
            if (parent.IsElement && (_all[p] & HiddenReasons.VisibilityHidden) != 0)
            {
                _all[i] |= HiddenReasons.VisibilityHidden;
            }
        }
    }

    /// <summary>
    /// True when rendered facts say the element generated no box although its style renders it. Exempt: <c>display: contents</c>
    /// (it never has one), the options of a select (they live in the control's user-agent tree), image-map areas, and anything
    /// that is not an HTML element (SVG and MathML internals have no boxes of their own).
    /// </summary>
    private bool NoBoxDespiteStyle(Node n, ComputedStyle style)
    {
        if (_facts is null || n.Namespace != ElementNamespace.Html || style.Display.Kind == DisplayKind.Contents || !style.Display.IsRendered)
        {
            return false;
        }

        if (n.LocalName is "option" or "optgroup" or "area" or "map" or "slot" or "html" or "body" || !_facts.TryGet(n, out Rendered.NodeFacts f))
        {
            return false;
        }

        return !f.HasLayout;
    }

    private static bool HasMapAncestor(Node n)
    {
        for (Node p = n.FlatParent; !p.IsNull; p = p.FlatParent)
        {
            if (p.IsElement && p.Namespace == ElementNamespace.Html && p.LocalName == "map")
            {
                return true;
            }
        }

        return false;
    }

    private static int OriginForOwnHard(Node n, HiddenReasons own, int parentIndex)
    {
        // Closed details and content-visibility are set by the parent; the others by the node itself.
        return (own & (HiddenReasons.ClosedDetails | HiddenReasons.ContentVisibilityHidden)) != 0 && (own & (HiddenReasons.DisplayNone | HiddenReasons.HiddenAttribute | HiddenReasons.Template)) == 0
            ? parentIndex
            : n.Index;
    }

    private static bool IsFirstSummary(Node n)
    {
        if (!n.IsElement || n.Namespace != ElementNamespace.Html || n.LocalName != "summary")
        {
            return false;
        }

        for (Node s = n.FlatPreviousSibling; !s.IsNull; s = s.FlatPreviousSibling)
        {
            if (s.IsElement && s.Namespace == ElementNamespace.Html && s.LocalName == "summary")
            {
                return false;
            }
        }

        return true;
    }

    internal static bool HasToken(string? value, string token) => value is not null && string.Equals(value.Trim(' ', '\t', '\n', '\f', '\r'), token, StringComparison.OrdinalIgnoreCase);

    public HiddenReasons Reasons(int index) => _all[index];

    public HiddenReasons Own(int index) => _own[index];

    /// <summary>True when the node generates no object in the tree.</summary>
    public bool NotRendered(int index) => (_all[index] & NotRenderedMask) != 0;

    public HiddenInfo Get(Node n)
    {
        int i = n.Index;
        HiddenReasons r = _all[i];
        if (r == HiddenReasons.None)
        {
            return new HiddenInfo(HiddenReasons.None, default, false);
        }

        var tmp = new HiddenInfo(r, default, false);
        int origin = tmp.Primary switch
        {
            HiddenReasons.AriaHidden => _ariaOrigin[i],
            HiddenReasons.Inert => _inertOrigin[i],
            HiddenReasons.VisibilityHidden => n.Kind == NodeKind.Text && !n.FlatParent.IsNull ? n.FlatParent.Index : i,
            _ => _hardOrigin[i],
        };
        return new HiddenInfo(r, _doc.GetNode(origin), origin != i);
    }
}
