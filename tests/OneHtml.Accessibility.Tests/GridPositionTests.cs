using RecursiveAI.OneHtml.Css;
using System.Linq;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>Row and column positions, counts and spans of tables and grids (WAI-ARIA 1.2 grid properties, HTML-AAM table rules).</summary>
public sealed class GridPositionTests
{
    private static (Document Doc, AccessibilityTree Tree) Build(string html)
    {
        Document doc = Document.Parse(html);
        return (doc, AccessibilityTree.Build(doc, DocumentStyles.Create(doc)));
    }

    private static string Pos(Document doc, AccessibilityTree tree, string id)
    {
        AxStates s = tree.Find(doc.Root.QuerySelector("#" + id)!)!.States;
        return $"r{s.RowIndex}/{s.RowCount} c{s.ColIndex}/{s.ColCount} s{s.RowSpan}x{s.ColSpan}";
    }

    [Fact]
    public void Native_table_with_spans_and_sections()
    {
        // The footer is written before the body but its row is the last one; rowspan 2 holds a column in the next row.
        (Document d, AccessibilityTree t) = Build(
            "<table id=t><thead><tr><th id=h1>A</th><th id=h2 colspan=2>B</th></tr></thead>" +
            "<tfoot><tr><td id=f1>F</td></tr></tfoot>" +
            "<tbody><tr><td id=a rowspan=2>1</td><td id=b>2</td><td id=c>3</td></tr><tr><td id=d>4</td><td id=e>5</td></tr></tbody></table>");
        Assert.Equal("r/4 c/3 s"+"x", Pos(d, t, "t"));
        Assert.Equal("r1/ c1/ s1x1", Pos(d, t, "h1"));
        Assert.Equal("r1/ c2/ s1x2", Pos(d, t, "h2"));
        Assert.Equal("r2/ c1/ s2x1", Pos(d, t, "a"));
        Assert.Equal("r2/ c3/ s1x1", Pos(d, t, "c"));
        Assert.Equal("r3/ c2/ s1x1", Pos(d, t, "d"));
        Assert.Equal("r3/ c3/ s1x1", Pos(d, t, "e"));
        Assert.Equal("r4/ c1/ s1x1", Pos(d, t, "f1"));
    }

    [Fact]
    public void Rowspan_zero_stops_at_the_row_group()
    {
        (Document d, AccessibilityTree t) = Build("<table><tbody><tr><td id=a rowspan=0>1</td><td>x</td></tr><tr><td id=b>2</td></tr></tbody><tbody><tr><td id=c>3</td></tr></tbody></table>");
        Assert.Equal("r1/ c1/ s0x1", Pos(d, t, "a"));
        Assert.Equal("r2/ c2/ s1x1", Pos(d, t, "b"));
        Assert.Equal("r3/ c1/ s1x1", Pos(d, t, "c"));
    }

    [Fact]
    public void Aria_values_override_the_computed_ones()
    {
        (Document d, AccessibilityTree t) = Build("<table id=t aria-rowcount=100 aria-colcount=-1><tr aria-rowindex=7 id=r><td id=a aria-colindex=4 aria-colspan=2>x</td><td id=b>y</td></tr></table>");
        AxStates s = t.Find(d.Root.QuerySelector("#t")!)!.States;
        Assert.Equal(100, s.RowCount);
        Assert.Equal(-1, s.ColCount);
        Assert.Equal(7, t.Find(d.Root.QuerySelector("#r")!)!.States.RowIndex);
        Assert.Equal("r7/ c4/ s1x2", Pos(d, t, "a"));
        Assert.Equal(6, t.Find(d.Root.QuerySelector("#b")!)!.States.ColIndex);
    }

    [Fact]
    public void Virtualised_grid_is_numbered_by_its_given_indexes()
    {
        (Document d, AccessibilityTree t) = Build(
            "<div id=g role=grid aria-rowcount=-1 aria-colcount=3><div role=row aria-rowindex=500 id=r1><div role=gridcell id=a>a</div><div role=gridcell>b</div></div>" +
            "<div role=row id=r2><div role=gridcell id=c>c</div></div><div role=row aria-rowindex=900 id=r3><div role=gridcell aria-colindex=3 id=e>e</div></div></div>");
        AxStates g = t.Find(d.Root.QuerySelector("#g")!)!.States;
        Assert.Equal(-1, g.RowCount);
        Assert.Equal(3, g.ColCount);
        Assert.Equal(500, t.Find(d.Root.QuerySelector("#r1")!)!.States.RowIndex);
        Assert.Equal(501, t.Find(d.Root.QuerySelector("#r2")!)!.States.RowIndex);
        Assert.Equal(501, t.Find(d.Root.QuerySelector("#c")!)!.States.RowIndex);
        Assert.Equal(900, t.Find(d.Root.QuerySelector("#e")!)!.States.RowIndex);
        Assert.Equal(3, t.Find(d.Root.QuerySelector("#e")!)!.States.ColIndex);
        Assert.Null(t.Find(d.Root.QuerySelector("#a")!)!.States.ColSpan);
    }

    [Fact]
    public void Grid_without_counts_counts_its_rows()
    {
        (Document d, AccessibilityTree t) = Build("<div id=g role=grid><div role=row><div role=columnheader>a</div><div role=columnheader>b</div></div><div role=rowgroup><div role=row><div role=gridcell>c</div></div></div></div>");
        AxStates g = t.Find(d.Root.QuerySelector("#g")!)!.States;
        Assert.Equal((2, 2), (g.RowCount, g.ColCount));
    }

    [Fact]
    public void Owned_header_row_outside_the_grid_is_counted_and_keeps_its_index()
    {
        (Document d, AccessibilityTree t) = Build(
            "<div id=head role=row aria-rowindex=1><div role=columnheader id=h>H</div></div>" +
            "<div id=g role=grid aria-owns=head><div role=row aria-rowindex=2 id=r><div role=gridcell id=c>c</div></div></div>");
        AxStates g = t.Find(d.Root.QuerySelector("#g")!)!.States;
        Assert.Equal(2, g.RowCount);
        Assert.Equal(1, t.Find(d.Root.QuerySelector("#head")!)!.States.RowIndex);
        Assert.Equal(1, t.Find(d.Root.QuerySelector("#h")!)!.States.RowIndex);
        Assert.Equal(2, t.Find(d.Root.QuerySelector("#c")!)!.States.RowIndex);
        // Without a given index the owned row is the last in tree order and counted as such.
        (Document d2, AccessibilityTree t2) = Build("<div id=head role=row><div role=columnheader>H</div></div><div id=g role=grid aria-owns=head><div role=row id=r><div role=gridcell>c</div></div></div>");
        Assert.Equal(1, t2.Find(d2.Root.QuerySelector("#r")!)!.States.RowIndex);
        Assert.Equal(2, t2.Find(d2.Root.QuerySelector("#head")!)!.States.RowIndex);
    }

    [Fact]
    public void Invalid_values_and_nested_tables_are_ignored()
    {
        (Document d, AccessibilityTree t) = Build("<table id=t><tr><td id=a aria-colindex=0 aria-colspan=x colspan=0>x<table><tr><td>in</td></tr></table></td></tr></table>");
        Assert.Equal("r1/ c1/ s1x1", Pos(d, t, "a"));
        Assert.Equal((1, 1), (t.Find(d.Root.QuerySelector("#t")!)!.States.RowCount, t.Find(d.Root.QuerySelector("#t")!)!.States.ColCount));
    }

    [Fact]
    public void Layout_tables_and_other_nodes_carry_none()
    {
        (Document d, AccessibilityTree t) = Build("<table id=t role=presentation><tr><td id=a>x</td></tr></table><p id=p>y</p>");
        Assert.Null(t.Find(d.Root.QuerySelector("#p")!)!.States.RowIndex);
        Assert.Null(t.Find(d.Root.QuerySelector("#t")!)?.States.RowCount);
        Assert.Null(t.Find(d.Root.QuerySelector("#a")!)?.States.ColIndex);
    }
}
