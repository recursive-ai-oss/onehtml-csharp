using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// An explicit <c>inherit</c> takes the parent's computed value (CSS Cascade 4 section 7.2), for properties that do not inherit as well as those that do,
/// and the outline values CSS UI 4 adds: <c>outline-offset: inset</c> and <c>outline-color: auto</c>.
/// </summary>
public class InheritKeywordTests
{
    private static string Child(string parentDecl, string childDecl, string property, string head = "")
    {
        DocumentStyles s = CascadeTests.Styles(head + "<div style=\"" + parentDecl + "\"><div id=t style=\"" + childDecl + "\"></div></div>");
        return s.GetStyle(s.Document.GetElementById("t")).GetComputedValue(property);
    }

    [Theory]
    [InlineData("outline-style:solid;outline-width:1em", "outline-style:solid;outline-width:inherit", "outline-width", "10px")]
    [InlineData("outline-offset:2em", "outline-offset:inherit", "outline-offset", "20px")]
    [InlineData("outline-offset:calc(1em + 3px)", "outline-offset:inherit", "outline-offset", "13px")]
    [InlineData("column-gap:2em", "column-gap:inherit", "column-gap", "20px")]
    [InlineData("column-gap:10%", "column-gap:inherit", "column-gap", "10%")]
    [InlineData("column-gap:calc(1em + 10%)", "column-gap:inherit", "column-gap", "calc(10% + 10px)")]
    [InlineData("border-top-left-radius:1em", "border-top-left-radius:inherit", "border-top-left-radius", "10px")]
    [InlineData("min-width:min(1em, 50px)", "min-width:inherit", "min-width", "10px")]
    public void Explicit_inherit_of_a_length_in_font_relative_units_gives_the_parents_pixels(string parent, string child, string property, string expected)
    {
        // The parent's font is 10px and the child's 5px; the child must not re-resolve em, ex or calc() against its own.
        Assert.Equal(expected, Child("font-size:10px;" + parent, "font-size:5px;" + child, property));
    }

    [Fact]
    public void Explicit_inherit_keeps_the_value_a_grandchild_reads()
    {
        DocumentStyles s = CascadeTests.Styles("<div style=\"font-size:10px;outline-style:solid;outline-width:1em\"><div style=\"font-size:20px;outline-style:solid;outline-width:inherit\">" +
            "<div id=t style=\"font-size:3px;outline-style:solid;outline-width:inherit\"></div></div></div>");
        ComputedStyle t = s.GetStyle(s.Document.GetElementById("t"));
        Assert.Equal("10px", t.GetComputedValue("outline-width"));
        Assert.Equal(10, t.OutlineWidthPx);
    }

    [Fact]
    public void Explicit_inherit_is_flagged_and_other_values_are_not()
    {
        DocumentStyles s = CascadeTests.Styles("<div style=\"font-size:10px;outline-offset:1em\"><div id=t style=\"outline-offset:inherit;column-gap:1px\"></div></div>");
        ComputedStyle t = s.GetStyle(s.Document.GetElementById("t"));
        Assert.True(t.GetValue("outline-offset")!.IsInherited);
        Assert.Equal("10px", t.GetValue("outline-offset")!.Text);
        Assert.False(t.GetValue("column-gap")!.IsInherited);
    }

    [Fact]
    public void Explicit_inherit_on_a_property_that_inherits_anyway_takes_the_parents_computed_value()
    {
        // text-indent inherits; read through `inherit` it is the parent's pixels, not the em re-resolved at the child's font size.
        Assert.Equal("20px", Child("font-size:10px;text-indent:2em", "font-size:5px;text-indent:inherit", "text-indent"));
    }

    [Fact]
    public void Inherit_of_the_initial_value_and_unset_and_initial_are_unaffected()
    {
        const string P = "font-size:10px;outline-style:solid;outline-width:1em;";
        Assert.Equal("3px", Child(P, "font-size:5px;outline-style:solid;outline-width:unset", "outline-width"));
        Assert.Equal("3px", Child(P, "font-size:5px;outline-style:solid;outline-width:initial", "outline-width"));
        Assert.Equal("3px", Child("font-size:10px;outline-style:solid", "font-size:5px;outline-style:solid;outline-width:inherit", "outline-width"));
        // The root has no parent: inherit is the initial value.
        DocumentStyles s = CascadeTests.Styles("<style>html{outline-offset:inherit}</style>");
        Assert.Equal("0px", s.GetStyle(s.Document.Root.DescendantElements.First()).GetComputedValue("outline-offset"));
    }

    [Fact]
    public void Colours_keep_currentcolor_and_follow_the_childs_color()
    {
        Assert.Equal("rgb(0, 0, 255)", Child("color:red;border-top-style:solid;border-top-color:currentcolor", "color:blue;border-top-style:solid;border-top-color:inherit", "border-top-color"));
        Assert.Equal("rgb(255, 0, 0)", Child("color:blue;border-top-style:solid;border-top-color:red", "color:green;border-top-style:solid;border-top-color:inherit", "border-top-color"));
        Assert.Equal("rgba(1, 2, 3, 0.5)", Child("background-color:rgb(1 2 3 / .5)", "background-color:inherit", "background-color"));
    }

    [Fact]
    public void Custom_properties_through_inherit_use_the_parents_computed_value()
    {
        // var() with an unregistered property substitutes the text, which the parent computed against its font.
        Assert.Equal("20px", Child("font-size:10px;--l:2em;outline-offset:var(--l)", "font-size:5px;outline-offset:inherit", "outline-offset"));
        const string Reg = "<style>@property --r1 {syntax:\"<length>\";inherits:false;initial-value:0px} @property --r2 {syntax:\"<length>\";inherits:true;initial-value:0px}</style>";
        Assert.Equal("20px", Child("font-size:10px;--r1:2em;outline-offset:var(--r1)", "font-size:5px;outline-offset:inherit", "outline-offset", Reg));
        Assert.Equal("20px", Child("font-size:10px;--r1:2em", "font-size:5px;--r1:inherit;outline-offset:var(--r1)", "outline-offset", Reg));
        Assert.Equal("20px", Child("font-size:10px;--r2:2em;column-gap:var(--r2)", "font-size:5px;column-gap:inherit", "column-gap", Reg));
    }

    [Fact]
    public void Revert_layer_reaching_an_inherit_inherits()
    {
        const string P = "font-size:10px;outline-style:solid;outline-width:1em";
        const string C = "font-size:5px;outline-style:solid";
        Assert.Equal("10px", Child(P, C, "outline-width", "<style>@layer a{#t{outline-width:inherit}} @layer b{#t{outline-width:revert-layer}}</style>"));
        Assert.Equal("15px", Child(P, C, "outline-width", "<style>@layer a{#t{outline-width:inherit}} @layer b{#t{outline-width:3em}}</style>"));
        // The later layer c rolls back itself, so the inherit of layer b wins over the 7px of layer a.
        Assert.Equal("10px", Child(P, C, "outline-width", "<style>@layer a{#t{outline-width:7px}} @layer b{#t{outline-width:inherit}} @layer c{#t{outline-width:revert-layer}}</style>"));
        Assert.Equal("3px", Child(P, C, "outline-width", "<style>#t{outline-width:revert}</style>"));
    }

    [Fact]
    public void Shorthand_inherit_expands_to_the_parents_computed_longhands()
    {
        Assert.Equal("10px", Child("font-size:10px;outline:1em solid red", "font-size:5px;outline:inherit", "outline-width"));
        Assert.Equal("10px 20px", Child("font-size:10px;gap:1em 2em", "font-size:5px;gap:inherit", "gap"));
        Assert.Equal("10px", Child("font-size:10px;--g:1em;gap:var(--g)", "font-size:5px;gap:inherit", "row-gap"));
    }

    [Fact]
    public void Live_restyle_follows_the_parents_computed_value_through_inherit()
    {
        Document doc = Document.Parse("<style>#p{font-size:10px;outline-style:solid} #p:hover{outline-width:1em;outline-offset:2em} #c{font-size:5px;outline-style:solid;outline-width:inherit;outline-offset:inherit}</style><div id=p><div id=c></div></div>");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Node p = doc.GetElementById("p");
        Node c = doc.GetElementById("c");
        Assert.Equal("3px", live.GetStyle(c).GetComputedValue("outline-width"));
        live.ApplyState(ElementStateChange.Hover(p));
        Assert.Equal("10px", live.GetStyle(c).GetComputedValue("outline-width"));
        Assert.Equal("20px", live.GetStyle(c).GetComputedValue("outline-offset"));
        Assert.Equal(10, live.GetStyle(c).OutlineWidthPx);
        live.ApplyState(ElementStateChange.Hover(default));
        Assert.Equal("3px", live.GetStyle(c).GetComputedValue("outline-width"));
        Assert.Equal("0px", live.GetStyle(c).GetComputedValue("outline-offset"));
    }

    [Fact]
    public void Live_restyle_after_an_edit_of_the_parent_updates_the_child()
    {
        var d = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<div id=p style=\"font-size:10px;outline-style:solid;outline-width:1em\"><div id=c style=\"font-size:5px;outline-style:solid;outline-width:inherit\"></div></div>");
        var s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        Assert.Equal("10px", live.GetStyle(s0.Document.GetElementById("c")).GetComputedValue("outline-width"));
        var node = Mutation.MutableDocumentTests.Find(d, "p");
        node.SetAttribute("style", "font-size:30px;outline-style:solid;outline-width:2em");
        var commit = d.Commit();
        RestyleResult rr = live.ToSnapshot().Restyle(commit);
        RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, s0, commit.Snapshot);
        Node c = commit.Snapshot.Document.GetElementById("c");
        Assert.Equal("60px", rb.Styles.GetStyle(c).GetComputedValue("outline-width"));
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
        Assert.Null(rb.Styles.GetStyle(c).FirstComputedDifference(fresh.GetStyle(c)));
    }

    [Theory]
    [InlineData("inset", "inset")]
    [InlineData("INSET", "inset")]
    [InlineData("2em", "20px")]
    [InlineData("0", "0px")]
    public void Outline_offset_accepts_inset_and_computes_it_to_itself(string written, string computed)
    {
        Assert.True(TypedProperties.TrySerialize("outline-offset", CssTree.ParseComponentValueList(written).Values.Trimmed(), out string css));
        Assert.Equal(written.Equals("INSET", StringComparison.Ordinal) ? "inset" : css, css);
        Assert.Equal(computed, Child("font-size:10px;outline-style:solid;outline-width:4px", "outline-offset:" + written, "outline-offset"));
    }

    [Fact]
    public void Outline_offset_inset_is_typed_and_resolves_to_minus_the_outline_width()
    {
        DocumentStyles s = CascadeTests.Styles("<div id=a style=\"outline-style:solid;outline-width:4px;outline-offset:inset\"></div><div id=b style=\"outline-offset:3px\"></div>" +
            "<div id=c style=\"outline-style:none;outline-width:4px;outline-offset:inset\"></div><div id=d style=\"outline-style:solid;outline-width:6px;outline-offset:inherit\"></div>");
        ComputedStyle a = s.GetStyle(s.Document.GetElementById("a"));
        Assert.True(a.OutlineOffsetIsInset);
        Assert.Equal(-4, a.OutlineOffsetPx);
        Assert.Equal("inset", a.GetComputedValue("outline-offset"));
        ComputedStyle b = s.GetStyle(s.Document.GetElementById("b"));
        Assert.False(b.OutlineOffsetIsInset);
        Assert.Equal(3, b.OutlineOffsetPx);
        // The style none gives a used width of 0, and inset is then no offset; the keyword still computes to itself.
        ComputedStyle c = s.GetStyle(s.Document.GetElementById("c"));
        Assert.True(c.OutlineOffsetIsInset);
        Assert.Equal(0, c.OutlineOffsetPx);
        Assert.False(TypedProperties.TryParseOutlineOffset(CssTree.ParseComponentValueList("inset").Values.Trimmed(), out _));
        Assert.True(TypedProperties.TryParseOutlineOffset(CssTree.ParseComponentValueList("inset").Values.Trimmed(), out _, out bool inset) && inset);
        Assert.False(TypedProperties.TryParseOutlineOffset(CssTree.ParseComponentValueList("outset").Values.Trimmed(), out _, out _));
    }

    [Fact]
    public void Outline_offset_inset_through_inherit_stays_the_keyword_and_reads_the_childs_width()
    {
        DocumentStyles s = CascadeTests.Styles("<div style=\"outline-style:solid;outline-width:4px;outline-offset:inset\"><div id=t style=\"outline-style:solid;outline-width:10px;outline-offset:inherit\"></div></div>");
        ComputedStyle t = s.GetStyle(s.Document.GetElementById("t"));
        Assert.Equal("inset", t.GetComputedValue("outline-offset"));
        Assert.True(t.OutlineOffsetIsInset);
        Assert.Equal(-10, t.OutlineOffsetPx);
    }

    [Fact]
    public void Outline_color_auto_is_typed_and_is_the_automatic_colour_only_with_an_auto_style()
    {
        Assert.True(TypedProperties.TrySerialize("outline-color", CssTree.ParseComponentValueList("auto").Values.Trimmed(), out string css));
        Assert.Equal("auto", css);
        Assert.True(TypedProperties.TryParseOutlineColor(CssTree.ParseComponentValueList("auto").Values.Trimmed(), out _, out bool isAuto) && isAuto);
        Assert.True(TypedProperties.TryParseOutlineColor(CssTree.ParseComponentValueList("red").Values.Trimmed(), out CssColor red, out isAuto) && !isAuto && red.ToCss() == "rgb(255, 0, 0)");
        Assert.False(TypedProperties.TryParseOutlineColor(CssTree.ParseComponentValueList("inverted").Values.Trimmed(), out _, out _));

        DocumentStyles s = CascadeTests.Styles("<div id=a style=\"color:green;outline-style:auto;outline-color:auto\"></div><div id=b style=\"color:green;outline-style:solid;outline-color:auto\"></div>" +
            "<div id=c style=\"color:green;outline-style:auto;outline-color:red\"></div><div id=d style=\"color:green;outline-style:auto\"></div>");
        ComputedStyle a = s.GetStyle(s.Document.GetElementById("a"));
        Assert.True(a.OutlineColorIsAuto);
        // The computed text is the colour currentcolor gives, as in Chrome 156, which does not write `auto` for it.
        Assert.Equal("rgb(0, 128, 0)", a.GetComputedValue("outline-color"));
        ComputedStyle b = s.GetStyle(s.Document.GetElementById("b"));
        Assert.False(b.OutlineColorIsAuto);
        Assert.Equal("rgb(0, 128, 0)", b.GetComputedValue("outline-color"));
        Assert.Equal("rgb(0, 128, 0)", b.OutlineColor.ToCss());
        Assert.False(s.GetStyle(s.Document.GetElementById("c")).OutlineColorIsAuto);
        // The initial value is auto, so an element with the style auto and no colour has the automatic colour.
        Assert.True(s.GetStyle(s.Document.GetElementById("d")).OutlineColorIsAuto);
    }

    // The recording of Chrome for Testing 156.0.8078.47: <markup> TAB <property> TAB <value>, the markup holding the element `t` that was measured.
    private static readonly (string Markup, string Property, string Expected)[] Rows = File.Exists(Path.Combine(TestPaths.TestData, "chrome", "inherit-156.tsv"))
        ? [.. File.ReadLines(Path.Combine(TestPaths.TestData, "chrome", "inherit-156.tsv")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).Select(p => (p[0], p[1], p[2]))]
        : [];

    [Fact]
    public void Computed_values_of_explicit_inherit_equal_Chrome_156()
    {
        Assert.NotEmpty(Rows);
        var failures = new StringBuilder();
        int bad = 0;
        foreach (IGrouping<string, (string Markup, string Property, string Expected)> g in Rows.GroupBy(r => r.Markup))
        {
            DocumentStyles s = CascadeTests.Styles("<!doctype html>" + g.Key);
            ComputedStyle t = s.GetStyle(s.Document.GetElementById("t"));
            foreach ((_, string property, string expected) in g)
            {
                string actual = t.GetComputedValue(property);
                if (actual != expected && bad++ < 40)
                {
                    failures.Append(g.Key).Append(" | ").Append(property).Append(": Chrome ").Append(expected).Append(", ours ").Append(actual).Append('\n');
                }
            }
        }

        Assert.True(bad == 0, bad + " rows differ\n" + failures);
    }
}
