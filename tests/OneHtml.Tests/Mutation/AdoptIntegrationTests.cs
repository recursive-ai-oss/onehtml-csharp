using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Adoption together with the id tables, live collections and live ranges of both documents, and the depth bound on copied subtrees.</summary>
public class AdoptIntegrationTests
{
    [Fact]
    public void A_range_around_an_adopted_node_is_adjusted_as_on_removal()
    {
        MutableDocument a = WptNodes.Html("<div id=p><b id=x>one</b><i id=y>two</i><u id=z>three</u></div>");
        MutableNode p = a.GetElementById("p");
        MutableNode y = a.GetElementById("y");
        MutableNode yText = y.FirstChild;
        // Around y and z, with boundaries inside y, in the parent after y, and in a text node of y.
        LiveRange around = a.LiveRanges.Register(new BoundaryPoint(p, 1), new BoundaryPoint(p, 3));
        LiveRange inside = a.LiveRanges.Register(new BoundaryPoint(yText, 1), new BoundaryPoint(yText, 3));
        LiveRange after = a.LiveRanges.Register(new BoundaryPoint(p, 2), new BoundaryPoint(a.GetElementById("z").FirstChild, 2));
        MutableDocument b = WptNodes.Html();
        MutableNode moved = b.AdoptNode(y);
        Assert.Same(b, moved.Document);
        // DOM 5.5 live range pre-remove steps: a boundary inside the node moves to the parent at the node's index; later offsets in the parent drop by one.
        Assert.Equal(new BoundaryPoint(p, 1), around.Start);
        Assert.Equal(new BoundaryPoint(p, 2), around.End);
        Assert.Equal(new BoundaryPoint(p, 1), inside.Start);
        Assert.Equal(new BoundaryPoint(p, 1), inside.End);
        Assert.Equal(new BoundaryPoint(p, 1), after.Start);
        Assert.Equal(2, after.EndOffset);
        Assert.False(after.EndNode.IsStale);
        // The same through an insertion into another document.
        MutableNode z = a.GetElementById("z");
        WptNodes.Body(b).AppendChild(z);
        Assert.Equal(new BoundaryPoint(p, 1), around.End);
        Assert.Equal(new BoundaryPoint(p, 1), after.End);
        // Ranges of the target see the insertion as any other.
        LiveRange target = b.LiveRanges.Register(new BoundaryPoint(WptNodes.Body(b), 1));
        WptNodes.Body(b).PrependChild(b.AdoptNode(a.CreateElement("q")));
        Assert.Equal(new BoundaryPoint(WptNodes.Body(b), 2), target.Start);
        Assert.Equal(2, target.EndOffset);
    }

    [Fact]
    public void A_range_inside_a_detached_subtree_that_moves_goes_to_the_start_of_its_document()
    {
        MutableDocument a = WptNodes.Html();
        MutableNode div = a.CreateElement("div");
        MutableNode text = div.AppendChild(a.CreateTextNode("abc"));
        LiveRange r = a.LiveRanges.Register(new BoundaryPoint(text, 2));
        MutableDocument b = WptNodes.Html();
        b.AdoptNode(div);
        Assert.False(r.StartNode.IsStale);
        Assert.Equal(new BoundaryPoint(a.Root, 0), r.Start);
    }

    [Fact]
    public void Id_lookups_follow_an_adopted_node_out_of_one_document_and_into_the_other()
    {
        MutableDocument a = WptNodes.Html("<div id=one><p id=two></p></div>");
        MutableDocument b = WptNodes.Html();
        Assert.False(a.GetElementById("two").IsNull);
        Assert.True(b.GetElementById("two").IsNull);
        MutableNode div = a.GetElementById("one");
        MutableNode moved = WptNodes.Body(b).AppendChild(div);
        Assert.True(a.GetElementById("one").IsNull);
        Assert.True(a.GetElementById("two").IsNull);
        Assert.Equal(moved, b.GetElementById("one"));
        Assert.Equal(moved.FirstChild, b.GetElementById("two"));
        // A detached tree is its own scope, before and after the move.
        MutableNode detached = a.CreateElement("section");
        MutableNode inner = detached.AppendChild(a.CreateElement("i"));
        inner.SetAttribute("id", "deep");
        Assert.Equal(inner, detached.GetElementById("deep"));
        MutableNode adopted = b.AdoptNode(detached);
        Assert.Equal(adopted.FirstChild, adopted.GetElementById("deep"));
        Assert.True(b.GetElementById("deep").IsNull);
        WptNodes.Body(b).AppendChild(adopted);
        Assert.Equal(adopted.FirstChild, b.GetElementById("deep"));
        // An id on an attribute node set from another document is indexed too.
        MutableAttrNode idAttr = a.CreateAttribute("id");
        idAttr.Value = "viaNode";
        moved.SetAttributeNode(idAttr);
        Assert.Equal(moved, b.GetElementById("viaNode"));
        Assert.True(b.GetElementById("one").IsNull);
        // The node given to SetAttributeNode was adopted: its copy is the attribute of the element now.
        Assert.True(idAttr.IsStale);
        moved.RemoveAttributeNode(moved.GetAttributeNode("id"));
        Assert.True(b.GetElementById("viaNode").IsNull);
    }

    [Fact]
    public void Live_collections_of_both_documents_follow_an_adoption_and_attribute_nodes()
    {
        MutableDocument a = WptNodes.Html("<p class=x></p><p></p><span class=x></span>");
        MutableDocument b = WptNodes.Html("<p></p>");
        LiveElementCollection ap = a.Root.GetElementsByTagName("p");
        LiveElementCollection ax = a.Root.GetElementsByClassName("x");
        LiveElementCollection bp = b.Root.GetElementsByTagName("p");
        LiveElementCollection bx = b.Root.GetElementsByClassName("x");
        Assert.Equal([2, 2, 1, 0], [ap.Count, ax.Count, bp.Count, bx.Count]);
        MutableNode first = WptNodes.Body(a).FirstChild;
        MutableNode moved = WptNodes.Body(b).AppendChild(first);
        Assert.Equal([1, 1, 2, 1], [ap.Count, ax.Count, bp.Count, bx.Count]);
        // A class given through an attribute node of another document.
        MutableAttrNode cls = a.CreateAttribute("class");
        cls.Value = "x";
        moved.SetAttributeNode(cls);
        Assert.Single(bx);
        MutableNode plain = b.Root.GetElementsByTagName("p").First(n => n != moved);
        plain.SetAttributeNode(a.CreateAttribute("class"));
        Assert.Single(bx);
        plain.GetAttributeNode("class").Value = "x";
        Assert.Equal(2, bx.Count);
        plain.RemoveAttributeNode(plain.GetAttributeNode("class"));
        Assert.Single(bx);
        // Collections by qualified name and namespace see the new kinds of element.
        MutableNode prefixed = WptNodes.Body(b).AppendChild(b.CreateElementNS("urn:u", "f:p"));
        Assert.Equal(2, bp.Count);
        Assert.Single(b.Root.GetElementsByTagName("f:p"));
        Assert.Single(b.Root.GetElementsByTagNameNS("urn:u", "p"));
        Assert.Empty(b.Root.GetElementsByTagNameNS(null, "p"));
        MutableNode none = WptNodes.Body(b).AppendChild(b.CreateElementNS(null, "p"));
        Assert.Single(b.Root.GetElementsByTagNameNS(null, "p"));
        Assert.Equal(none, b.Root.GetElementsByTagNameNS(null, "p")[0]);
        _ = prefixed;
    }

    [Fact]
    public void A_cloned_or_imported_subtree_is_checked_against_the_depth_limit()
    {
        var opt = new MutableDocumentOptions { MaxDepth = 60 };
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>", null, opt);
        MutableNode top = d.CreateElement("div");
        MutableNode cur = top;
        for (int i = 0; i < 40; i++)
        {
            cur = cur.AppendChild(d.CreateElement("div"));
        }

        MutableNode low = WptNodes.Body(d);
        for (int i = 0; i < 30; i++)
        {
            low = low.AppendChild(d.CreateElement("section"));
        }

        // 30 sections and a body below the root, plus a 41-deep copy: past 60.
        MutableNode clone = d.CloneNode(top, true);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => low.AppendChild(clone)).Kind);
        string html = string.Concat(Enumerable.Repeat("<div>", 41));
        Document snapshot = Document.ParseFragment(html, new FragmentContext(ElementNamespace.Html, "body", false, false, QuirksMode.NoQuirks));
        MutableNode imported = d.Import(snapshot.Root.FirstChild, true);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => low.AppendChild(imported)).Kind);
        // The same copy goes in where it fits.
        WptNodes.Body(d).AppendChild(clone);
        // And from another document.
        MutableDocument other = MutableDocument.Parse("<!doctype html><body>");
        MutableNode far = other.ImportNode(top, true);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => low.AppendChild(far)).Kind);
    }
}
