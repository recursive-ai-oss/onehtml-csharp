using System;
using System.Collections.Generic;
using System.Globalization;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// Row and column positions, counts and spans for tables and grids (WAI-ARIA 1.2 aria-rowindex, aria-colindex, aria-rowcount,
/// aria-colcount, aria-rowspan and aria-colspan; HTML-AAM for <c>table</c>, <c>tr</c>, <c>td</c> and <c>th</c>). A value the author
/// gave stays; the rest is worked out the way the HTML table processing model places cells: rows in order with the footer
/// group last, a cell with a row span holding its columns in the rows below, a span ending at the end of its row group. After
/// a row or cell with a given index the next one without its own counts on from it, so a window onto a long grid, whose rows
/// mostly are not in the page, is numbered by the indexes its rows carry.
/// </summary>
internal static class GridPositions
{
    private const int MaxCells = 1_000_000;

    private static bool IsTable(string r) => r is "table" or "grid" or "treegrid";

    private static bool IsCell(string r) => r is "cell" or "gridcell" or "columnheader" or "rowheader";

    public static void Compute(IReadOnlyList<AxNode> nodes)
    {
        foreach (AxNode n in nodes)
        {
            if (n.Kind == AxNodeKind.Element && !n.IsIgnored && IsTable(n.Role))
            {
                One(n);
            }
        }
    }

    private static bool IsNative(AxNode n, string a, string b) =>
        n.DomNode is { Namespace: ElementNamespace.Html } d && (d.LocalName == a || d.LocalName == b);

    internal static void One(AxNode table)
    {
        var rows = new List<(AxNode Row, AxNode? Group, bool Foot)>();
        Collect(table, null, rows);

        // The footer group's rows come after all others in the table model, wherever the element sits.
        var ordered = new List<(AxNode Row, AxNode? Group)>(rows.Count);
        foreach (var r in rows)
        {
            if (!r.Foot)
            {
                ordered.Add((r.Row, r.Group));
            }
        }

        foreach (var r in rows)
        {
            if (r.Foot)
            {
                ordered.Add((r.Row, r.Group));
            }
        }

        var carry = new List<int>();
        AxNode? group = null;
        int prevRow = 0;
        int columns = 0;
        long total = 0;
        for (int r = 0; r < ordered.Count; r++)
        {
            (AxNode row, AxNode? g) = ordered[r];
            if (r > 0 && !ReferenceEquals(g, group))
            {
                // Spans do not run past the end of their row group.
                carry.Clear();
            }

            group = g;
            int rowIndex = row.States.RowIndex ?? prevRow + 1;
            row.States.FillRowIndex(rowIndex);
            prevRow = rowIndex;

            int remaining = 0;
            for (int k = r; k < ordered.Count && ReferenceEquals(ordered[k].Group, g); k++)
            {
                remaining++;
            }

            int col = 0;
            foreach (AxNode cell in CellsOf(row))
            {
                if (++total > MaxCells)
                {
                    return;
                }

                AxStates s = cell.States;
                bool native = IsNative(cell, "td", "th");
                int cs = s.ColSpan ?? (native ? Attr(cell, "colspan", 1, 1000, 1) : 1);
                int rawRs = s.RowSpan ?? (native ? Attr(cell, "rowspan", 0, 65534, 1) : 1);
                int rs = rawRs == 0 ? remaining : Math.Min(rawRs, remaining);
                if (rs < 1)
                {
                    rs = 1;
                }

                if (s.ColIndex is { } given)
                {
                    col = given - 1;
                }
                else
                {
                    while (col < carry.Count && carry[col] > 0)
                    {
                        col++;
                    }
                }

                s.FillColIndex(col + 1);
                s.FillRowIndex(rowIndex);
                if (native)
                {
                    s.FillColSpan(cs);
                    s.FillRowSpan(rawRs);
                }

                if (col + cs > 100_000)
                {
                    continue;
                }

                while (carry.Count < col + cs)
                {
                    carry.Add(0);
                }

                for (int k = 0; k < cs; k++)
                {
                    carry[col + k] = Math.Max(carry[col + k], rs);
                }

                col += cs;
                columns = Math.Max(columns, col);
            }

            for (int i = 0; i < carry.Count; i++)
            {
                if (carry[i] > 0)
                {
                    carry[i]--;
                }
            }
        }

        table.States.FillRowCount(ordered.Count);
        table.States.FillColCount(columns);
    }

    // Rows of this table: through groups, generic wrappers and ignored nodes, not into a nested table.
    private static void Collect(AxNode parent, AxNode? group, List<(AxNode, AxNode?, bool)> rows)
    {
        foreach (AxNode n in parent.Children)
        {
            if (n.Kind != AxNodeKind.Element)
            {
                continue;
            }

            if (n.Role == "row" && !n.IsIgnored)
            {
                bool foot = group is not null && IsNative(group, "tfoot", "tfoot");
                rows.Add((n, group, foot));
                continue;
            }

            if (IsTable(n.Role))
            {
                continue;
            }

            Collect(n, n.Role == "rowgroup" ? n : group, rows);
        }
    }

    private static IEnumerable<AxNode> CellsOf(AxNode row)
    {
        var stack = new Stack<AxNode>();
        for (int i = row.Children.Count - 1; i >= 0; i--)
        {
            stack.Push(row.Children[i]);
        }

        while (stack.Count > 0)
        {
            AxNode n = stack.Pop();
            if (n.Kind != AxNodeKind.Element)
            {
                continue;
            }

            if (IsCell(n.Role) && !n.IsIgnored)
            {
                yield return n;
                continue;
            }

            if (n.Role == "row" || IsTable(n.Role))
            {
                continue;
            }

            for (int i = n.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(n.Children[i]);
            }
        }
    }

    // HTML 2.4.4.2 rules for parsing non-negative integers, then the limits of the table model.
    private static int Attr(AxNode n, string name, int min, int max, int fallback)
    {
        string? v = n.DomNode.GetAttribute(name);
        if (v is not null && int.TryParse(v.AsSpan().Trim(" \t\n\f\r"), NumberStyles.None, CultureInfo.InvariantCulture, out int x))
        {
            return Math.Clamp(x == 0 && min > 0 ? fallback : x, min, max);
        }

        return fallback;
    }
}
