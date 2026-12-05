using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Moving and copying nodes between documents: the WPT pages <c>Document-adoptNode</c>, <c>Document-importNode</c>, <c>Node-cloneNode</c>,
/// <c>Node-cloneNode-XMLDocument</c> and <c>Node-cloneNode-document-with-doctype</c> (vendored in <c>testdata/wpt/dom-nodes</c>), plus what a script runtime
/// needs from them that a page cannot show: which new handle replaces which old one, the hooks, the custom element and observer reactions,
/// and that a refused insertion leaves the other document alone. What is not translated, and why, is listed in <c>docs/dom-node-model.md</c>.
/// </summary>
public class WptDomAdoptTests
{
    private sealed class Recorder : MutationHooks
    {
        public readonly List<string> Log = [];
        public readonly List<(MutableNode Old, MutableNode New)> Moves = [];
        public readonly List<(MutableAttrNode Old, MutableAttrNode New)> AttrMoves = [];

        public override void NodeAdopted(MutableNode oldNode, MutableNode newNode)
        {
            Moves.Add((oldNode, newNode));
            Log.Add("moved " + newNode.NodeName);
        }

        public override void AdoptingSteps(MutableNode node, MutableDocument oldDocument) => Log.Add("adopting " + node.NodeName + " from " + (oldDocument.IsXmlDocument ? "xml" : "html"));

        public override void AttributeAdopted(MutableAttrNode oldNode, MutableAttrNode newNode, MutableDocument oldDocument) => AttrMoves.Add((oldNode, newNode));

        public override void InsertionSteps(MutableNode inserted) => Log.Add("insert " + inserted.NodeName);
    }

    // ---- Document-adoptNode.html ----

    [Fact]
    public void Adopting_an_element_called_x_less_than_works_and_keeps_its_children()
    {
        MutableDocument page = MutableDocument.Parse("<!doctype html><body><x<>x</x<>");
        MutableNode y = page.DocumentElement.LastChild.FirstChild;
        Assert.Equal("x<", y.LocalName);
        MutableNode child = y.FirstChild;
        Assert.Equal(page.DocumentElement.LastChild, y.Parent);
        Assert.Equal(y, page.AdoptNode(y));
        Assert.True(y.Parent.IsNull);
        Assert.Equal(child, y.FirstChild);

        MutableDocument doc = MutableDocument.ImplementationCreateDocument(null, null);
        MutableNode moved = doc.AdoptNode(y);
        Assert.True(moved.Parent.IsNull);
        Assert.Same(doc, moved.Document);
        Assert.Equal("x<", moved.LocalName);
        Assert.Equal("x", moved.FirstChild.Data);
        Assert.Same(doc, moved.FirstChild.Document);
        // The original handles are gone.
        Assert.True(y.IsStale);
        Assert.True(child.IsStale);
    }

    [Fact]
    public void Adopting_an_element_with_an_odd_name_works()
    {
        MutableDocument page = WptNodes.Html();
        MutableNode x = page.CreateElementDom(":good:times:");
        Assert.Equal(x, page.AdoptNode(x));
        MutableDocument doc = MutableDocument.ImplementationCreateDocument(null, null);
        MutableNode moved = doc.AdoptNode(x);
        Assert.True(moved.Parent.IsNull);
        Assert.Same(doc, moved.Document);
        Assert.Equal(":good:times:", moved.LocalName);
    }

    [Fact]
    public void Explicitly_adopting_a_doctype_removes_it_from_its_document()
    {
        MutableDocument page = WptNodes.Html();
        MutableNode doctype = page.Doctype;
        Assert.Equal(page.Root, doctype.Parent);
        Assert.Equal(doctype, page.AdoptNode(doctype));
        Assert.True(doctype.Parent.IsNull);
        Assert.Same(page, doctype.Document);
        Assert.True(page.Doctype.IsNull);
    }

    [Fact]
    public void Adopting_a_document_or_a_shadow_root_throws()
    {
        MutableDocument page = WptNodes.Html();
        MutableDocument other = MutableDocument.ImplementationCreateDocument(null, null);
        WptNodes.Throws(DomExceptionKind.NotSupportedError, () => page.AdoptNode(other.Root));
        WptNodes.Throws(DomExceptionKind.NotSupportedError, () => page.AdoptNode(page.Root));
        MutableNode host = page.CreateElement("div");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => page.AdoptNode(root));
        // Neither document changed.
        Assert.False(page.Doctype.IsNull);
        Assert.Equal(root, host.ShadowRoot);
    }

    [Fact]
    public void Adopting_an_element_adopts_its_attribute_nodes()
    {
        MutableDocument doc = MutableDocument.CreateHtmlDocument("Title");
        MutableDocument page = WptNodes.Html();
        MutableNode div = doc.CreateElement("div");
        div.SetAttribute("data-a", "1");
        MutableAttrNode attr = div.GetAttributeNode("data-a");
        Assert.Same(doc, attr.Document);
        var hooks = new Recorder();
        page.AddMutationHooks(hooks);
        MutableNode moved = page.AdoptNode(div);
        Assert.Same(page, moved.Document);
        MutableAttrNode after = moved.GetAttributeNode("data-a");
        Assert.Same(page, after.Document);
        Assert.Equal("1", after.Value);
        Assert.Equal(moved, after.OwnerElement);
        // Attribute node identity is preserved: the hook says which new node replaces the old one, and asking again gives the same handle.
        Assert.Single(hooks.AttrMoves);
        Assert.Equal(attr, hooks.AttrMoves[0].Old);
        Assert.Equal(after, hooks.AttrMoves[0].New);
        Assert.Equal(after, moved.GetAttributeNode("data-a"));
        Assert.True(attr.IsStale);
    }

    [Fact]
    public void Inserting_an_element_into_another_document_adopts_its_attribute_nodes()
    {
        MutableDocument doc = MutableDocument.CreateHtmlDocument("Title");
        MutableDocument page = WptNodes.Html();
        MutableNode div = doc.CreateElement("div");
        MutableAttrNode attr = doc.CreateAttribute("data-b");
        div.SetAttributeNode(attr);
        MutableNode inserted = WptNodes.Body(page).AppendChild(div);
        Assert.Same(page, inserted.Document);
        Assert.NotEqual(div, inserted);
        Assert.Same(page, inserted.GetAttributeNode("data-b").Document);
        inserted.Remove();
    }

    [Fact]
    public void Adopting_an_element_adopts_its_namespaced_attributes()
    {
        MutableDocument doc = MutableDocument.CreateHtmlDocument("Title");
        MutableDocument page = WptNodes.Html();
        MutableNode el = doc.CreateElement("a");
        el.SetAttributeNS("x", "y", "1");
        MutableNode moved = page.AdoptNode(el);
        Assert.Same(page, moved.Document);
        Assert.Same(page, moved.GetAttributeNode("y").Document);
        Assert.Same(page, moved.GetAttributeNodeNS("x", "y").Document);
        Assert.Same(page, moved.AttributeNodeAt(0).Document);
        Assert.Equal("1", moved.GetAttributeNS("x", "y"));
    }

    // ---- Document-importNode.html ----

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public void ImportNode_copies_and_leaves_the_original(bool? deep)
    {
        MutableDocument doc = MutableDocument.CreateHtmlDocument("Title");
        MutableDocument page = WptNodes.Html();
        MutableNode div = doc.DocumentElement.LastChild.AppendChild(doc.CreateElement("div"));
        div.AppendChild(doc.CreateElement("span"));
        MutableNode newDiv = deep is null ? page.ImportNode(div, false) : page.ImportNode(div, deep.Value);
        Assert.Same(doc, div.Document);
        Assert.Same(doc, div.FirstChild.Document);
        Assert.Same(page, newDiv.Document);
        Assert.True(newDiv.Parent.IsNull);
        if (deep == true)
        {
            Assert.Same(page, newDiv.FirstChild.Document);
            Assert.Equal("span", newDiv.FirstChild.LocalName);
        }
        else
        {
            Assert.True(newDiv.FirstChild.IsNull);
        }

        // The original is still where it was.
        Assert.Equal(doc.DocumentElement.LastChild, div.Parent);
    }

    [Fact]
    public void ImportNode_of_an_attribute_keeps_namespace_and_prefix()
    {
        MutableDocument doc = MutableDocument.CreateHtmlDocument("Title");
        MutableDocument page = WptNodes.Html();
        MutableNode body = doc.DocumentElement.LastChild;
        body.SetAttributeNS("http://example.com/", "p:name", "value");
        MutableAttrNode original = body.GetAttributeNodeNS("http://example.com/", "name");
        MutableAttrNode imported = page.ImportNode(original);
        Assert.Equal(original.Prefix, imported.Prefix);
        Assert.Equal(original.NamespaceUri, imported.NamespaceUri);
        Assert.Equal(original.LocalName, imported.LocalName);
        Assert.Equal("value", imported.Value);
        Assert.Same(page, imported.Document);
        Assert.True(imported.OwnerElement.IsNull);
        Assert.Equal(body, original.OwnerElement);
    }

    [Fact]
    public void ImportNode_refuses_documents_and_shadow_roots_and_runs_the_cloning_steps()
    {
        MutableDocument a = WptNodes.Html();
        MutableDocument b = WptNodes.Html();
        WptNodes.Throws(DomExceptionKind.NotSupportedError, () => b.ImportNode(a.Root));
        MutableNode host = a.CreateElement("div");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { Clonable = true });
        WptNodes.Throws(DomExceptionKind.NotSupportedError, () => b.ImportNode(root));

        root.AppendChild(a.CreateElement("span"));
        MutableNode copy = b.ImportNode(host, true);
        Assert.False(copy.ShadowRoot.IsNull);
        Assert.Equal("span", copy.ShadowRoot.FirstChild.LocalName);
        Assert.Same(b, copy.ShadowRoot.Document);
        // A root that is not clonable stays behind.
        MutableNode host2 = a.CreateElement("div");
        host2.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.True(b.ImportNode(host2, true).ShadowRoot.IsNull);
    }

    // ---- Node-cloneNode.html ----

    private static void CheckCopy(MutableNode orig, MutableNode copy)
    {
        Assert.NotEqual(orig, copy);
        Assert.Equal(orig.NodeType, copy.NodeType);
        Assert.Equal(orig.NodeName, copy.NodeName);
        if (orig.NodeType == 1)
        {
            Assert.Equal(orig.Prefix, copy.Prefix);
            Assert.Equal(orig.NamespaceUri, copy.NamespaceUri);
            Assert.Equal(orig.LocalName, copy.LocalName);
            Assert.Equal(orig.TagName, copy.TagName);
            Assert.Equal(orig.AttributeCount, copy.AttributeCount);
            for (int i = 0; i < orig.AttributeCount; i++)
            {
                Assert.NotEqual(orig.AttributeNodeAt(i), copy.AttributeNodeAt(i));
                Assert.Equal(orig.AttributeNodeAt(i).Name, copy.AttributeNodeAt(i).Name);
                Assert.Equal(orig.AttributeNodeAt(i).Prefix, copy.AttributeNodeAt(i).Prefix);
                Assert.Equal(orig.AttributeNodeAt(i).NamespaceUri, copy.AttributeNodeAt(i).NamespaceUri);
                Assert.Equal(orig.AttributeNodeAt(i).Value, copy.AttributeNodeAt(i).Value);
            }
        }
    }

    [Fact]
    public void CloneNode_of_each_node_type_keeps_the_properties()
    {
        MutableDocument d = WptNodes.Html();
        foreach (string name in new[] { "a", "div", "template", "table", "x-unknown", "svg" })
        {
            MutableNode e = d.CreateElement(name);
            CheckCopy(e, e.CloneNode());
        }

        MutableNode frag = d.CreateDocumentFragment();
        CheckCopy(frag, frag.CloneNode());
        MutableNode text = d.CreateTextNode("hello world");
        MutableNode tc = text.CloneNode();
        CheckCopy(text, tc);
        Assert.Equal(text.Data, tc.Data);
        MutableNode comment = d.CreateComment("a comment");
        Assert.Equal("a comment", comment.CloneNode().Data);

        MutableNode el = d.CreateElement("foo");
        el.SetAttribute("a", "b");
        el.SetAttribute("c", "d");
        CheckCopy(el, el.CloneNode());
        MutableNode xhtml = d.CreateElementNS(WptNodes.XhtmlNs, "foo:div");
        CheckCopy(xhtml, xhtml.CloneNode());
        MutableNode other = d.CreateElementNS("http://www.example.com/", "foo:div");
        MutableNode oc = other.CloneNode();
        CheckCopy(other, oc);
        Assert.Equal("foo", oc.Prefix);
        Assert.Equal("http://www.example.com/", oc.NamespaceUri);
        el.SetAttributeNS("urn:x", "q:k", "v");
        CheckCopy(el, el.CloneNode());

        MutableNode pi = d.CreateProcessingInstruction("target", "data");
        MutableNode pc = pi.CloneNode();
        CheckCopy(pi, pc);
        Assert.Equal("target", pc.LocalName);
        Assert.Equal("data", pc.Data);
    }

    [Fact]
    public void CloneNode_of_attributes_creates_independent_copies()
    {
        MutableDocument d = WptNodes.Html();
        MutableAttrNode attr = d.CreateAttribute("class");
        MutableAttrNode copy = attr.CloneNode();
        Assert.NotEqual(attr, copy);
        Assert.Equal(attr.NamespaceUri, copy.NamespaceUri);
        Assert.Equal(attr.LocalName, copy.LocalName);
        Assert.Equal(attr.Value, copy.Value);
        attr.Value = "abc";
        Assert.NotEqual(attr.Value, copy.Value);
        Assert.Equal(attr.LocalName, copy.LocalName);
        MutableAttrNode copy2 = attr.CloneNode();
        Assert.Equal("abc", copy2.Value);

        MutableAttrNode ns = d.CreateAttributeNS(WptNodes.XhtmlNs, "foo:class");
        MutableAttrNode nc = ns.CloneNode();
        Assert.Equal(WptNodes.XhtmlNs, nc.NamespaceUri);
        Assert.Equal("foo", nc.Prefix);
        Assert.Equal("class", nc.LocalName);
    }

    [Fact]
    public void CloneNode_of_a_node_with_children_is_deep_only_when_asked()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode parent = d.CreateElement("div");
        MutableNode child1 = d.CreateElement("div");
        MutableNode child2 = d.CreateElement("div");
        MutableNode grandChild = d.CreateElement("div");
        child2.AppendChild(grandChild);
        parent.AppendChild(child1);
        parent.AppendChild(child2);
        MutableNode copy = parent.CloneNode(true);
        CheckCopy(parent, copy);
        Assert.Equal(2, copy.Children.Count());
        Assert.Empty(copy.FirstChild.Children);
        Assert.Single(copy.LastChild.Children);
        CheckCopy(grandChild, copy.LastChild.FirstChild);
        Assert.Empty(parent.CloneNode(false).Children);
    }

    [Fact]
    public void CloneNode_of_a_document_makes_a_new_document_with_the_same_properties()
    {
        MutableDocument doc = MutableDocument.ImplementationCreateDocument(null, null);
        MutableNode copyRoot = doc.Root.CloneNode();
        MutableDocument copy = copyRoot.Document!;
        Assert.NotSame(doc, copy);
        Assert.Equal(9, copyRoot.NodeType);
        Assert.Equal(doc.ContentType, copy.ContentType);
        Assert.Equal("application/xml", copy.ContentType);
        Assert.Equal(doc.CompatMode, copy.CompatMode);
        Assert.True(copy.IsXmlDocument);

        MutableDocument html = MutableDocument.CreateHtmlDocument("title");
        MutableDocument hc = html.Root.CloneNode().Document!;
        Assert.Empty(hc.Root.Children);
        Assert.False(hc.IsXmlDocument);
        Assert.Equal("text/html", hc.ContentType);
        // Shallow: nothing below. Deep: the doctype and the elements come along.
        MutableDocument deep = html.Root.CloneNode(true).Document!;
        Assert.Equal(2, deep.Root.Children.Count());
        Assert.Equal("html", deep.Doctype.NodeName);
        Assert.True(html.Root.IsEqualNode(deep.Root));
        Assert.Equal("title", deep.DocumentElement.FirstChild.FirstChild.TextContent);
    }

    [Fact]
    public void CloneNode_of_a_document_with_a_doctype_keeps_the_doctype()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html PUBLIC \"-//W3C//DTD HTML 4.01//EN\" \"http://www.w3.org/TR/html4/strict.dtd\"><p>x");
        MutableDocument copy = doc.Root.CloneNode(true).Document!;
        Assert.Equal("-//W3C//DTD HTML 4.01//EN", copy.Doctype.PublicId);
        Assert.Equal("http://www.w3.org/TR/html4/strict.dtd", copy.Doctype.SystemId);
        Assert.True(doc.Root.IsEqualNode(copy.Root));
        Assert.Equal(doc.Snapshot().Document.Root.FirstChild.PublicId, copy.Snapshot().Document.Root.FirstChild.PublicId);
    }

    // ---- insertion of nodes of other documents ----

    [Fact]
    public void AppendChild_adopts_a_node_of_another_document_and_returns_its_new_handle()
    {
        MutableDocument a = WptNodes.Html("<div id=src><p>one</p><p>two</p></div>");
        MutableDocument b = WptNodes.Html();
        MutableNode div = WptNodes.Body(a).FirstChild;
        MutableNode p1 = div.FirstChild;
        var hooks = new Recorder();
        b.AddMutationHooks(hooks);
        MutableNode got = WptNodes.Body(b).AppendChild(div);
        Assert.Same(b, got.Document);
        Assert.Equal(WptNodes.Body(b), got.Parent);
        Assert.Equal("<div id=\"src\"><p>one</p><p>two</p></div>", b.SerializeNode(got));
        Assert.True(div.IsStale);
        Assert.True(p1.IsStale);
        Assert.Empty(WptNodes.Body(a).Children);
        Assert.Equal(5, hooks.Moves.Count);
        Assert.Equal(div, hooks.Moves[0].Old);
        Assert.Equal(got, hooks.Moves[0].New);
        Assert.Equal(p1, hooks.Moves[1].Old);
        Assert.Equal(got.FirstChild, hooks.Moves[1].New);
        // The adopting steps run before the insertion steps, for the whole subtree in tree order.
        string[] expected = ["moved DIV", "adopting DIV from html", "moved P", "adopting P from html", "moved #text", "adopting #text from html", "moved P", "adopting P from html", "moved #text", "adopting #text from html", "insert DIV", "insert P", "insert #text", "insert P", "insert #text"];
        Assert.Equal(expected, hooks.Log);
        // The source document committed the removal.
        Assert.True(a.HasPendingChanges);
        a.Commit();
        Assert.Empty(a.Snapshot().Document.DocumentElement.LastChild.ChildNodes.ToArray());
    }

    [Fact]
    public void A_refused_insertion_leaves_the_node_in_its_document()
    {
        MutableDocument a = WptNodes.Html("<div id=src><p>one</p></div>");
        MutableDocument b = WptNodes.Html("<p id=t>text</p>");
        MutableNode div = WptNodes.Body(a).FirstChild;
        MutableNode text = WptNodes.Body(b).FirstChild.FirstChild;
        // A div cannot go into a text node, nor a second element into a document.
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => text.AppendChild(div));
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => b.Root.AppendChild(div));
        Assert.False(div.IsStale);
        Assert.Equal(WptNodes.Body(a), div.Parent);
        Assert.Same(a, div.Document);
        Assert.Equal(WptNodes.Body(b).FirstChild.FirstChild, text);
        // No copy was left behind in the target.
        Assert.Equal(b.AttachedNodeCount, b.NodeCount);
        // A reference child of another document is not a child.
        WptNodes.Throws(DomExceptionKind.NotFoundError, () => WptNodes.Body(b).InsertBefore(a.CreateElement("x"), WptNodes.Body(a)));
    }

    [Fact]
    public void A_depth_limit_of_the_target_refuses_the_insertion_and_leaves_the_source_alone()
    {
        MutableDocument a = WptNodes.Html();
        MutableNode chain = a.CreateElement("div");
        MutableNode cur = chain;
        for (int i = 0; i < 20; i++)
        {
            cur = cur.AppendChild(a.CreateElement("div"));
        }

        WptNodes.Body(a).AppendChild(chain);
        MutableDocument b = MutableDocument.Parse("<!doctype html><body>", null, new MutableDocumentOptions { MaxDepth = 10 });
        DomException ex = Assert.Throws<DomException>(() => WptNodes.Body(b).AppendChild(chain));
        Assert.Equal(DomExceptionKind.LimitExceeded, ex.Kind);
        Assert.False(chain.IsStale);
        Assert.Equal(WptNodes.Body(a), chain.Parent);
        Assert.Equal(b.AttachedNodeCount, b.NodeCount);
    }

    [Fact]
    public void A_node_limit_of_the_target_refuses_the_adoption_without_a_leak()
    {
        MutableDocument a = WptNodes.Html();
        MutableNode big = a.CreateElement("div");
        for (int i = 0; i < 50; i++)
        {
            big.AppendChild(a.CreateElement("p"));
        }

        MutableDocument b = MutableDocument.Parse("<!doctype html><body>", null, new MutableDocumentOptions { MaxNodes = 30 });
        int before = b.NodeCount;
        WptNodes.Throws(DomExceptionKind.LimitExceeded, () => b.AdoptNode(big));
        WptNodes.Throws(DomExceptionKind.LimitExceeded, () => WptNodes.Body(b).AppendChild(big));
        Assert.Equal(before, b.NodeCount);
        Assert.False(big.IsStale);
        Assert.Equal(50, big.Children.Count());
    }

    [Fact]
    public void A_fragment_of_another_document_gives_up_its_children_one_by_one()
    {
        MutableDocument a = WptNodes.Html();
        MutableDocument b = WptNodes.Html();
        MutableNode frag = a.CreateDocumentFragment();
        frag.AppendChild(a.CreateElement("i"));
        frag.AppendChild(a.CreateTextNode("t"));
        MutableNode got = WptNodes.Body(b).AppendChild(frag);
        // The call returns the (now empty) fragment, as the DOM does.
        Assert.Equal(frag, got);
        Assert.Empty(frag.Children);
        Assert.Equal("<i></i>t", b.SerializeChildren(WptNodes.Body(b)));
        Assert.Equal(b.AttachedNodeCount, b.NodeCount);
    }

    [Fact]
    public void ReplaceChild_InsertBefore_PrependChild_and_ReplaceChildren_adopt_too()
    {
        MutableDocument a = WptNodes.Html("<b id=x></b><i id=y></i><u id=z></u>");
        MutableDocument b = WptNodes.Html("<p id=1></p><p id=2></p>");
        MutableNode body = WptNodes.Body(b);
        MutableNode first = body.FirstChild;
        MutableNode x = WptNodes.Body(a).FirstChild;
        MutableNode y = x.NextSibling;
        MutableNode z = y.NextSibling;
        MutableNode got = body.InsertBefore(x, first);
        Assert.Equal(got, body.FirstChild);
        Assert.Same(b, got.Document);
        body.ReplaceChild(y, first);
        Assert.Equal("<b id=\"x\"></b><i id=\"y\"></i><p id=\"2\"></p>", b.SerializeChildren(body));
        body.PrependChild(z);
        Assert.Equal("u", body.FirstChild.LocalName);
        Assert.Same(b, body.FirstChild.Document);

        MutableDocument c = WptNodes.Html("<em></em>");
        MutableNode em = WptNodes.Body(c).FirstChild;
        body.ReplaceChildren([em, b.CreateElement("s")]);
        Assert.Equal("<em></em><s></s>", b.SerializeChildren(body));
        // ReplaceChildren with a node that does not fit changes nothing and adopts nothing.
        MutableDocument e = WptNodes.Html("<span></span>");
        MutableNode span = WptNodes.Body(e).FirstChild;
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => body.ReplaceChildren([span, b.Doctype]));
        Assert.False(span.IsStale);
        Assert.Equal("<em></em><s></s>", b.SerializeChildren(body));
    }

    // ---- what moves with the node ----

    [Fact]
    public void Shadow_roots_template_contents_and_namespaces_move_with_the_element()
    {
        MutableDocument a = WptNodes.Html();
        MutableNode host = a.CreateElement("div");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { DelegatesFocus = true });
        root.AppendChild(a.CreateElement("span"));
        MutableNode tpl = a.CreateElement("template");
        tpl.TemplateContent.AppendChild(a.CreateElement("em"));
        host.AppendChild(tpl);
        MutableNode svg = host.AppendChild(a.CreateElementNS(WptNodes.SvgNs, "svg:rect"));
        MutableNode foo = host.AppendChild(a.CreateElementNS("urn:foo", "f:bar"));
        foo.SetAttributeNS("urn:foo", "f:attr", "v");

        MutableDocument b = WptNodes.Html();
        MutableNode moved = b.AdoptNode(host);
        Assert.Same(b, moved.Document);
        Assert.False(moved.ShadowRoot.IsNull);
        Assert.Equal(ShadowRootMode.Closed, moved.ShadowRoot.ShadowRootMode);
        Assert.True(moved.ShadowRoot.DelegatesFocus);
        Assert.Equal("span", moved.ShadowRoot.FirstChild.LocalName);
        Assert.Equal("em", moved.FirstChild.TemplateContent.FirstChild.LocalName);
        MutableNode movedSvg = moved.Children.ElementAt(1);
        Assert.Equal(WptNodes.SvgNs, movedSvg.NamespaceUri);
        Assert.Equal("svg", movedSvg.Prefix);
        Assert.Equal(ElementNamespace.Svg, movedSvg.Namespace);
        MutableNode movedFoo = moved.LastChild;
        Assert.Equal("urn:foo", movedFoo.NamespaceUri);
        Assert.Equal("f:bar", movedFoo.QualifiedName);
        Assert.Equal("v", movedFoo.GetAttributeNS("urn:foo", "attr"));
        Assert.Equal(ElementNamespace.Other, movedFoo.Namespace);
        Assert.True(host.IsStale);
        Assert.True(root.IsStale);
        _ = svg;

        // And it snapshots: the prefix and namespace survive in the arena, and the markup follows HTML 13.3.
        WptNodes.Body(b).AppendChild(moved);
        b.Commit();
        Document snap = b.Snapshot().Document;
        Node sFoo = snap.DocumentElement.LastChild.LastChild.LastChild;
        Assert.Equal("urn:foo", sFoo.NamespaceURI);
        Assert.Equal("f", sFoo.Prefix);
        Assert.Equal("f:bar", sFoo.QualifiedName);
        Assert.Equal(ElementNamespace.Other, sFoo.Namespace);
        Assert.Equal("urn:foo", sFoo.Attributes[0].NamespaceUri);
        Assert.Equal("f", sFoo.Attributes[0].Prefix);
        Assert.Equal(AttributeNamespace.Other, sFoo.Attributes[0].Namespace);
        Assert.Equal("<f:bar f:attr=\"v\"></f:bar>", snap.SerializeNode(sFoo));
        Assert.Contains("<rect></rect>", b.SerializeNode(moved));
    }

    [Fact]
    public void A_custom_element_gets_its_adoptedCallback_before_connectedCallback()
    {
        MutableDocument a = WptNodes.Html();
        var def = new CustomElementTests.Def("x-adopt");
        a.CustomElements.Define(def);
        MutableNode el = a.CreateElement("x-adopt");
        Assert.Equal(CustomElementState.Custom, a.CustomElements.GetState(el));
        def.Log.Clear();

        MutableDocument b = WptNodes.Html();
        b.CustomElements.Define(new CustomElementTests.Def("x-other"));
        // The element keeps its definition and its state in the new document.
        MutableNode got = WptNodes.Body(b).AppendChild(el);
        Assert.Equal(["adopted", "connected"], def.Take());
        Assert.Equal(CustomElementState.Custom, b.CustomElements.GetState(got));

        MutableDocument c = WptNodes.Html();
        MutableNode again = c.AdoptNode(got);
        // The disconnectedCallback runs at once (the old document had a reaction scope). The new document had no registry, so it got one, and with
        // nothing on its reaction stack the adoptedCallback waits on the backup queue for the host's microtask.
        Assert.Equal(["disconnected"], def.Take());
        Assert.True(c.CustomElements.HasPendingBackupQueue);
        c.CustomElements.ProcessBackupElementQueue();
        Assert.Equal(["adopted"], def.Take());
        Assert.Same(c, again.Document);
    }

    [Fact]
    public void Observers_of_the_old_document_see_the_removal_and_none_are_carried_over()
    {
        MutableDocument a = WptNodes.Html("<div id=d><p>x</p></div>");
        MutableNode body = WptNodes.Body(a);
        MutableNode div = body.FirstChild;
        var records = new List<MutationRecord>();
        var mo = new MutationObserver((r, _) => records.AddRange(r));
        mo.Observe(body, new MutationObserverInit { ChildList = true, Subtree = true });
        MutableDocument b = WptNodes.Html();
        MutableNode moved = b.AdoptNode(div);
        a.NotifyMutationObservers();
        Assert.Single(records);
        Assert.Equal("childList", records[0].TypeName);
        Assert.Equal(body, records[0].Target);
        Assert.Equal([div], records[0].RemovedNodes.ToArray());
        Assert.Same(b, moved.Document);
        // A new document's edits do not reach the observer of the old one.
        moved.AppendChild(b.CreateElement("q"));
        b.NotifyMutationObservers();
        Assert.Single(records);
    }

    [Fact]
    public void Moving_a_very_deep_tree_between_documents_does_not_recurse()
    {
        MutableDocument a = WptNodes.Html();
        var opt = new MutableDocumentOptions { MaxDepth = 100000 };
        MutableDocument big = MutableDocument.Parse("<!doctype html><body>", null, opt);
        MutableNode top = big.CreateElement("div");
        MutableNode cur = top;
        for (int i = 0; i < 20000; i++)
        {
            MutableNode n = big.CreateElement("div");
            cur.AppendChild(n);
            cur = n;
        }

        MutableDocument dest = MutableDocument.Parse("<!doctype html><body>", null, opt);
        MutableNode moved = dest.AdoptNode(top);
        int depth = 0;
        for (MutableNode n = moved; !n.IsNull; n = n.FirstChild)
        {
            depth++;
        }

        Assert.Equal(20001, depth);
        Assert.Equal(20001, dest.DetachedRootCount > 0 ? dest.NodeCount - dest.AttachedNodeCount : 0);
        _ = a;
    }

    // ---- the template contents owner document ----

    [Fact]
    public void Template_contents_have_an_inert_owner_document()
    {
        MutableDocument a = WptNodes.Html();
        MutableNode tpl = a.CreateElement("template");
        MutableNode inContent = tpl.TemplateContent.AppendChild(a.CreateElement("p"));
        MutableDocument inert = a.TemplateContentsOwnerDocument;
        Assert.NotSame(a, inert);
        Assert.Same(inert, a.NodeDocumentOf(inContent));
        Assert.Same(inert, a.NodeDocumentOf(tpl.TemplateContent));
        Assert.Same(a, a.NodeDocumentOf(tpl));
        Assert.Same(a.TemplateContentsOwnerDocument, a.TemplateContentsOwnerDocument);
        Assert.Same(inert, inert.TemplateContentsOwnerDocument);
        Assert.False(inert.IsXmlDocument);
        // A node made by the inert document goes into the content by adoption.
        MutableNode made = inert.CreateElement("em");
        MutableNode got = tpl.TemplateContent.AppendChild(made);
        Assert.Same(a, got.Document);
        Assert.Equal("<p></p><em></em>", a.SerializeChildren(tpl.TemplateContent));
    }
}
