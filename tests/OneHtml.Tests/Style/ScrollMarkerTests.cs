using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>::scroll-marker</c>, <c>::column</c> with its chained forms, <c>:target-current</c> and <c>scroll-target-group</c> (CSS Overflow 5 section 3,
/// CSS Multicol 2) through <see cref="DocumentStyles.GetPseudoStyle"/>, <see cref="LiveDocumentStyles"/> and the state hooks.
/// </summary>
public class ScrollMarkerTests
{
    private static Document Parse(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static ComputedStyle? Style(string html, string id, PseudoElementKind kind, StyleContext? ctx = null)
    {
        Document doc = Parse(html);
        return DocumentStyles.Create(doc, ctx).GetPseudoStyle(doc.GetElementById(id), kind);
    }

    [Theory]
    [InlineData("a::scroll-marker", "a::scroll-marker")]
    [InlineData("::scroll-marker-group", "::scroll-marker-group")]
    [InlineData(".m::column", ".m::column")]
    [InlineData(".m::column::scroll-marker", ".m::column::scroll-marker")]
    [InlineData(".m::column::scroll-marker-group", ".m::column::scroll-marker-group")]
    [InlineData("a::scroll-marker:target-current", "a::scroll-marker:target-current")]
    [InlineData(".m::column::scroll-marker:target-current", ".m::column::scroll-marker:target-current")]
    [InlineData("a::scroll-marker:hover", "a::scroll-marker:hover")]
    [InlineData("::column", "::column")]
    [InlineData("::column::scroll-marker", "::column::scroll-marker")]
    [InlineData("::before::column", "::before::column")]
    [InlineData("::before::column::scroll-marker", "::before::column::scroll-marker")]
    [InlineData("::after::column::scroll-marker", "::after::column::scroll-marker")]
    [InlineData("a:target-current", "a:target-current")]
    [InlineData("a:target-before", "a:target-before")]
    [InlineData("a::scroll-marker:target-after", "a::scroll-marker:target-after")]
    public void The_new_selectors_parse_and_serialize(string selector, string expected)
    {
        Assert.True(SelectorList.IsValid(selector));
        Assert.Equal(expected, SelectorList.Parse(selector).ToString());
    }

    [Theory]
    [InlineData("a::scroll-marker()")]
    [InlineData("a::column()")]
    [InlineData("a::scroll-marker::before")]
    [InlineData("a::scroll-marker::scroll-marker")]
    [InlineData("a::column::before")]
    [InlineData("a::column::column")]
    [InlineData("a::column::marker")]
    [InlineData("a::before::scroll-marker")]
    [InlineData("a::scroll-marker:checked")]
    [InlineData("a::scroll-marker:first-child")]
    [InlineData("a::before:target-current")]
    [InlineData("a::scroll-marker-group:target-current")]
    public void Combinations_the_specifications_do_not_allow_are_invalid(string selector) => Assert.False(SelectorList.IsValid(selector));

    [Fact]
    public void Specificity_adds_every_pseudo_element_and_pseudo_class()
    {
        Assert.Equal(new Specificity(0, 0, 2), SelectorList.Parse("a::scroll-marker").GetSpecificity(0));
        Assert.Equal(new Specificity(0, 1, 2), SelectorList.Parse("a::scroll-marker:target-current").GetSpecificity(0));
        Assert.Equal(new Specificity(0, 1, 2), SelectorList.Parse(".m::column::scroll-marker").GetSpecificity(0));
        Assert.Equal(new Specificity(0, 2, 2), SelectorList.Parse(".m::column::scroll-marker:target-current").GetSpecificity(0));
        Assert.Equal(new Specificity(0, 1, 1), SelectorList.Parse("a:target-current").GetSpecificity(0));
    }

    [Fact]
    public void A_scroll_marker_is_a_generated_box_that_inherits_from_its_element()
    {
        const string h = "<style>a{color:green;background-color:red} a::scroll-marker{content:'*';border-top-width:2px}</style><a id=a>x</a><a id=b>y</a><style>#b::scroll-marker{content:none}</style>";
        ComputedStyle s = Style(h, "a", PseudoElementKind.ScrollMarker)!;
        Assert.Equal("green", s.GetPropertyValue("color"));
        Assert.Equal("2px", s.GetPropertyValue("border-top-width"));
        Assert.NotEqual("none", s.GetPropertyValue("content"));
        // Without a rule for the element nothing is served; with content none the style exists and says there is no box.
        Assert.Null(Style("<a id=a>x</a>", "a", PseudoElementKind.ScrollMarker));
        Assert.Equal("none", Style(h, "b", PseudoElementKind.ScrollMarker)!.GetPropertyValue("content"));
        Assert.Equal("normal", Style("<style>a::scroll-marker{color:red}</style><a id=a>x</a>", "a", PseudoElementKind.ScrollMarker)!.GetPropertyValue("content"));
    }

    [Fact]
    public void The_scroll_marker_group_and_the_scroll_marker_are_separate_styles()
    {
        const string h = "<style>.s::scroll-marker-group{content:'';color:green} .s a::scroll-marker{content:'';color:blue}</style><div id=d class=s><a id=a>x</a></div>";
        Assert.Equal("green", Style(h, "d", PseudoElementKind.ScrollMarkerGroup)!.GetPropertyValue("color"));
        Assert.Null(Style(h, "d", PseudoElementKind.ScrollMarker));
        Assert.Equal("blue", Style(h, "a", PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Null(Style(h, "a", PseudoElementKind.ScrollMarkerGroup));
    }

    [Fact]
    public void Column_forms_give_one_style_per_multicol_element_and_chain_the_inheritance()
    {
        const string h = "<style>.m{columns:2;color:navy} .m::column{color:teal;border-top-width:1px} .m::column::scroll-marker{content:'';margin-top:3px} .m::column::scroll-marker-group{content:'';padding-top:4px}</style><div id=m class=m></div><div id=n></div>";
        Assert.Equal("teal", Style(h, "m", PseudoElementKind.Column)!.GetPropertyValue("color"));
        ComputedStyle marker = Style(h, "m", PseudoElementKind.ColumnScrollMarker)!;
        Assert.Equal("teal", marker.GetPropertyValue("color"));
        Assert.Equal("3px", marker.GetPropertyValue("margin-top"));
        Assert.Equal("medium", marker.GetPropertyValue("border-top-width"));
        ComputedStyle group = Style(h, "m", PseudoElementKind.ColumnScrollMarkerGroup)!;
        Assert.Equal("teal", group.GetPropertyValue("color"));
        Assert.Equal("4px", group.GetPropertyValue("padding-top"));
        Assert.Null(Style(h, "n", PseudoElementKind.Column));
        Assert.Null(Style(h, "n", PseudoElementKind.ColumnScrollMarker));
        // The chained forms are not the plain ones.
        Assert.Null(Style(h, "m", PseudoElementKind.ScrollMarker));
        Assert.Null(Style(h, "m", PseudoElementKind.ScrollMarkerGroup));
    }

    [Fact]
    public void The_columns_of_a_generated_box_are_valid_selectors_without_a_style()
    {
        const string h = "<style>.m::before{content:''} .m::before::column{color:red} .m::before::column::scroll-marker{content:'';color:red}</style><div id=m class=m></div>";
        Assert.Null(Style(h, "m", PseudoElementKind.Column));
        Assert.Null(Style(h, "m", PseudoElementKind.ColumnScrollMarker));
        Assert.NotNull(Style(h, "m", PseudoElementKind.Before));
    }

    [Fact]
    public void A_column_marker_without_a_column_rule_inherits_from_the_element()
    {
        const string h = "<style>.m{color:navy} .m::column::scroll-marker{content:''}</style><div id=m class=m></div>";
        Assert.Equal("navy", Style(h, "m", PseudoElementKind.ColumnScrollMarker)!.GetPropertyValue("color"));
        Assert.Null(Style(h, "m", PseudoElementKind.Column));
    }

    [Fact]
    public void Target_current_follows_the_style_context_for_the_element_and_its_marker()
    {
        const string h = "<style>a{color:black} a:target-current{color:green} a::scroll-marker{content:'';color:red} a::scroll-marker:target-current{color:blue}</style><a id=a>x</a><a id=b>y</a>";
        Document doc = Parse(h);
        DocumentStyles none = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        Node b = doc.GetElementById("b");
        Assert.Equal("black", none.GetStyle(a).GetPropertyValue("color"));
        Assert.Equal("red", none.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));

        DocumentStyles cur = none.WithContext(StyleContext.Default with { TargetCurrent = a });
        Assert.Equal("green", cur.GetStyle(a).GetPropertyValue("color"));
        Assert.Equal("black", cur.GetStyle(b).GetPropertyValue("color"));
        Assert.Equal("blue", cur.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Equal("red", cur.GetPseudoStyle(b, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.True(StyleContext.Default.WithoutInteraction().TargetCurrent.IsNull);
        Assert.True((StyleContext.Default with { TargetCurrent = a }).HasInteractionState);
    }

    [Fact]
    public void Target_current_does_not_match_ancestors_or_the_target()
    {
        Document doc = Parse("<style>div{color:black} div:target-current{color:green} div:target{color:red}</style><div id=o><a id=a>x</a></div>");
        Node a = doc.GetElementById("a");
        DocumentStyles cur = DocumentStyles.Create(doc, StyleContext.Default with { TargetCurrent = a });
        Assert.Equal("black", cur.GetStyle(doc.GetElementById("o")).GetPropertyValue("color"));
        DocumentStyles tgt = DocumentStyles.Create(doc, StyleContext.Default with { Target = doc.GetElementById("o") });
        Assert.Equal("red", tgt.GetStyle(doc.GetElementById("o")).GetPropertyValue("color"));
    }

    [Fact]
    public void Target_before_and_target_after_are_valid_and_match_nothing()
    {
        Document doc = Parse("<style>a:target-before{color:red} a:target-after{color:red}</style><a id=a>x</a>");
        Node a = doc.GetElementById("a");
        DocumentStyles st = DocumentStyles.Create(doc, StyleContext.Default with { TargetCurrent = a });
        Assert.NotEqual("red", st.GetStyle(a).GetPropertyValue("color"));
    }

    [Fact]
    public void Live_state_moves_the_current_target_and_restyles_only_what_it_reaches()
    {
        const string h = "<style>a{color:black} a:target-current{color:green} a::scroll-marker{content:'';color:red} a::scroll-marker:target-current{color:blue}</style><a id=a>x</a><a id=b>y</a><p id=p>z</p>";
        Document doc = Parse(h);
        DocumentStyles baseStyles = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(baseStyles);
        Node a = doc.GetElementById("a");
        Node b = doc.GetElementById("b");
        Node p = doc.GetElementById("p");

        live.ApplyState(ElementStateChange.TargetCurrent(a));
        Assert.Equal(a.Index, live.TargetCurrent.Index);
        Assert.Equal([a.Index], live.ChangedElementIndices.ToArray());
        Assert.Equal("green", live.GetStyle(a).GetPropertyValue("color"));
        Assert.Equal("blue", live.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Equal("red", live.GetPseudoStyle(b, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));

        live.ApplyState(ElementStateChange.TargetCurrent(b));
        Assert.Equal([a.Index, b.Index], live.ChangedElementIndices.ToArray().OrderBy(i => i).ToArray());
        Assert.Equal("black", live.GetStyle(a).GetPropertyValue("color"));
        Assert.Equal("green", live.GetStyle(b).GetPropertyValue("color"));
        Assert.Equal("red", live.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Equal("blue", live.GetPseudoStyle(b, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Equal("CanvasText", live.GetStyle(p).GetPropertyValue("color"));

        // The live result equals a fresh computation under the same context.
        DocumentStyles fresh = baseStyles.WithContext(live.GetContext());
        foreach (Node n in new[] { a, b, p })
        {
            Assert.Null(fresh.GetStyle(n).FirstComputedDifference(live.GetStyle(n)));
        }

        Assert.Null(fresh.GetPseudoStyle(b, PseudoElementKind.ScrollMarker)!.FirstComputedDifference(live.GetPseudoStyle(b, PseudoElementKind.ScrollMarker)!));

        // The same state again changes nothing; clearing it restores the start.
        live.ApplyState(ElementStateChange.TargetCurrent(b));
        Assert.Empty(live.ChangedElementIndices.ToArray());
        live.ApplyState(ElementStateChange.TargetCurrent(default));
        Assert.Equal("black", live.GetStyle(b).GetPropertyValue("color"));
        Assert.Equal("red", live.GetPseudoStyle(b, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
    }

    [Fact]
    public void A_state_change_can_name_the_current_target_together_with_other_parts()
    {
        Document doc = Parse("<style>a:hover:target-current{color:green}</style><a id=a>x</a>");
        Node a = doc.GetElementById("a");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        live.ApplyState(ElementStateChange.Hover(a));
        Assert.NotEqual("green", live.GetStyle(a).GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.Hover(a).WithTargetCurrent(a));
        Assert.Equal("green", live.GetStyle(a).GetPropertyValue("color"));
        Assert.True(live.GetContext().HasInteractionState);
        Assert.Equal(a.Index, live.GetContext().TargetCurrent.Index);
    }

    [Fact]
    public void The_mutable_document_feeds_the_current_target_to_queries_and_state_changes()
    {
        MutableDocument d = RecursiveAI.OneHtml.Tests.Mutation.MutableDocumentTests.Doc("<a id=a>x</a><a id=b>y</a>");
        MutableNode b = d.GetElementById("b");
        Assert.True(d.Root.QuerySelector("a:target-current").IsNull);
        d.TargetCurrentElement = b;
        Assert.Equal(b, d.Root.QuerySelector("a:target-current"));
        Assert.Single(d.Root.QuerySelectorAll("a:target-current"));
        WorkingSnapshot snap = d.Snapshot();
        ElementStateChange change = d.GetElementStateChange(snap);
        Assert.True(change.SetsTargetCurrent);
        Assert.Equal(snap.ToNode(b).Index, change.TargetCurrentNode.Index);
    }

    private const string Groups = "<style>a{color:black} a:target-current{color:green} a::scroll-marker{content:'';color:red} a::scroll-marker:target-current{color:blue}</style><div><a id=a1>1</a><a id=a2>2</a></div><div><a id=b1>1</a><a id=b2>2</a></div><p id=p>z</p>";

    [Fact]
    public void Several_groups_can_each_have_a_current_target_through_the_style_context()
    {
        Document doc = Parse(Groups);
        Node a1 = doc.GetElementById("a1");
        Node b2 = doc.GetElementById("b2");
        DocumentStyles st = DocumentStyles.Create(doc, StyleContext.Default.WithTargetCurrentSet([b2, a1, a1, default]));
        Assert.Equal(2, st.Context.TargetCurrentSet.Count);
        Assert.Equal([a1.Index, b2.Index], st.Context.TargetCurrentSet.Select(n => n.Index).ToArray());
        Assert.Equal("green", st.GetStyle(a1).GetPropertyValue("color"));
        Assert.Equal("green", st.GetStyle(b2).GetPropertyValue("color"));
        Assert.Equal("black", st.GetStyle(doc.GetElementById("a2")).GetPropertyValue("color"));
        Assert.Equal("CanvasText", st.GetStyle(doc.GetElementById("p")).GetPropertyValue("color"));
        Assert.Equal("blue", st.GetPseudoStyle(a1, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Equal("blue", st.GetPseudoStyle(b2, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Equal("red", st.GetPseudoStyle(doc.GetElementById("b1"), PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));

        // The single node and the set add up; moving the set later restyles only the elements that enter or leave it.
        StyleContext both = StyleContext.Default with { TargetCurrent = doc.GetElementById("p"), TargetCurrentSet = [a1] };
        Assert.True(both.HasInteractionState);
        DocumentStyles moved = st.WithContext(both);
        Assert.Equal("green", moved.GetStyle(a1).GetPropertyValue("color"));
        Assert.Equal("black", moved.GetStyle(b2).GetPropertyValue("color"));
        Assert.True(StyleContext.Default.WithTargetCurrentSet([a1]).WithoutInteraction().TargetCurrentSet.Count == 0);
        Assert.True(StyleContext.Default.WithTargetCurrentSet([a1]).Equals(StyleContext.Default.WithTargetCurrentSet([a1, a1])));
    }

    [Fact]
    public void Live_add_remove_and_replace_move_the_set_and_restyle_only_entering_and_leaving_elements()
    {
        Document doc = Parse(Groups);
        DocumentStyles baseStyles = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(baseStyles);
        Node a1 = doc.GetElementById("a1");
        Node a2 = doc.GetElementById("a2");
        Node b1 = doc.GetElementById("b1");
        Node b2 = doc.GetElementById("b2");
        Node p = doc.GetElementById("p");

        live.ApplyState(ElementStateChange.TargetCurrentAdd(a1));
        Assert.Equal([a1.Index], live.ChangedElementIndices.ToArray());
        live.ApplyState(ElementStateChange.TargetCurrentAdd(b1));
        Assert.Equal([b1.Index], live.ChangedElementIndices.ToArray());
        Assert.Equal(2, live.TargetCurrentSet.Count);
        Assert.Equal("green", live.GetStyle(a1).GetPropertyValue("color"));
        Assert.Equal("green", live.GetStyle(b1).GetPropertyValue("color"));
        Assert.Equal("blue", live.GetPseudoStyle(b1, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));

        // Each group moves its own current marker with one change: remove the old, add the new.
        live.ApplyState(ElementStateChange.TargetCurrentRemove(a1).WithTargetCurrentAdd(a2));
        Assert.Equal([a1.Index, a2.Index], live.ChangedElementIndices.ToArray().OrderBy(i => i).ToArray());
        Assert.Equal("black", live.GetStyle(a1).GetPropertyValue("color"));
        Assert.Equal("green", live.GetStyle(a2).GetPropertyValue("color"));
        Assert.Equal("green", live.GetStyle(b1).GetPropertyValue("color"));
        Assert.Equal("red", live.GetPseudoStyle(a1, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));
        Assert.Equal("blue", live.GetPseudoStyle(a2, PseudoElementKind.ScrollMarker)!.GetPropertyValue("color"));

        // The live result equals a fresh computation under the same context, for elements and generated boxes.
        DocumentStyles fresh = baseStyles.WithContext(live.GetContext());
        foreach (Node n in new[] { a1, a2, b1, b2, p })
        {
            Assert.Null(fresh.GetStyle(n).FirstComputedDifference(live.GetStyle(n)));
            Assert.Null(fresh.GetPseudoStyle(n, PseudoElementKind.ScrollMarker)?.FirstComputedDifference(live.GetPseudoStyle(n, PseudoElementKind.ScrollMarker)!));
        }

        // Adding a member again, or removing a stranger, changes nothing.
        live.ApplyState(ElementStateChange.TargetCurrentAdd(a2));
        Assert.Empty(live.ChangedElementIndices.ToArray());
        live.ApplyState(ElementStateChange.TargetCurrentRemove(b2));
        Assert.Empty(live.ChangedElementIndices.ToArray());

        // Replacing the set names the whole set.
        live.ApplyState(ElementStateChange.TargetCurrentSet([b2, a1]));
        Assert.Equal([a1.Index, a2.Index, b1.Index, b2.Index], live.ChangedElementIndices.ToArray().OrderBy(i => i).ToArray());
        Assert.Equal([a1.Index, b2.Index], live.TargetCurrentSet.Select(n => n.Index).ToArray());
        Assert.Equal("green", live.GetStyle(b2).GetPropertyValue("color"));
        Assert.Equal("black", live.GetStyle(b1).GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.TargetCurrentSet(null));
        Assert.Empty(live.TargetCurrentSet);
        Assert.Equal("black", live.GetStyle(b2).GetPropertyValue("color"));
    }

    [Fact]
    public void The_set_and_the_single_node_are_independent_and_the_single_node_api_is_unchanged()
    {
        Document doc = Parse(Groups);
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Node a1 = doc.GetElementById("a1");
        Node b1 = doc.GetElementById("b1");
        live.ApplyState(ElementStateChange.TargetCurrent(a1));
        live.ApplyState(ElementStateChange.TargetCurrentAdd(b1));
        Assert.Equal(a1.Index, live.TargetCurrent.Index);
        Assert.Equal([b1.Index], live.TargetCurrentSet.Select(n => n.Index).ToArray());
        Assert.Equal("green", live.GetStyle(a1).GetPropertyValue("color"));
        Assert.Equal("green", live.GetStyle(b1).GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.TargetCurrent(default));
        Assert.Equal("black", live.GetStyle(a1).GetPropertyValue("color"));
        Assert.Equal("green", live.GetStyle(b1).GetPropertyValue("color"));
        Assert.Throws<ArgumentException>(() => live.ApplyState(ElementStateChange.TargetCurrentAdd(Parse("<a id=z>x</a>").GetElementById("z"))));
        Assert.Equal([b1.Index], live.TargetCurrentSet.Select(n => n.Index).ToArray());
    }

    [Fact]
    public void The_mutable_document_keeps_a_set_of_current_targets_and_drops_removed_nodes()
    {
        MutableDocument d = RecursiveAI.OneHtml.Tests.Mutation.MutableDocumentTests.Doc("<a id=a>x</a><a id=b>y</a><a id=c>z</a>");
        MutableNode a = d.GetElementById("a");
        MutableNode b = d.GetElementById("b");
        MutableNode c = d.GetElementById("c");
        d.SetTargetCurrent(a, true);
        d.SetTargetCurrent(b, true);
        d.SetTargetCurrent(b, true);
        Assert.Equal(2, d.Root.QuerySelectorAll("a:target-current").Count);
        Assert.Equal(2, d.TargetCurrentElements.Count);
        d.TargetCurrentElement = c;
        Assert.Equal(3, d.Root.QuerySelectorAll("a:target-current").Count);
        d.TargetCurrentElement = default;
        WorkingSnapshot snap = d.Snapshot();
        ElementStateChange change = d.GetElementStateChange(snap);
        Assert.True(change.SetsTargetCurrentSet);
        Assert.Equal([snap.ToNode(a).Index, snap.ToNode(b).Index], change.TargetCurrentSetNodes!.Select(n => n.Index).ToArray());
        d.SetTargetCurrent(a, false);
        Assert.Equal([b], d.Root.QuerySelectorAll("a:target-current").ToArray());
        b.Remove();
        Assert.Empty(d.Root.QuerySelectorAll("a:target-current"));
        // A detached node is still alive, so it stays in the set until it is released or taken out; it just is not in the tree to match.
        Assert.Single(d.TargetCurrentElements);
        d.SetTargetCurrent(b, false);
        Assert.Empty(d.TargetCurrentElements);
        d.ClearTargetCurrent();
    }

    [Fact]
    public void A_removed_node_leaves_the_set_and_is_reported_when_styles_are_rebased()
    {
        MutableDocument d = RecursiveAI.OneHtml.Tests.Mutation.MutableDocumentTests.Doc("<style>a:target-current{color:green}</style><a id=a>x</a><a id=b>y</a>");
        WorkingSnapshot s0 = d.Snapshot();
        MutableNode a = d.GetElementById("a");
        MutableNode b = d.GetElementById("b");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        d.SetTargetCurrent(a, true);
        d.SetTargetCurrent(b, true);
        live.ApplyState(d.GetElementStateChange(s0));
        Assert.Equal(2, live.TargetCurrentSet.Count);
        a.Remove();
        DocumentCommit c = d.Commit();
        RestyleResult rr = live.ToSnapshot().Restyle(c);
        RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, s0, c.Snapshot);
        Assert.Equal(InteractionContexts.TargetCurrent, rb.ClearedContexts);
        Assert.Equal([c.Snapshot.ToNode(b).Index], rb.Styles.TargetCurrentSet.Select(n => n.Index).ToArray());
        Assert.Equal("green", rb.Styles.GetStyle(c.Snapshot.ToNode(b)).GetPropertyValue("color"));
    }

    [Theory]
    [InlineData("scroll-target-group", "none", "none")]
    [InlineData("scroll-target-group", "auto", "auto")]
    [InlineData("scroll-marker-group", "none", "none")]
    [InlineData("scroll-marker-group", "before", "before")]
    [InlineData("scroll-marker-group", "after links", "after links")]
    [InlineData("scroll-marker-group", "tabs before", "tabs before")]
    public void The_two_properties_are_typed_by_their_grammar(string property, string value, string computed)
    {
        Document doc = Parse($"<style>#a{{{property}:{value}}}</style><div id=a></div><div id=b></div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal(computed, st.GetStyle(doc.GetElementById("a")).GetPropertyValue(property));
        Assert.Equal("none", st.GetStyle(doc.GetElementById("b")).GetPropertyValue(property));
    }

    [Theory]
    [InlineData("scroll-target-group", "none auto")]
    [InlineData("scroll-target-group", "tabs")]
    [InlineData("scroll-target-group", "10px")]
    [InlineData("scroll-marker-group", "before after")]
    [InlineData("scroll-marker-group", "links tabs")]
    [InlineData("scroll-marker-group", "none before")]
    public void An_invalid_value_is_dropped(string property, string value)
    {
        Document doc = Parse($"<style>#a{{{property}:{value}}}</style><div id=a></div>");
        Assert.Equal("none", DocumentStyles.Create(doc).GetStyle(doc.GetElementById("a")).GetPropertyValue(property));
    }

    [Fact]
    public void Scroll_target_group_does_not_inherit()
    {
        Document doc = Parse("<style>#o{scroll-target-group:auto}</style><div id=o><div id=i></div></div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal("auto", st.GetStyle(doc.GetElementById("o")).GetPropertyValue("scroll-target-group"));
        Assert.Equal("none", st.GetStyle(doc.GetElementById("i")).GetPropertyValue("scroll-target-group"));
    }

    // Selectors Chrome 156 rejects and the library accepts, as the specifications and WPT css-multicol/parsing/column-pseudo-valid.html write them.
    private static readonly HashSet<string> s_chromeRejects = new(StringComparer.Ordinal)
    {
        "::column::scroll-marker-group", "::before::column", "::before::column::scroll-marker", "::after::column",
    };

    [Fact]
    public void Selectors_and_scroll_target_group_values_agree_with_the_chrome_156_recording_except_where_documented()
    {
        string path = Path.Combine(TestPaths.TestData, "chrome", "scroll-markers-156.tsv");
        int checkedRows = 0;
        foreach (string[] p in File.ReadLines(path).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')))
        {
            bool chrome = p[^1] == "true";
            if (p[0] == "selector")
            {
                bool ours = SelectorList.IsValid(p[1]);
                Assert.True(ours == chrome || (s_chromeRejects.Contains(p[1]) && ours && !chrome), p[1]);
                checkedRows++;
            }
            else if (p[0] == "value" && p[1] == "scroll-target-group")
            {
                Document doc = Parse($"<style>#a{{scroll-target-group:{p[2]}}}</style><div id=a></div>");
                string got = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("a")).GetPropertyValue("scroll-target-group");
                Assert.Equal(chrome, got != "none" || p[2].Equals("none", StringComparison.Ordinal));
                checkedRows++;
            }
        }

        Assert.True(checkedRows >= 30);
    }

    [Fact]
    public void Live_styles_agree_with_snapshots_for_the_new_kinds()
    {
        const string h = "<style>.m::column{color:teal} .m::column::scroll-marker{content:''} .m::column::scroll-marker-group{content:''} a::scroll-marker{content:''}</style><div id=m class=m></div><a id=a>x</a>";
        Document doc = Parse(h);
        DocumentStyles st = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(st);
        foreach ((string id, PseudoElementKind kind) in new[]
        {
            ("m", PseudoElementKind.Column), ("m", PseudoElementKind.ColumnScrollMarker), ("m", PseudoElementKind.ColumnScrollMarkerGroup),
            ("a", PseudoElementKind.ScrollMarker), ("a", PseudoElementKind.Column), ("m", PseudoElementKind.ScrollMarker),
        })
        {
            ComputedStyle? x = st.GetPseudoStyle(doc.GetElementById(id), kind);
            ComputedStyle? y = live.GetPseudoStyle(doc.GetElementById(id), kind);
            Assert.Equal(x is null, y is null);
            if (x is not null)
            {
                Assert.Null(x.FirstComputedDifference(y!));
            }
        }
    }
}
