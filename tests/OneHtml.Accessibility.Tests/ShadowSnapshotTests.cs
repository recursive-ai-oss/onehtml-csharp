using System;
using RecursiveAI.OneHtml.Accessibility.Rendered;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// The snapshot adapter over documents with declarative shadow roots. Chrome's snapshot lists the flat tree, so the
/// nodes of an author shadow tree and the light nodes slotted into it pair with ours; user-agent trees have no counterpart.
/// </summary>
public sealed class ShadowSnapshotTests
{
    private const string Page = "<!DOCTYPE html><html><body><x-card id=h><template shadowrootmode=open><h2 id=t><slot name=title>fallback</slot></h2>"
        + "<p id=p>before <slot id=s></slot> after</p><slot name=empty id=e><b id=fb>fb</b></slot></template>"
        + "<span slot=title id=sp>Real</span><a id=a href=/x>link</a><i slot=nowhere id=lost>gone</i></x-card>"
        + "<x-c id=c><template shadowrootmode=closed><button id=cb>Closed</button></template></x-c></body></html>";

    private static FakeLayout Box(double y) => new() { X = 0, Y = y, W = 100, H = 18, Styles = ["block", "rgb(0, 0, 0)", "visible"] };

    private static DomSnapshotMapResult Map(FakeNode root, Document doc) =>
        DomSnapshotAdapter.Map(DomSnapshot.Parse(FakeSnapshot.ToJson(root), FakeSnapshot.StyleNames), doc);

    private static (Document Doc, FakeNode Root) Fake(string html)
    {
        Document doc = Document.Parse(html);
        double y = 0;
        return (doc, FakeSnapshot.FromDocument(doc, n => n.Kind == NodeKind.Element ? Box(y += 20) : null));
    }

    [Fact]
    public void Shadow_trees_and_slotted_nodes_map_onto_the_documents_nodes()
    {
        (Document doc, FakeNode root) = Fake(Page);
        DomSnapshotMapResult r = Map(root, doc);
        Assert.True(r.Succeeded, r.Refusal?.ToString());
        Assert.True(r.Accounting!.IsComplete, r.Accounting.ToString());
        RenderedFacts facts = r.Facts!;

        Node h = doc.GetElementById("h");
        Node shadow = h.ShadowRoot;
        foreach (Node n in new[] { shadow.GetElementById("t"), shadow.GetElementById("p"), shadow.GetElementById("fb"), doc.GetElementById("sp"), doc.GetElementById("a"), doc.GetElementById("c").ShadowRoot.GetElementById("cb") })
        {
            Assert.True(facts[n].HasLayout, n.LocalName);
            Assert.True(facts[n].SnapshotNodeIndex > 0, n.LocalName);
        }

        // A light node no slot took is not in the flat tree, so the snapshot has nothing for it.
        Assert.False(facts[doc.GetElementById("lost")].HasLayout);
        Assert.True(facts[doc.GetElementById("lost")].SnapshotNodeIndex < 0);
        Assert.Equal(0, r.Accounting.Shadow);
    }

    [Fact]
    public void Backend_ids_of_shadow_nodes_are_carried()
    {
        (Document doc, FakeNode root) = Fake(Page);
        RenderedFacts facts = Map(root, doc).Facts!;
        Node button = doc.GetElementById("c").ShadowRoot.GetElementById("cb");
        FakeNode fake = FakeSnapshot.Find(root, "BUTTON");
        Assert.Equal(fake.Backend, facts[button].BackendNodeId);
    }

    [Fact]
    public void A_snapshot_that_leaves_out_the_roots_is_refused()
    {
        // What a plain outerHTML capture shows: the host with its light children and no shadow tree.
        Document withRoots = Document.Parse(Page);
        Document plain = Document.Parse(Page, new ParseOptions { DeclarativeShadowRoots = false });
        var snapshotOfPlain = FakeSnapshot.FromDocument(plain, null);
        DomSnapshotMapResult r = Map(snapshotOfPlain, withRoots);
        Assert.False(r.Succeeded);
        Assert.NotNull(r.Refusal);
    }

    [Fact]
    public void A_snapshot_of_a_different_shadow_tree_is_refused()
    {
        (Document doc, FakeNode root) = Fake(Page);
        Document other = Document.Parse(Page.Replace("<b id=fb>fb</b>", "<i id=fb>fb</i>", StringComparison.Ordinal));
        DomSnapshotMapResult r = Map(FakeSnapshot.FromDocument(other, null), doc);
        Assert.False(r.Succeeded);
        Assert.NotNull(root);
    }

    [Fact]
    public void User_agent_shadow_trees_inside_an_author_root_stay_unmapped()
    {
        (Document doc, FakeNode root) = Fake("<!DOCTYPE html><x-a><template shadowrootmode=open><input id=i value=v></template></x-a>");
        FakeNode input = FakeSnapshot.Find(root, "INPUT");
        var ua = new FakeNode { Type = 11, Name = "#document-fragment", ShadowRoot = "user-agent", Backend = 9000 };
        var inner = new FakeNode { Type = 1, Name = "DIV", Layout = Box(5), Backend = 9001, ShadowRoot = "user-agent" };
        ua.Kids.Add(inner);
        input.Kids.Add(ua);
        DomSnapshotMapResult r = Map(root, doc);
        Assert.True(r.Succeeded, r.Refusal?.ToString());
        Assert.Equal(2, r.Accounting!.Shadow);
        Node i = doc.Root.QuerySelector("x-a").ShadowRoot.GetElementById("i");
        Assert.True(r.Facts![i].HasLayout);
    }

    [Fact]
    public void The_structure_fingerprint_counts_the_flat_tree()
    {
        (Document doc, FakeNode root) = Fake(Page);
        DomSnapshot snapshot = DomSnapshot.Parse(FakeSnapshot.ToJson(root), FakeSnapshot.StyleNames);
        Assert.Equal(DomSnapshotAdapter.StructureFingerprint(doc), DomSnapshotAdapter.StructureFingerprint(snapshot));
    }

    [Fact]
    public void Facts_make_the_tree_see_slotted_content_as_rendered()
    {
        (Document doc, FakeNode root) = Fake(Page);
        RenderedFacts facts = Map(root, doc).Facts!;
        AccessibilityTree tree = AccessibilityTree.Build(doc, Css.DocumentStyles.Create(doc), null, new AccessibilityOptions { Facts = facts });
        Assert.NotNull(tree.Find(doc.GetElementById("sp")));
        Assert.Null(tree.Find(doc.GetElementById("lost")));
        Assert.Equal("Real", tree.Find(doc.GetElementById("h").ShadowRoot.GetElementById("t"))!.Name.Value);
    }
}
