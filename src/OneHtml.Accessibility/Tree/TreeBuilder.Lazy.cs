using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility.Aria;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

// A tree built lazily has its structure, ids, focus order and hidden status at once, and works the rest of a node out when it is first read, in
// four groups: the shape (role, ignored state), the properties (states, relations, labels, the position in a set, table positions), the text
// (name and description) and the findings. Each group gives the value an eager build gives. A group may need other nodes' groups (a node's
// disabled state comes from its parent's, a table's positions from its rows), which are worked out first, all under one lock, and published
// together when the outermost computation ends so no reader sees a value that a later step of the same computation still changes.
internal sealed partial class TreeBuilder
{
    // Flags in AxNode.Started beside the Need bits: the first part of the shape (roles, the checks that need no other node) started and finished.
    private const int RoleFieldsStarted = 1 << 8;
    private const int BaseStarted = 1 << 9;
    private const int BaseDone = 1 << 10;

    private bool _lazy;
    private int _lazyDepth;
    private readonly List<(AxNode Node, int Bits)> _batch = [];
    private readonly List<AxNode> _autofocusCandidates = [];
    private bool _autofocusResolved;
    private Dictionary<int, List<AxDiagnostic>>? _ownsDiagnostics;
    private readonly Dictionary<AxNode, AxNode?> _labelControls = [];
    private readonly HashSet<AxNode> _tablesStarted = [];
    private readonly Dictionary<(int Container, string Family, string? Extra), SetGroup> _setGroups = [];
    private Dictionary<(int Form, string Name), List<AxNode>>? _namedRadios;

    /// <summary>Whether this build leaves the work of each node to its first read.</summary>
    private bool UseLazyBuild()
    {
        if (_plan is not null || _opt.Facts is not null || _doc.NodeCount < _opt.LazyBuildThreshold)
        {
            return false;
        }

        return !NamesCouldReachALimit();
    }

    // Names are bounded by budgets shared over the tree; a build that could spend one must run in node order to spend it on the
    // same nodes. An estimate from above: each text is read once for every element over it that is named from its contents, and
    // each referenced element once for every reference to it.
    private bool NamesCouldReachALimit()
    {
        IReadOnlyList<AxNode> nodes = _tree.Nodes;
        var readers = new int[nodes.Count];
        long workLimit = _opt.NameWorkLimit(_doc.NodeCount);
        long work = nodes.Count * 8L;
        long text = 0;
        int cap = _opt.MaxNameLength;
        Dictionary<int, (long Nodes, long Text)>? referenced = null;
        for (int i = 1; i < nodes.Count && work < workLimit && text < NameComputer.MaxTotalLength; i++)
        {
            AxNode n = nodes[i];
            int above = n.Parent is { } p ? readers[p.IdRaw] : 0;
            readers[i] = above;
            if (n.Kind == AxNodeKind.Text)
            {
                int length = n.DomNode.Data.Length;
                work += above * (2L + (length / 64));
                text += above * (long)Math.Min(length, cap);
                continue;
            }

            if (n.Kind != AxNodeKind.Element)
            {
                continue;
            }

            Node el = n.DomNode;
            if (ReadsContents(el))
            {
                readers[i] = above + 1;
            }

            work += 2L * readers[i];
            foreach (Attr a in el.Attributes)
            {
                if (a.LocalName is "aria-label" or "aria-description" or "title" or "alt" or "value" or "placeholder")
                {
                    int length = a.Value.Length;
                    work += length / 64;
                    text += Math.Min(length, cap);
                }
                else if (a.LocalName is "aria-labelledby" or "aria-describedby")
                {
                    string ids = a.Value.ToString();
                    int pos = 0;
                    int count = 0;
                    while (work < workLimit && count++ < _opt.MaxIdReferences && OwnsMap.NextToken(ids, ref pos, out string id))
                    {
                        Node target = el.GetReferencedElement(id);
                        if (target.IsNull)
                        {
                            continue;
                        }

                        referenced ??= [];
                        if (!referenced.TryGetValue(target.Index, out (long Nodes, long Text) size))
                        {
                            referenced[target.Index] = size = SizeOf(target, workLimit);
                        }

                        work += (2 * size.Nodes) + (size.Text / 64);
                        text += Math.Min(size.Text, cap);
                    }
                }
            }
        }

        return work >= workLimit || text >= NameComputer.MaxTotalLength;
    }

    // True when a name may be put together from what the element holds.
    private bool ReadsContents(Node el)
    {
        NodeRole r = _roles[el];
        return r.Role is { NameFromContents: true } || r.ExplicitRole is { NameFromContents: true } || r.ImplicitRole is { NameFromContents: true }
            || (el.Namespace == ElementNamespace.Html && el.LocalName is "summary" or "dt" or "label");
    }

    private static (long Nodes, long Text) SizeOf(Node root, long most)
    {
        long count = 1;
        long length = 0;
        for (Node d = root.NextInDocumentOrder(root); !d.IsNull && count < most; d = d.NextInDocumentOrder(root))
        {
            count++;
            if (d.Kind == NodeKind.Text)
            {
                length += d.Data.Length;
            }
        }

        return (count, length);
    }

    private AccessibilityTree FinishLazy()
    {
        _lazy = true;
        // The tree outlives the call that built it: later work must not stop at that call's cancellation.
        _ct = CancellationToken.None;
        _names = new NameComputer(_doc, _styles, _hidden, _roles, _owns, _opt, _counters, CancellationToken.None);

        foreach (AxNode n in _tree.Nodes)
        {
            switch (n.Kind)
            {
                case AxNodeKind.Document:
                    ComputeDocument(n);
                    break;
                case AxNodeKind.Text:
                    n.Hidden = _hidden.Get(n.DomNode);
                    n.Pending = AxNode.NeedShape | AxNode.NeedProps | AxNode.NeedText | AxNode.NeedDiagnostics;
                    break;
                default:
                    Node el = n.DomNode;
                    n.Hidden = _hidden.Get(el);
                    InitFocus(n);
                    int need = AxNode.NeedShape | AxNode.NeedProps | AxNode.NeedText | AxNode.NeedDiagnostics;
                    if (el.Namespace == ElementNamespace.Html && el.LocalName == "option" && !n.FocusSkeleton.IsFocusable)
                    {
                        // Chromium counts the options of a select as focusable (profile entry option-focusable), which depends on the node's shape.
                        need |= AxNode.NeedFocus;
                    }

                    if (el.HasAttribute("autofocus"))
                    {
                        need |= AxNode.NeedAutofocus;
                        _autofocusCandidates.Add(n);
                    }

                    n.Pending = need;
                    break;
            }
        }

        foreach (AxDiagnostic d in _owns.Diagnostics)
        {
            if (_byDom[d.Node.Index] is { } owner)
            {
                _ownsDiagnostics ??= [];
                if (!_ownsDiagnostics.TryGetValue(d.Node.Index, out List<AxDiagnostic>? list))
                {
                    _ownsDiagnostics[d.Node.Index] = list = [];
                }

                list.Add(d);
                owner.Pending |= AxNode.NeedDiagnostics;
            }
            else
            {
                _diags.Add(d);
            }
        }

        ComputeFocusOrder();
        _tree.Profile = ComputeProfile();
        // Whether a name used CSS counters is found out when the profile is first read, so that a build does not look.
        _tree.MarkLazy(this);
        return _tree;
    }

    // ---- entry ----

    /// <summary>Works out a group of a lazily built node (and what it needs of others) and publishes everything finished, under the tree's lock.</summary>
    internal void Resolve(AxNode n, int bit)
    {
        lock (_tree.LazyLock)
        {
            _lazyDepth++;
            try
            {
                switch (bit)
                {
                    case AxNode.NeedShape:
                        EnsureShape(n);
                        break;
                    case AxNode.NeedProps:
                        EnsureProps(n);
                        break;
                    case AxNode.NeedText:
                        EnsureText(n);
                        break;
                    case AxNode.NeedDiagnostics:
                        EnsureDiagnostics(n);
                        break;
                    case AxNode.NeedFocus:
                        EnsureFocus(n);
                        break;
                    case AxNode.NeedAutofocus:
                        EnsureAutofocus();
                        break;
                }
            }
            finally
            {
                if (--_lazyDepth == 0)
                {
                    foreach ((AxNode node, int bits) in _batch)
                    {
                        node.Publish(bits);
                    }

                    _batch.Clear();
                }
            }
        }
    }

    private static bool Begin(AxNode n, int bit)
    {
        if ((n.Started & bit) != 0)
        {
            return false;
        }

        n.Started |= bit;
        return true;
    }

    private void Finish(AxNode n, int bit) => _batch.Add((n, bit));

    // ---- shape ----

    private void EnsureRoleFields(AxNode n)
    {
        if (n.Kind == AxNodeKind.Element && (n.Started & RoleFieldsStarted) == 0)
        {
            n.Started |= RoleFieldsStarted;
            ElementRoleFields(n);
        }
    }

    /// <summary>The roles and the ignored state before the two rules that read other nodes (an svg's content, a label that holds only text).</summary>
    private void EnsureBase(AxNode n)
    {
        if ((n.Started & BaseStarted) != 0)
        {
            return;
        }

        n.Started |= BaseStarted;
        try
        {
            if (n.Kind == AxNodeKind.Text)
            {
                ComputeTextShape(n);
            }
            else if (n.Kind == AxNodeKind.Element)
            {
                EnsureRoleFields(n);
                ElementShapeFinish(n);
            }

            n.Started |= BaseDone;
        }
        catch
        {
            n.Started &= ~(BaseStarted | RoleFieldsStarted);
            throw;
        }
    }

    private void EnsureShape(AxNode n)
    {
        if ((n.Started & AxNode.NeedShape) != 0 || ((n.Started & BaseStarted) != 0 && (n.Started & BaseDone) == 0))
        {
            return;
        }

        n.Started |= AxNode.NeedShape;
        try
        {
            EnsureBase(n);
            AdjustShape(n);
        }
        catch
        {
            n.Started &= ~AxNode.NeedShape;
            throw;
        }

        Finish(n, AxNode.NeedShape);
    }

    private void AdjustShape(AxNode n)
    {
        if (n.Kind == AxNodeKind.Element && n.InternalRoleRaw == "image" && !n.IgnoredRaw)
        {
            ResolveSvgRoot(n);
        }

        // A label that holds only text and labels a checkbox or radio button is ignored, and so is its text (profile entry label-for).
        if (n.Kind == AxNodeKind.Element && n.DomNode is { Namespace: ElementNamespace.Html, LocalName: "label" } && LabelForApplies(n, out _))
        {
            n.SetIgnoredByLabel(["labelFor"]);
        }
        else if (n.Parent is { Kind: AxNodeKind.Element } parent && parent.DomNode is { Namespace: ElementNamespace.Html, LocalName: "label" }
            && LabelForApplies(parent, out AxNode? control) && !ReferenceEquals(control, n))
        {
            n.SetIgnoredByLabel(["presentationalRole"]);
        }
    }

    private bool LabelForApplies(AxNode label, out AxNode? control)
    {
        if (_labelControls.TryGetValue(label, out control))
        {
            return control is not null;
        }

        // An entry before the work is done ends a read of the label from inside it.
        _labelControls[label] = null;
        control = null;
        EnsureBase(label);
        if (label.IgnoredRaw || label.InternalRoleRaw != "LabelText")
        {
            return false;
        }

        Node target = _names.LabelTargetOf(label.DomNode);
        if (target.IsNull || _byDom[target.Index] is not { Kind: AxNodeKind.Element } c)
        {
            return false;
        }

        EnsureBase(c);
        if (c.IgnoredRaw || c.RoleRaw is not ("checkbox" or "radio") || c.DomNode.LocalName != "input")
        {
            return false;
        }

        // The label's contents: text, and the control itself when the label wraps it.
        for (Node d = label.DomNode.FlatFirstChild; !d.IsNull; d = d.FlatNextSibling)
        {
            if (d.IsElement && d.Index != c.DomNode.Index)
            {
                return false;
            }
        }

        int texts = 0;
        foreach (AxNode child in label.Children)
        {
            if (child == c)
            {
                continue;
            }

            if (child.Kind != AxNodeKind.Text)
            {
                return false;
            }

            EnsureBase(child);
            if (child.IgnoredRaw)
            {
                return false;
            }

            texts++;
        }

        if (texts == 0)
        {
            return false;
        }

        _labelControls[label] = c;
        control = c;
        return true;
    }

    private void ResolveSvgRoot(AxNode n)
    {
        bool nested = FlatTree.ParentElement(n.DomNode) is { IsNull: false } parent && parent.Namespace == ElementNamespace.Svg;
        if ((n.DomNode.FlatFirstChild.IsNull || nested) && n.Name.IsEmpty)
        {
            n.InternalRole = null;
            n.IsIgnored = true;
            n.IgnoredReasons = ["uninteresting"];
        }
        else if (HasExposedContentLazily(n))
        {
            n.InternalRole = "SvgRoot";
        }
    }

    private bool HasExposedContentLazily(AxNode root)
    {
        var stack = new Stack<AxNode>();
        foreach (AxNode c in root.Children)
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            AxNode c = stack.Pop();
            bool nestedSvg = c.Kind == AxNodeKind.Element && c.DomNode.Namespace == ElementNamespace.Svg && c.DomNode.LocalName == "svg";
            if (!nestedSvg)
            {
                EnsureBase(c);
                // The state before the label rule, which an eager build applies after the svg roots.
                if (!c.BaseIgnoredRaw)
                {
                    return true;
                }
            }

            foreach (AxNode g in c.Children)
            {
                stack.Push(g);
            }
        }

        return false;
    }

    // ---- text ----

    private void EnsureText(AxNode n)
    {
        if (n.Kind == AxNodeKind.Text)
        {
            // A text node's text is part of its shape.
            EnsureShape(n);
            if (Begin(n, AxNode.NeedText))
            {
                Finish(n, AxNode.NeedText);
            }

            return;
        }

        if (!Begin(n, AxNode.NeedText))
        {
            return;
        }

        try
        {
            EnsureRoleFields(n);
            ElementText(n);
        }
        catch
        {
            n.Started &= ~AxNode.NeedText;
            throw;
        }

        Finish(n, AxNode.NeedText);
    }

    // ---- properties ----

    private void EnsureProps(AxNode n)
    {
        // A node's disabled state and editability come from its parent's, so the parents go first (without recursion on the depth).
        List<AxNode>? chain = null;
        for (AxNode? x = n; x is not null && (x.Started & AxNode.NeedProps) == 0 && (x.Pending & AxNode.NeedProps) != 0; x = x.Parent)
        {
            (chain ??= []).Add(x);
        }

        if (chain is null)
        {
            return;
        }

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            PropsOne(chain[i]);
        }
    }

    private void PropsOne(AxNode n)
    {
        if (!Begin(n, AxNode.NeedProps))
        {
            return;
        }

        try
        {
            if (n.Kind == AxNodeKind.Text)
            {
                ComputeTextProps(n);
            }
            else
            {
                EnsureRoleFields(n);
                ElementProps(n);
                ListItemLevel(n);
                SetPosition(n);
                GridPosition(n);
            }
        }
        catch
        {
            n.Started &= ~AxNode.NeedProps;
            throw;
        }

        Finish(n, AxNode.NeedProps);
    }

    /// <summary>Chromium gives each list item the number of list ancestors as its level and a tree item one more than its groups (profile entries list-item-level, treeitem-level).</summary>
    private static void ListItemLevel(AxNode n)
    {
        if (n.Role == "treeitem" && n.States.Level is null)
        {
            int groups = 0;
            for (AxNode? p = n.Parent; p is not null; p = p.Parent)
            {
                if (p.Role == "group")
                {
                    groups++;
                }
            }

            n.States.Level = groups + 1;
            return;
        }

        if (!(n.Role == "listitem" || n.InternalRole == "listitem") || n.States.Level is not null)
        {
            return;
        }

        int depth = 0;
        for (AxNode? p = n.Parent; p is not null; p = p.Parent)
        {
            if (p.Role == "list" && p.InternalRole is null)
            {
                depth++;
            }
        }

        n.States.Level = Math.Max(1, depth);
    }

    /// <summary>The position and size of every member of one set, worked out together from what the members were given.</summary>
    private sealed class SetGroup
    {
        public readonly Dictionary<AxNode, int> Index = [];
        public int[] Pos = [];
        public int Size;
    }

    private void SetPosition(AxNode n)
    {
        if (n.IsIgnored || SetFamily(n.Role) is not { } family)
        {
            return;
        }

        if (family == "article" && n.Parent?.Role != "feed")
        {
            return;
        }

        Node el = n.DomNode;
        (int, string, string?) key;
        AxNode? container = null;
        string? name = null;
        if (family == "radio" && el.Namespace == ElementNamespace.Html && el.LocalName == "input" && el.GetAttribute("name") is { Length: > 0 } rname)
        {
            // A native radio button belongs to the group of the same name in its form (HTML section 4.10.5.1.18).
            name = rname;
            key = (FormOwnerIndex(el), family, rname);
        }
        else
        {
            container = ContainerOf(n, family);
            key = (container?.DomNode.Index ?? -1, family, null);
        }

        if (!_setGroups.TryGetValue(key, out SetGroup? group))
        {
            var members = new List<AxNode>();
            if (name is not null)
            {
                members = NamedRadios().GetValueOrDefault((key.Item1, name)) ?? members;
            }
            else
            {
                SetMembers(container ?? _tree.Root, family, members);
            }

            group = new SetGroup { Pos = new int[members.Count] };
            // The size is the first size an author gave (not -1, which says unknown), else the number of members.
            int size = members.Count;
            bool sized = false;
            var givenPos = new int?[members.Count];
            for (int i = 0; i < members.Count; i++)
            {
                StateBuilder.GivenSet(members[i].DomNode, members[i].AriaRole, out givenPos[i], out int? givenSize);
                if (!sized && givenSize is >= 0)
                {
                    size = givenSize.Value;
                    sized = true;
                }
            }

            int prev = 0;
            for (int i = 0; i < members.Count; i++)
            {
                int pos = givenPos[i] ?? prev + 1;
                prev = pos;
                group.Pos[i] = pos;
                group.Index[members[i]] = i;
            }

            group.Size = size;
            _setGroups[key] = group;
        }

        if (!group.Index.TryGetValue(n, out int at))
        {
            return;
        }

        AxStates s = n.States;
        if (s.PosInSet is null)
        {
            s.PosInSet = group.Pos[at];
            s.PosInSetComputed = true;
        }

        if (s.SetSize is null)
        {
            s.SetSize = group.Size;
            s.SetSizeComputed = true;
        }

        if (s.SetSize == -1)
        {
            s.SetSize = null;
        }
    }

    /// <summary>The members of a set under a container, in tree order: those reached through ignored, generic and presentational nodes. Radio buttons that belong to a named group are in that group.</summary>
    private static void SetMembers(AxNode container, string family, List<AxNode> into)
    {
        var stack = new Stack<AxNode>();
        IReadOnlyList<AxNode> kids = container.Children;
        for (int i = kids.Count - 1; i >= 0; i--)
        {
            stack.Push(kids[i]);
        }

        while (stack.Count > 0)
        {
            AxNode x = stack.Pop();
            if (x.Kind != AxNodeKind.Element)
            {
                continue;
            }

            if (!x.IsIgnored && SetFamily(x.Role) == family)
            {
                bool namedRadio = family == "radio" && x.DomNode.Namespace == ElementNamespace.Html && x.DomNode.LocalName == "input" && x.DomNode.GetAttribute("name") is { Length: > 0 };
                if (!namedRadio && !(family == "article" && x.Parent?.Role != "feed"))
                {
                    into.Add(x);
                }

                continue;
            }

            if (x.IsIgnored || x.Role is "generic" or "none" || (x.Role == "group" && family is "treeitem" or "menuitem"))
            {
                IReadOnlyList<AxNode> ch = x.Children;
                for (int i = ch.Count - 1; i >= 0; i--)
                {
                    stack.Push(ch[i]);
                }
            }
        }
    }

    private Dictionary<(int Form, string Name), List<AxNode>> NamedRadios()
    {
        if (_namedRadios is not null)
        {
            return _namedRadios;
        }

        var groups = new Dictionary<(int, string), List<AxNode>>();
        foreach (AxNode m in _tree.Nodes)
        {
            if (m.Kind != AxNodeKind.Element || m.DomNode.Namespace != ElementNamespace.Html || m.DomNode.LocalName != "input"
                || m.DomNode.GetAttribute("name") is not { Length: > 0 } rname || m.IsIgnored || SetFamily(m.Role) != "radio")
            {
                continue;
            }

            var k = (FormOwnerIndex(m.DomNode), rname);
            if (!groups.TryGetValue(k, out List<AxNode>? l))
            {
                groups[k] = l = [];
            }

            l.Add(m);
        }

        return _namedRadios = groups;
    }

    /// <summary>
    /// What a table's pass works out for its rows and cells, kept beside the nodes until each is read: the pass needs only what the author gave,
    /// so it does not build the states of every cell of a long table to number them.
    /// </summary>
    private sealed class GridFills : GridPositions.IModel
    {
        public struct Fill
        {
            public int? RowIndex;
            public int? ColIndex;
            public int? RowSpan;
            public int? ColSpan;
            public int? RowCount;
            public int? ColCount;
        }

        public readonly Dictionary<AxNode, Fill> Values = [];

        public GridPositions.Given GivenOf(AxNode n)
        {
            StateBuilder.GivenGrid(n.DomNode, n.AriaRole, out int? rowIndex, out int? colIndex, out int? rowSpan, out int? colSpan);
            return new GridPositions.Given(rowIndex, colIndex, rowSpan, colSpan);
        }

        private ref Fill Of(AxNode n) => ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(Values, n, out _);

        public void RowIndex(AxNode n, int v) => Of(n).RowIndex = v;

        public void ColIndex(AxNode n, int v) => Of(n).ColIndex = v;

        public void RowSpan(AxNode n, int v) => Of(n).RowSpan = v;

        public void ColSpan(AxNode n, int v) => Of(n).ColSpan = v;

        public void RowCount(AxNode table, int v) => Of(table).RowCount = v;

        public void ColCount(AxNode table, int v) => Of(table).ColCount = v;
    }

    private readonly GridFills _gridFills = new();

    private void GridPosition(AxNode n)
    {
        if (n.Role is not ("table" or "grid" or "treegrid" or "row" or "cell" or "gridcell" or "columnheader" or "rowheader"))
        {
            return;
        }

        // The table whose pass reaches this node: the nearest ancestor with a table role, however it is ignored.
        AxNode? table = null;
        for (AxNode? p = n; p is not null; p = p.Parent)
        {
            if (p.Kind == AxNodeKind.Element && GridPositions.IsTable(p.Role))
            {
                table = p;
                break;
            }
        }

        if (table is not null && !table.IsIgnored && _tablesStarted.Add(table))
        {
            GridPositions.One(table, _gridFills);
        }

        if (_gridFills.Values.TryGetValue(n, out GridFills.Fill f))
        {
            AxStates s = n.States;
            if (f.RowIndex is { } ri)
            {
                s.FillRowIndex(ri);
            }

            if (f.ColIndex is { } ci)
            {
                s.FillColIndex(ci);
            }

            if (f.RowSpan is { } rs)
            {
                s.FillRowSpan(rs);
            }

            if (f.ColSpan is { } cs)
            {
                s.FillColSpan(cs);
            }

            if (f.RowCount is { } rc)
            {
                s.FillRowCount(rc);
            }

            if (f.ColCount is { } cc)
            {
                s.FillColCount(cc);
            }
        }
    }

    // ---- focus and autofocus ----

    private void EnsureFocus(AxNode n)
    {
        if (!Begin(n, AxNode.NeedFocus))
        {
            return;
        }

        try
        {
            if (n.Role == "option" && n.DomNode.LocalName == "option" && !FormReads.Disabled(n.DomNode, _stateHelpers.Form) && !n.IsIgnored
                && n.Parent is { } p && p.Role is "combobox" or "listbox" or "group" or "MenuListPopup")
            {
                n.Focus = n.FocusSkeleton with { IsFocusable = true };
            }
        }
        catch
        {
            n.Started &= ~AxNode.NeedFocus;
            throw;
        }

        Finish(n, AxNode.NeedFocus);
    }

    private void EnsureAutofocus()
    {
        if (_autofocusResolved)
        {
            return;
        }

        _autofocusResolved = true;
        foreach (AxNode c in _autofocusCandidates)
        {
            if (!c.IsIgnored && c.Focus.IsFocusable)
            {
                c.IsAutofocus = true;
                break;
            }
        }

        foreach (AxNode c in _autofocusCandidates)
        {
            Finish(c, AxNode.NeedAutofocus);
        }
    }

    // ---- findings ----

    private void EnsureDiagnostics(AxNode n)
    {
        if (!Begin(n, AxNode.NeedDiagnostics))
        {
            return;
        }

        try
        {
            if (n.Kind == AxNodeKind.Element)
            {
                EnsureProps(n);
                CheckRequiredContext(n);
                CheckRequiredOwned(n);
                CollectOne(n);
            }

            if (_ownsDiagnostics?.GetValueOrDefault(n.DomNode.Index) is { } own)
            {
                foreach (AxDiagnostic d in own)
                {
                    n.AddDiagnostic(d);
                }
            }
        }
        catch
        {
            n.Started &= ~AxNode.NeedDiagnostics;
            throw;
        }

        Finish(n, AxNode.NeedDiagnostics);
    }

    private static void CheckRequiredContext(AxNode node)
    {
        if (node.AriaRole is not { } role || node.IsIgnored || role.RequiredContext.Count == 0)
        {
            return;
        }

        for (AxNode? a = node.Parent; a is not null; a = a.Parent)
        {
            if (a.AriaRole is { } ar)
            {
                foreach (string ctx in role.RequiredContext)
                {
                    if (ar.Name == ctx)
                    {
                        return;
                    }
                }
            }
        }

        node.AddDiagnostic(new AxDiagnostic(AxDiagnosticKind.MissingRequiredContext, node.DomNode, null, role.Name, "The role " + role.Name + " requires a parent with the role " + string.Join(" or ", role.RequiredContext) + "."));
    }

    private void CheckRequiredOwned(AxNode node)
    {
        if (node.AriaRole is not { } role || node.IsIgnored || role.RequiredOwned.Count == 0 || role.Name == "combobox" || node.States.Busy)
        {
            return;
        }

        Dictionary<string, int> roleIds = RoleIds;
        var wanted = new HashSet<string>(StringComparer.Ordinal);
        foreach (IReadOnlyList<string> chain in role.RequiredOwned)
        {
            if (chain.Count > 0 && roleIds.ContainsKey(chain[^1]))
            {
                wanted.Add(chain[^1]);
            }
        }

        if (wanted.Count > 0 && HasDescendantWithRoleLazily(node, wanted))
        {
            return;
        }

        var names = new List<string>();
        foreach (IReadOnlyList<string> chain in role.RequiredOwned)
        {
            if (chain.Count > 0)
            {
                names.Add(chain[^1]);
            }
        }

        node.AddDiagnostic(new AxDiagnostic(AxDiagnosticKind.MissingRequiredOwnedElements, node.DomNode, null, role.Name, "The role " + role.Name + " requires owned elements with the role " + string.Join(" or ", names) + "."));
    }

    /// <summary>True when a node below has one of the roles, ignored or not; stops at the first.</summary>
    private bool HasDescendantWithRoleLazily(AxNode root, HashSet<string> roles)
    {
        var stack = new Stack<AxNode>();
        for (int i = root.Children.Count - 1; i >= 0; i--)
        {
            stack.Push(root.Children[i]);
        }

        while (stack.Count > 0)
        {
            AxNode x = stack.Pop();
            if (x.Kind != AxNodeKind.Element)
            {
                continue;
            }

            if (ResolveRole(x.DomNode, _roles[x.DomNode], out _, out _) is { } r && roles.Contains(r.Name))
            {
                return true;
            }

            IReadOnlyList<AxNode> ch = x.Children;
            for (int i = ch.Count - 1; i >= 0; i--)
            {
                stack.Push(ch[i]);
            }
        }

        return false;
    }

    private void CollectOne(AxNode n)
    {
        HiddenReasons r = n.Hidden.Reasons;
        NodeRole nr = _roles[n.DomNode];
        if ((r & HiddenReasons.AriaHidden) != 0 && nr.IsFocusable && !nr.IsDisabled && (r & (HiddenMap.NotRenderedMask | HiddenReasons.VisibilityHidden | HiddenReasons.Inert)) == 0)
        {
            n.AddDiagnostic(new AxDiagnostic(AxDiagnosticKind.FocusableUnderAriaHidden, n.DomNode, "aria-hidden", null, "A focusable element is hidden from assistive technology by aria-hidden, so a keyboard user can reach something that is not announced."));
        }

        if (!n.IsIgnored && n.Name.IsEmpty && n.AriaRole is { } role)
        {
            if (IsInteractive(role.Name))
            {
                n.AddDiagnostic(new AxDiagnostic(AxDiagnosticKind.NamelessInteractive, n.DomNode, null, role.Name, "This " + role.Name + " has no accessible name."));
            }
            else if (role.NameRequired)
            {
                n.AddDiagnostic(new AxDiagnostic(AxDiagnosticKind.EmptyNameRequired, n.DomNode, null, role.Name, "The role " + role.Name + " requires an accessible name."));
            }
        }
    }

    /// <summary>The findings that belong to the tree and not to a node, once every node's are known: findings of owned elements that are not rendered, and the work limit.</summary>
    internal IReadOnlyList<AxDiagnostic> TreeDiagnostics()
    {
        var list = new List<AxDiagnostic>(_diags);
        if (_names.LimitReached)
        {
            _tree.LimitReached = true;
            list.Add(new AxDiagnostic(AxDiagnosticKind.LimitExceeded, _doc.Root, null, null, "A limit on name computation was reached; some names are incomplete."));
        }

        return list;
    }

    /// <summary>
    /// True when an element could have a CSS counter in a name: some rendered element's <c>::before</c> or <c>::after</c> has a <c>counter()</c> in
    /// its content. A tree whose names might have used counters is not patched (a counter's value moves with edits far away).
    /// </summary>
    internal bool CountersMayBeUsed()
    {
        foreach (AxNode n in _tree.Nodes)
        {
            if (n.Kind != AxNodeKind.Element)
            {
                continue;
            }

            for (int k = 0; k < 2; k++)
            {
                PseudoElementKind kind = k == 0 ? PseudoElementKind.Before : PseudoElementKind.After;
                ComputedStyle? ps = _styles.HasGeneratedContent(n.DomNode, kind) ? _styles.GetPseudoStyle(n.DomNode, kind) : null;
                if (ps?.Content is { IsNone: false, IsNormal: false } content)
                {
                    foreach (ContentItem item in content.HasAlternativeText ? content.AlternativeText : content.Items)
                    {
                        if (item.Kind == ContentItemKind.Counter)
                        {
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }
}
