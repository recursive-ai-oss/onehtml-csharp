using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// Reference targets in the accessibility tree: the computed labels of the WPT files aria-labelledby, label-for, label-descendant and
/// dom-mutation under shadow-dom/reference-target/tentative, translated.
/// </summary>
public sealed class ShadowReferenceTargetTests
{
    private static Document Parse(string html) => Document.Parse(html);

    private static AccessibilityTree Tree(Document d) => AccessibilityTree.Build(d, DocumentStyles.Create(d));

    private static Node ById(Document d, string id)
    {
        foreach (Node n in RandomEdits.ShadowIncludingDescendants(d))
        {
            if (n.IsElement && n.Id == id)
            {
                return n;
            }
        }

        throw new InvalidOperationException("no element " + id);
    }

    // What test_driver.get_computed_label reports: the accessible name.
    private static string Label(AccessibilityTree tree, Node n) => (tree.Find(n) ?? throw new InvalidOperationException("not in the tree: " + n.LocalName)).Name.Value;

    private static string LabelOf(Document d, string id) => Label(Tree(d), ById(d, id));

    // ---- aria-labelledby.html ----

    [Fact]
    public void A_declarative_host_with_a_target_labels_through_its_target_only()
    {
        Document d = Parse("<x-label1 id=h><template shadowrootmode=closed shadowrootreferencetarget=label1><span>FAIL IF INCLUDED</span><label id=label1>Label 1</label></template></x-label1><input id=i aria-labelledby=h>");
        Assert.Equal("Label 1", LabelOf(d, "i"));
    }

    [Fact]
    public void A_host_made_by_script_with_a_target_in_the_init_labels_the_same()
    {
        MutableDocument m = MutableDocument.Parse("<body><x-label2 id=h>Label 2</x-label2><input id=i aria-labelledby=h></body>");
        MutableNode root = m.Root.GetElementById("h").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { ReferenceTarget = "label2" });
        MutableNode span = m.CreateElement("span");
        span.SetTextContent("FAIL IF INCLUDED");
        MutableNode label = m.CreateElement("label");
        label.SetAttribute("id", "label2");
        label.AppendChild(m.CreateElement("slot"));
        root.AppendChild(span);
        root.AppendChild(label);
        Document d = m.Commit().Snapshot.Document;
        Assert.Equal("Label 2", LabelOf(d, "i"));
    }

    [Fact]
    public void A_target_that_is_null_leaves_the_host_as_the_label_and_an_empty_one_leaves_no_label()
    {
        Document d = Parse("<x-a id=h4><template shadowrootmode=open><span>Label from host</span> <label id=label1>Label 1</label></template></x-a><input id=i4 aria-labelledby=h4>"
            + "<x-a id=h5><template shadowrootmode=open shadowrootreferencetarget><span>Label from host</span><label id=label1>Label 1</label></template></x-a><input id=i5 aria-labelledby=h5>");
        Assert.Equal("Label from host Label 1", LabelOf(d, "i4"));
        Assert.Equal(string.Empty, LabelOf(d, "i5"));
    }

    // ---- label-for.html ----

    [Fact]
    public void A_label_for_names_the_element_inside_and_not_the_host()
    {
        Document d = Parse("<label id=label1 for=x-input1>Input 1</label><x-input1 id=x-input1><template shadowrootmode=open shadowrootreferencetarget=input1><input id=input1></template></x-input1>");
        AccessibilityTree tree = Tree(d);
        Assert.Equal(string.Empty, Label(tree, ById(d, "x-input1")));
        Assert.Equal("Input 1", Label(tree, ById(d, "input1")));
    }

    [Fact]
    public void Two_layers_of_roots_and_labels_in_three_scopes()
    {
        Document d = Parse("<label for=x-outer2>Input 2</label><x-outer2 id=x-outer2><template shadowrootmode=open shadowrootreferencetarget=x-inner2><x-inner2 id=x-inner2><template shadowrootmode=open shadowrootreferencetarget=input2><input id=input2></template></x-inner2></template></x-outer2>"
            + "<label id=A for=x-outer3>A</label><x-outer3 id=x-outer3><template shadowrootmode=open shadowrootreferencetarget=x-inner3><label for=x-inner3>B</label><x-inner3 id=x-inner3><template shadowrootmode=open shadowrootreferencetarget=input3>"
            + "<label for=input3>C</label><input id=input3><label for=input3>D</label></template></x-inner3><label for=x-inner3>E</label></template></x-outer3><label for=x-outer3>F</label>");
        AccessibilityTree tree = Tree(d);
        Assert.Equal(string.Empty, Label(tree, ById(d, "x-outer2")));
        Assert.Equal(string.Empty, Label(tree, ById(d, "x-inner2")));
        Assert.Equal("Input 2", Label(tree, ById(d, "input2")));
        Assert.Equal("A B C D E F", Label(tree, ById(d, "input3")));
    }

    // ---- label-descendant.html ----

    [Theory]
    [InlineData("button")]
    [InlineData("input")]
    [InlineData("meter")]
    [InlineData("output")]
    [InlineData("progress")]
    [InlineData("select")]
    [InlineData("textarea")]
    public void A_wrapping_label_names_the_element_a_host_resolves_to(string type)
    {
        Document d = Parse($"<label><fancy-element id=fancy><template shadowrootmode=open shadowrootreferencetarget=target><{type} id=target></{type}></template></fancy-element> fancy custom element inside label </label>");
        AccessibilityTree tree = Tree(d);
        Assert.Equal(string.Empty, Label(tree, ById(d, "fancy")));
        // The label names the control from its other content; a button's own content and an output's are the exceptions.
        string name = Label(tree, ById(d, "target"));
        Assert.Equal("fancy custom element inside label", name);
    }

    [Fact]
    public void Only_the_first_labelable_host_in_the_label_is_labelled_and_swapping_them_swaps_the_label()
    {
        MutableDocument m = MutableDocument.Parse("<body><label id=label5><fancy-input id=f1><template shadowrootmode=open shadowrootreferencetarget=r1><input id=r1></template></fancy-input>"
            + "<fancy-input id=f2><template shadowrootmode=open shadowrootreferencetarget=r2><input id=r2></template></fancy-input> fancy input inside label</label></body>");
        Document d = m.Commit().Snapshot.Document;
        AccessibilityTree tree = Tree(d);
        Assert.Equal(string.Empty, Label(tree, ById(d, "f1")));
        Assert.Equal("fancy input inside label", Label(tree, ById(d, "r1")));
        Assert.Equal(string.Empty, Label(tree, ById(d, "r2")));
        m.Root.GetElementById("label5").InsertBefore(m.Root.GetElementById("f2"), m.Root.GetElementById("f1"));
        d = m.Commit().Snapshot.Document;
        tree = Tree(d);
        Assert.Equal(string.Empty, Label(tree, ById(d, "r1")));
        Assert.Equal("fancy input inside label", Label(tree, ById(d, "r2")));
    }

    [Fact]
    public void Changing_a_target_changes_the_label_association()
    {
        MutableDocument m = MutableDocument.Parse("<body><label id=label-input7 for=fancy-input7-outer>Input 7 <fancy-input id=fancy-input7-outer><template shadowrootmode=open shadowrootreferencetarget=fancy-input7-inner><fancy-input id=fancy-input7-inner>"
            + "<template shadowrootmode=open shadowrootreferencetarget=input7-1><input id=input7-1><input id=input7-2></template></fancy-input></template></fancy-input></label></body>");
        MutableNode outer = m.Root.GetElementById("fancy-input7-outer").ShadowRoot;
        MutableNode inner = outer.GetElementById("fancy-input7-inner").ShadowRoot;
        string Both(out string second)
        {
            Document d = m.Commit().Snapshot.Document;
            AccessibilityTree tree = Tree(d);
            second = Label(tree, ById(d, "input7-2"));
            return Label(tree, ById(d, "input7-1"));
        }

        string first = Both(out string second);
        Assert.Equal("Input 7", first);
        Assert.Equal(string.Empty, second);
        inner.SetReferenceTarget("input7-2");
        first = Both(out second);
        Assert.Equal(string.Empty, first);
        Assert.Equal("Input 7", second);
        outer.SetReferenceTarget(null);
        first = Both(out second);
        Assert.Equal(string.Empty, first);
        Assert.Equal(string.Empty, second);
    }

    // ---- dom-mutation.html ----

    private const string Single = "<div id=host1><template shadowrootmode=open shadowrootreferencetarget=label1><span>Outside the label</span><label id=label1>Label 1</label><label id=label2>Label 2</label></template></div><input id=input1 aria-labelledby=host1>";

    private static string InputLabel(MutableDocument m)
    {
        Document d = m.Commit().Snapshot.Document;
        return LabelOf(d, "input1");
    }

    [Fact]
    public void Changing_or_removing_the_referenced_element_empties_the_label()
    {
        MutableDocument m = MutableDocument.Parse("<body>" + Single + "</body>");
        Assert.Equal("Label 1", InputLabel(m));
        m.Root.GetElementById("host1").ShadowRoot.GetElementById("label1").SetAttribute("id", "new_id");
        Assert.Equal(string.Empty, InputLabel(m));
        MutableDocument m2 = MutableDocument.Parse("<body>" + Single + "</body>");
        m2.Root.GetElementById("host1").ShadowRoot.GetElementById("label1").Remove();
        Assert.Equal(string.Empty, InputLabel(m2));
    }

    [Fact]
    public void A_new_element_with_the_id_supersedes_only_when_it_comes_first()
    {
        MutableDocument m = MutableDocument.Parse("<body>" + Single + "</body>");
        MutableNode label = m.CreateElement("label");
        label.SetAttribute("id", "label1");
        label.SetTextContent("New label");
        m.Root.GetElementById("host1").ShadowRoot.PrependChild(label);
        Assert.Equal("New label", InputLabel(m));
        MutableDocument m2 = MutableDocument.Parse("<body>" + Single + "</body>");
        MutableNode late = m2.CreateElement("label");
        late.SetAttribute("id", "label1");
        late.SetTextContent("New label");
        m2.Root.GetElementById("host1").ShadowRoot.AppendChild(late);
        Assert.Equal("Label 1", InputLabel(m2));
    }

    [Fact]
    public void Changing_the_reference_target_updates_the_label_and_an_incremental_update_agrees()
    {
        MutableDocument m = MutableDocument.Parse("<body>" + Single + "</body>");
        Document d0 = m.Commit().Snapshot.Document;
        DocumentStyles styles = DocumentStyles.Create(d0);
        AccessibilityTree tree = AccessibilityTree.Build(d0, styles);
        m.Root.GetElementById("host1").ShadowRoot.SetReferenceTarget("label2");
        DocumentCommit c = m.Commit();
        RestyleResult rr = styles.Restyle(c);
        AccessibilityTree updated = tree.Update(c, rr);
        Assert.Equal("Label 2", Label(updated, ById(c.Snapshot.Document, "input1")));
        Assert.Equal(TreeDump.Of(AccessibilityTree.Build(c.Snapshot.Document, rr.Styles)), TreeDump.Of(updated));
        Assert.False(updated.UpdateInfo!.Incremental);
    }

    private static string NestedHtml(string middleTarget = "inner_host", string innerId = "inner_host") =>
        "<div id=outer_host><template shadowrootmode=open shadowrootreferencetarget=middle_host><span>shadow tree level 1</span><div id=middle_host><template shadowrootmode=open shadowrootreferencetarget=\"" + middleTarget + "\">"
        + "<span>shadow tree level 2</span><div id=\"" + innerId + "\"><template shadowrootmode=open shadowrootreferencetarget=real_label1><span>shadow tree level 3</span><label id=real_label1>Real Label 1</label><label id=real_label2>Real Label 2</label></template></div></template></div></template></div><input id=input1 aria-labelledby=outer_host>";

    [Fact]
    public void Nested_targets_resolve_and_each_link_can_break_and_be_repaired()
    {
        MutableDocument m = MutableDocument.Parse("<body>" + NestedHtml() + "</body>");
        MutableNode middle = m.Root.GetElementById("outer_host").ShadowRoot.GetElementById("middle_host");
        MutableNode inner = middle.ShadowRoot.GetElementById("inner_host");
        Assert.Equal("Real Label 1", InputLabel(m));
        inner.ShadowRoot.SetReferenceTarget("real_label2");
        Assert.Equal("Real Label 2", InputLabel(m));
        inner.ShadowRoot.SetReferenceTarget("real_label1");
        middle.ShadowRoot.SetReferenceTarget("invalidTarget");
        Assert.Equal(string.Empty, InputLabel(m));
        middle.ShadowRoot.SetReferenceTarget("inner_host");
        Assert.Equal("Real Label 1", InputLabel(m));
        inner.SetAttribute("id", "invalidId");
        Assert.Equal(string.Empty, InputLabel(m));
        inner.SetAttribute("id", "inner_host");
        Assert.Equal("Real Label 1", InputLabel(m));
        inner.ShadowRoot.GetElementById("real_label1").SetAttribute("id", "new_id");
        Assert.Equal(string.Empty, InputLabel(m));
    }

    [Fact]
    public void An_invalid_link_from_the_start_gives_no_label_until_repaired()
    {
        MutableDocument bad = MutableDocument.Parse("<body>" + NestedHtml(middleTarget: "invalidTarget") + "</body>");
        Assert.Equal(string.Empty, InputLabel(bad));
        bad.Root.GetElementById("outer_host").ShadowRoot.GetElementById("middle_host").ShadowRoot.SetReferenceTarget("inner_host");
        Assert.Equal("Real Label 1", InputLabel(bad));
        MutableDocument bad2 = MutableDocument.Parse("<body>" + NestedHtml(innerId: "invalidId") + "</body>");
        Assert.Equal(string.Empty, InputLabel(bad2));
        bad2.Root.GetElementById("outer_host").ShadowRoot.GetElementById("middle_host").ShadowRoot.GetElementById("invalidId").SetAttribute("id", "inner_host");
        Assert.Equal("Real Label 1", InputLabel(bad2));
    }

    // ---- the other ID-reference attributes follow the same lookup ----

    [Fact]
    public void Description_controls_and_details_relations_resolve_to_the_element_inside()
    {
        Document d = Parse("<input id=i aria-describedby=h aria-controls=h aria-details=h><x-a id=h><template shadowrootmode=open shadowrootreferencetarget=t><p id=t>Described by me</p></template></x-a>");
        AccessibilityTree tree = Tree(d);
        AxNode input = tree.Find(ById(d, "i"))!;
        Assert.Equal("Described by me", input.Description.Value);
        foreach (AxRelationKind kind in new[] { AxRelationKind.DescribedBy, AxRelationKind.Controls, AxRelationKind.Details })
        {
            AxRelation rel = input.Relations.Single(r => r.Kind == kind);
            Assert.Equal("t", rel.Elements.Single().Id);
            Assert.Empty(rel.BrokenIds);
        }
    }

    [Fact]
    public void An_unresolved_reference_is_reported_as_broken()
    {
        Document d = Parse("<input id=i aria-labelledby=h><x-a id=h><template shadowrootmode=open shadowrootreferencetarget=missing><p id=t>x</p></template></x-a>");
        AxNode input = Tree(d).Find(ById(d, "i"))!;
        Assert.Contains(input.Relations, r => r.Kind == AxRelationKind.LabelledBy && r.BrokenIds.Contains("h"));
    }

    [Fact]
    public void Aria_owns_is_not_followed_through_a_reference_target()
    {
        // Undecided in the specifications (WICG webcomponents 1091, w3c/aria 2266): an owner takes the host itself.
        Document d = Parse("<ul id=o aria-owns=h></ul><x-a id=h><template shadowrootmode=open shadowrootreferencetarget=t><li id=t>item</li></template></x-a>");
        AxNode owner = Tree(d).Find(ById(d, "o"))!;
        Assert.Single(owner.Children);
        Assert.Equal("h", owner.Children[0].DomNode.Id);
    }

    [Fact]
    public void Updates_equal_builds_across_edits_of_documents_with_targets()
    {
        string html = "<!doctype html><body>" + Single + NestedHtml().Replace("input1", "input2", StringComparison.Ordinal) + "<label for=x-input1>L</label><x-input1 id=x-input1><template shadowrootmode=open shadowrootreferencetarget=in><input id=in></template></x-input1></body>";
        int steps = 0;
        for (int seed = 0; seed < 6; seed++)
        {
            var rng = new Random(500 + seed);
            Document doc = Parse(html);
            DocumentStyles styles = DocumentStyles.Create(doc);
            AccessibilityTree tree = AccessibilityTree.Build(doc, styles);
            for (int step = 0; step < 8; step++)
            {
                List<RecursiveAI.OneHtml.Editing.Edit> edits = RandomEdits.Next(doc, rng, 1 + rng.Next(3));
                RecursiveAI.OneHtml.Editing.EditResult result = doc.Apply(edits);
                if (!result.Succeeded)
                {
                    continue;
                }

                RestyleResult rr = styles.Restyle(result);
                AccessibilityTree next = tree.Update(result, rr);
                AccessibilityTree full = AccessibilityTree.Build(result.Document!, rr.Styles);
                Assert.True(TreeDump.Of(next) == TreeDump.Of(full), TreeDump.FirstDifference(TreeDump.Of(next), TreeDump.Of(full)));
                steps++;
                doc = result.Document!;
                styles = rr.Styles;
                tree = next;
            }
        }

        Assert.True(steps > 10);
    }
}
