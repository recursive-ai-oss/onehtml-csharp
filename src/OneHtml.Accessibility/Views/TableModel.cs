using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Accessibility.Tree;

namespace RecursiveAI.OneHtml.Accessibility.Views;

/// <summary>
/// The grid of a table in the accessibility tree: where each cell sits after row and column spans, and which header cells
/// apply to it. Header cells are found by position: a column header covers the cells below it in the columns it spans, a row
/// header the cells to its right in the rows it spans (HTML section 4.9.12 "Processing model", without the <c>headers</c>
/// attribute and <c>scope</c> refinements, which the roles already carry: a <c>th</c> becomes a column or row header by
/// them in the role layer).
/// </summary>
internal sealed class TableModel
{
    public sealed record Cell(AxNode Node, int Row, int Column, int RowSpan, int ColumnSpan);

    private readonly Dictionary<AxNode, Cell> _byNode = [];

    private TableModel(AxNode table)
    {
        Table = table;
    }

    public AxNode Table { get; }

    public int Rows { get; private set; }

    public int Columns { get; private set; }

    public List<Cell> Cells { get; } = [];

    public Cell? Find(AxNode node) => _byNode.GetValueOrDefault(node);

    private static bool IsTable(string role) => role is "table" or "grid" or "treegrid";

    private static bool IsCell(string role) => role is "cell" or "gridcell" or "columnheader" or "rowheader";

    public static TableModel Build(AxNode table, int maxCells)
    {
        var model = new TableModel(table);
        var rows = new List<AxNode>();
        // Rows belong to the nearest table: do not look inside a nested one.
        var stack = new Stack<AxNode>();
        for (int i = table.Children.Count - 1; i >= 0; i--)
        {
            stack.Push(table.Children[i]);
        }

        while (stack.Count > 0)
        {
            AxNode n = stack.Pop();
            if (n.Kind == AxNodeKind.Element && n.Role == "row")
            {
                rows.Add(n);
                continue;
            }

            if (n.Kind == AxNodeKind.Element && IsTable(n.Role))
            {
                continue;
            }

            for (int i = n.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(n.Children[i]);
            }
        }

        var spanned = new SpannedColumns();
        int total = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            int col = 0;
            foreach (AxNode cellNode in CellsOf(rows[r]))
            {
                if (++total > maxCells)
                {
                    model.Rows = rows.Count;
                    return model;
                }

                col = spanned.FirstFree(col, r);
                int cs = Span(cellNode, "colspan", "aria-colspan", 1, 1000);
                int rs = Span(cellNode, "rowspan", "aria-rowspan", 1, 65534);
                var cell = new Cell(cellNode, r, col, rs, cs);
                model.Cells.Add(cell);
                model._byNode[cellNode] = cell;

                // No row follows the last, so spans that reach past it are alike and their columns one run.
                spanned.Hold(col, col + cs, r, Math.Min(r + rs, rows.Count));
                col += cs;
                model.Columns = Math.Max(model.Columns, col);
            }
        }

        model.Rows = rows.Count;
        return model;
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
            if (n.Kind == AxNodeKind.Element && IsCell(n.Role))
            {
                yield return n;
                continue;
            }

            if (n.Kind == AxNodeKind.Element && (n.Role == "row" || IsTable(n.Role)))
            {
                continue;
            }

            for (int i = n.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(n.Children[i]);
            }
        }
    }

    private static int Span(AxNode n, string html, string aria, int min, int max)
    {
        string? v = n.DomNode.GetAttribute(html) ?? n.DomNode.GetAttribute(aria);
        if (v is not null && int.TryParse(v.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int x))
        {
            return Math.Clamp(x, min, max);
        }

        return min;
    }

    /// <summary>The most header cells listed for one cell; a table with more has no useful answer and the bound keeps the work linear.</summary>
    public const int MaxHeaders = 16;

    private readonly List<Cell> _columnCells = [];
    private readonly List<Cell> _rowCells = [];
    private HeaderIndex? _columnHeaders;
    private HeaderIndex? _rowHeaders;

    /// <summary>The header cells that apply to a data cell, in grid order: column headers above it, then row headers to its left.</summary>
    public (List<AxNode> Columns, List<AxNode> Rows) HeadersOf(Cell cell)
    {
        var cols = new List<AxNode>();
        var rows = new List<AxNode>();
        if (cell.Node.Role is "columnheader" or "rowheader")
        {
            return (cols, rows);
        }

        if (_columnHeaders is null)
        {
            var columnHeaders = new List<HeaderIndex.Header>();
            var rowHeaders = new List<HeaderIndex.Header>();
            foreach (Cell c in Cells)
            {
                if (c.Node.Role == "columnheader")
                {
                    columnHeaders.Add(new HeaderIndex.Header(c.Column, c.Column + c.ColumnSpan, c.Row));
                    _columnCells.Add(c);
                }
                else if (c.Node.Role == "rowheader")
                {
                    rowHeaders.Add(new HeaderIndex.Header(c.Row, c.Row + Math.Min(c.RowSpan, Rows), c.Column));
                    _rowCells.Add(c);
                }
            }

            _columnHeaders = new HeaderIndex(columnHeaders, MaxHeaders);
            _rowHeaders = new HeaderIndex(rowHeaders, MaxHeaders);
        }

        var found = new List<int>();
        _columnHeaders.Find(cell.Column, cell.Column + cell.ColumnSpan, cell.Row, found);
        foreach (int h in found)
        {
            cols.Add(_columnCells[h].Node);
        }

        found.Clear();
        _rowHeaders!.Find(cell.Row, cell.Row + Math.Min(cell.RowSpan, Rows), cell.Column, found);
        foreach (int h in found)
        {
            rows.Add(_rowCells[h].Node);
        }
        return (cols, rows);
    }
}
