using System;
using System.Collections.Generic;

using RecursiveAI.OneHtml.Accessibility.Tree;

namespace RecursiveAI.OneHtml.Accessibility;

/// <summary>
/// Why the position values of a node's <see cref="AxStates"/> may be out of date, and where to work them out: a node of a patched tree whose
/// set or table gained, lost or moved members.
/// </summary>
internal sealed class PositionSource
{
    /// <summary>Stands for "pending in the tree this node was carried over from", until the tree that carries it over names itself.</summary>
    public static readonly PositionSource Inherited = new(null!, null!, true);

    public PositionSource(AccessibilityTree tree, AxNode node, bool forced)
    {
        Tree = tree;
        Node = node;
        Forced = forced;
    }

    public AccessibilityTree Tree { get; }

    public AxNode Node { get; }

    /// <summary>True when the values are worked out whatever the set or table, because an earlier tree left them pending and nothing says whether this edit reached them.</summary>
    public bool Forced { get; }
}

public sealed partial class AccessibilityTree
{
    // What an edit that added, removed or moved nodes reached: the sets (container index, family) that changed members and the tables (index) whose
    // rows or cells changed. A node in one of them has its position values worked out when they are first read.
    internal HashSet<(int Container, string Family)>? TouchedSets { get; set; }

    internal HashSet<int>? TouchedTables { get; set; }

    private bool AnyTouched => TouchedSets is { Count: > 0 } || TouchedTables is { Count: > 0 };

    private sealed class SetTable
    {
        public readonly Dictionary<int, int> IndexOf = [];
        public int[] Pos = [];
        public int Size;
    }

    private Dictionary<(int, string), SetTable>? _setTables;
    private Dictionary<AxNode, GridFills>? _gridTables;

    private static bool HasPositions(AxNode n) =>
        n.Kind == AxNodeKind.Element && !n.IsIgnored && (TreeBuilder.GridFamily(n.Role) || TreeBuilder.SetFamilyOf(n.Role) is not null);

    /// <summary>The states a node of this tree takes over from the earlier tree's node it wraps: shared, unless its positions may be out of date.</summary>
    private AxStates WrapStates(AxNode n, AxNode from)
    {
        AxStates s = from.States;
        bool pending = s.PendingPositions is not null;
        if (!pending && !(AnyTouched && HasPositions(from)))
        {
            return s;
        }

        AxStates mine = s.Clone();
        mine.PendingPositions = new PositionSource(this, n, pending);
        return mine;
    }

    /// <summary>Marks the nodes a patch made, and the nodes it already carried over while it ran, so their position values are worked out when first read.</summary>
    internal void AttachPositions(IEnumerable<AxNode> made)
    {
        bool any = AnyTouched;
        if (any && _wrapped is not null)
        {
            // Nodes wrapped before the sets and tables the edit reached were known have the earlier tree's values.
            foreach (AxNode w in _wrapped.Values)
            {
                if (w.States.PendingPositions is null && HasPositions(w))
                {
                    AxStates copy = w.States.Clone();
                    copy.PendingPositions = new PositionSource(this, w, false);
                    w.States = copy;
                }
            }
        }

        foreach (AxNode n in made)
        {
            if (n.Kind != AxNodeKind.Element)
            {
                continue;
            }

            AxStates s = n.States;
            if (s.PendingPositions is not null)
            {
                s.PendingPositions = new PositionSource(this, n, true);
            }
            else if (any && HasPositions(n))
            {
                s.PendingPositions = new PositionSource(this, n, false);
            }
        }
    }

    /// <summary>
    /// Works out the position and size in a set, or the row and column positions in a table, of a node whose set or table an edit changed, as a
    /// whole build works them out: for the set or table only, once, however many of its members are read.
    /// </summary>
    internal void SettlePositions(PositionSource source, AxStates states)
    {
        lock (_lazyLock)
        {
            if (states.PendingPositions is null)
            {
                return;
            }

            AxNode n = source.Node;
            if (n.Kind == AxNodeKind.Element && !n.IsIgnored)
            {
                if (TreeBuilder.SetFamilyOf(n.Role) is { } family)
                {
                    SettleSet(n, states, family, source.Forced);
                }
                else if (TreeBuilder.GridFamily(n.Role))
                {
                    SettleGrid(n, states, source.Forced);
                }
            }

            states.PendingPositions = null;
        }
    }

    private void SettleSet(AxNode n, AxStates states, string family, bool forced)
    {
        if (family == "article" && n.Parent?.Role != "feed")
        {
            return;
        }

        AxNode? container = TreeBuilder.ContainerOf(n, family);
        (int, string) key = (container?.DomNode.Index ?? -1, family);
        if (!forced && TouchedSets?.Contains(key) != true)
        {
            return;
        }

        _setTables ??= [];
        if (!_setTables.TryGetValue(key, out SetTable? table))
        {
            var members = new List<AxNode>();
            TreeBuilder.Members(container ?? Root, family, members);
            table = new SetTable { Pos = new int[members.Count], Size = members.Count };
            bool sized = false;
            int prev = 0;
            for (int i = 0; i < members.Count; i++)
            {
                StateBuilder.GivenSet(members[i].DomNode, members[i].AriaRole, out int? givenPos, out int? givenSize);
                if (!sized && givenSize is >= 0)
                {
                    table.Size = givenSize.Value;
                    sized = true;
                }

                int pos = givenPos ?? prev + 1;
                prev = pos;
                table.Pos[i] = pos;
                table.IndexOf[members[i].DomNode.Index] = i;
            }

            _setTables[key] = table;
        }

        if (!table.IndexOf.TryGetValue(n.DomNode.Index, out int at))
        {
            return;
        }

        StateBuilder.GivenSet(n.DomNode, n.AriaRole, out int? gp, out int? gs);
        states.PosInSet = gp ?? table.Pos[at];
        states.PosInSetComputed = gp is null;
        if (gs is >= 0)
        {
            states.SetSize = gs;
            states.SetSizeComputed = false;
        }
        else if (gs == -1)
        {
            states.SetSize = null;
            states.SetSizeComputed = false;
        }
        else
        {
            states.SetSize = table.Size;
            states.SetSizeComputed = true;
        }
    }

    private void SettleGrid(AxNode n, AxStates states, bool forced)
    {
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

        // A row or cell outside any table has no positions, as in a whole build; one that was read again took its earlier values over.
        if (table is null || table.IsIgnored)
        {
            states.ForgetComputedPositions();
            return;
        }

        if (!forced && TouchedTables?.Contains(table.DomNode.Index) != true)
        {
            return;
        }

        _gridTables ??= [];
        if (!_gridTables.TryGetValue(table, out GridFills? fills))
        {
            fills = new GridFills();
            GridPositions.One(table, fills);
            _gridTables[table] = fills;
        }

        states.ForgetComputedPositions();
        if (fills.Values.TryGetValue(n, out GridFills.Fill f))
        {
            if (f.RowIndex is { } ri) states.FillRowIndex(ri);
            if (f.ColIndex is { } ci) states.FillColIndex(ci);
            if (f.RowSpan is { } rs) states.FillRowSpan(rs);
            if (f.ColSpan is { } cs) states.FillColSpan(cs);
            if (f.RowCount is { } rc) states.FillRowCount(rc);
            if (f.ColCount is { } cc) states.FillColCount(cc);
        }
    }

    /// <summary>What a table's pass works out for its rows and cells, read from what the author gave and not from the nodes' states.</summary>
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
}
