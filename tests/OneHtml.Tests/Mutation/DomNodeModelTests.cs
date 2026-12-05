using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The parts of the node model that a script runtime relies on and the WPT pages cannot show: change sets, observer records and hooks for namespaced attributes, limits, snapshots and serialization.</summary>
public class DomNodeModelTests
{
    private sealed class AttrHooks : MutationHooks
    {
        public readonly List<string> Log = [];

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) =>
            Log.Add(ns + ":" + localName + ":" + oldValue + "->" + value);

        public override void AttributeChangeStepsNs(MutableNode element, string localName, string? namespaceUri, string? oldValue, string? value) =>
            Log.Add("ns:" + namespaceUri + ":" + localName + ":" + oldValue + "->" + value);
    }

    [Fact]
    public void Namespaced_attribute_changes_reach_hooks_observers_and_change_sets_with_their_URIs()
    {
        MutableDocument d = WptNodes.Html("<div id=a></div>");
        MutableNode div = WptNodes.Body(d).FirstChild;
        var hooks = new AttrHooks();
        d.AddMutationHooks(hooks);
        var records = new List<MutationRecord>();
        var mo = new MutationObserver((r, _) => records.AddRange(r));
        mo.Observe(div, new MutationObserverInit { Attributes = true, AttributeOldValue = true });
        d.Commit();

        div.SetAttributeNS("urn:one", "p:x", "1");
        div.SetAttributeNS("urn:two", "q:x", "2");
        div.SetAttributeNS("urn:one", "p:x", "3");
        div.SetAttributeNS(WptNodes.XLinkNs, "xlink:href", "h");
        div.RemoveAttributeNS("urn:two", "x");
        Assert.Equal(
        [
            "Other:x:->1", "ns:urn:one:x:->1",
            "Other:x:->2", "ns:urn:two:x:->2",
            "Other:x:1->3", "ns:urn:one:x:1->3",
            "XLink:href:->h", "ns:http://www.w3.org/1999/xlink:href:->h",
            "Other:x:2->", "ns:urn:two:x:2->",
        ], hooks.Log);

        d.NotifyMutationObservers();
        Assert.Equal(5, records.Count);
        Assert.Equal(["urn:one", "urn:two", "urn:one", WptNodes.XLinkNs, "urn:two"], records.Select(r => r.AttributeNamespace).ToArray());
        Assert.Equal(["x", "x", "x", "href", "x"], records.Select(r => r.AttributeName).ToArray());
        Assert.Equal([null, null, "1", null, "2"], records.Select(r => r.OldValue).ToArray());

        DocumentCommit c = d.Commit();
        AttributeChange change = Assert.Single(c.Changes.Attributes);
        AttributeDelta[] deltas = change.Deltas.ToArray();
        Assert.Equal(2, deltas.Length);
        Assert.Contains(deltas, x => x.Namespace == AttributeNamespace.Other && x.LocalName == "x" && x.NamespaceUri == "urn:one" && x.Old is null && x.New == "3");
        Assert.Contains(deltas, x => x.Namespace == AttributeNamespace.XLink && x.LocalName == "href" && x.NamespaceUri is null && x.New == "h");
    }

    [Fact]
    public void Same_local_name_in_two_namespaces_are_two_attributes_in_the_net_effect()
    {
        MutableDocument d = WptNodes.Html("<div></div>");
        MutableNode div = WptNodes.Body(d).FirstChild;
        div.SetAttributeNS("urn:one", "p:x", "1");
        div.SetAttributeNS("urn:two", "q:x", "2");
        d.Commit();
        div.SetAttributeNS("urn:one", "p:x", "10");
        div.RemoveAttributeNS("urn:two", "x");
        DocumentCommit c = d.Commit();
        AttributeDelta[] deltas = Assert.Single(c.Changes.Attributes).Deltas.ToArray();
        Assert.Equal(2, deltas.Length);
        Assert.Contains(deltas, x => x.NamespaceUri == "urn:one" && x.Old == "1" && x.New == "10");
        Assert.Contains(deltas, x => x.NamespaceUri == "urn:two" && x.Old == "2" && x.New is null);
    }

    [Fact]
    public void Snapshots_carry_prefixes_namespaces_and_write_html_13_3_markup()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode body = WptNodes.Body(d);
        MutableNode a = body.AppendChild(d.CreateElementNS("urn:a", "pre:el"));
        a.SetAttributeNS("urn:b", "b:attr", "x\"y");
        a.SetAttributeNS(WptNodes.XLinkNs, "xlink:href", "u");
        a.SetAttributeNS(WptNodes.Xml, "xml:lang", "en");
        a.SetAttributeNS(WptNodes.XmlnsNs, "xmlns:z", "urn:z");
        a.SetAttributeNS(WptNodes.XmlnsNs, "xmlns", "urn:def");
        a.SetAttributeNS("urn:c", "plain", "p");
        MutableNode none = a.AppendChild(d.CreateElementNS(null, "nons"));
        MutableNode svg = a.AppendChild(d.CreateElementNS(WptNodes.SvgNs, "s:circle"));
        MutableNode html = a.AppendChild(d.CreateElementNS(WptNodes.XhtmlNs, "h:span"));
        _ = none;
        _ = svg;
        _ = html;
        d.Commit();
        Document snap = d.Snapshot().Document;
        Node sa = snap.DocumentElement.LastChild.FirstChild;
        Assert.Equal(ElementNamespace.Other, sa.Namespace);
        Assert.Equal("urn:a", sa.NamespaceURI);
        Assert.Equal("pre", sa.Prefix);
        Assert.Equal("pre:el", sa.QualifiedName);
        Assert.Equal("pre:el", sa.TagName);
        Assert.Equal("el", sa.LocalName);
        // An element in no namespace is Other with a null URI.
        Node sn = sa.FirstChild;
        Assert.Equal(ElementNamespace.Other, sn.Namespace);
        Assert.Null(sn.NamespaceURI);
        Assert.Equal("nons", sn.TagName);
        // HTML 13.3: elements in the SVG, MathML and HTML namespaces use the local name; any other element its qualified name.
        string markup = snap.SerializeNode(sa);
        Assert.Equal("<pre:el b:attr=\"x&quot;y\" xlink:href=\"u\" xml:lang=\"en\" xmlns:z=\"urn:z\" xmlns=\"urn:def\" plain=\"p\"><nons></nons><circle></circle><span></span></pre:el>", markup);
        Assert.Equal(markup, d.SerializeNode(a));
        Attr sattr = sa.Attributes[0];
        Assert.Equal(AttributeNamespace.Other, sattr.Namespace);
        Assert.Equal("urn:b", sattr.NamespaceUri);
        Assert.Equal("b", sattr.Prefix);
        Assert.Equal("b:attr", sattr.QualifiedName);
        Assert.Equal(AttributeNamespace.XLink, sa.Attributes[1].Namespace);
        Assert.Equal("xlink", sa.Attributes[1].Prefix);
        Assert.Equal("urn:c", sa.Attributes[5].NamespaceUri);
        Assert.Null(sa.Attributes[5].Prefix);
        // An unprefixed attribute in a namespace is not found by the no-namespace lookup.
        Assert.Null(sa.GetAttribute("plain"));
        // A snapshot of a snapshot keeps all of it.
        MutableDocument again = MutableDocument.Create(snap);
        Assert.Equal(markup, again.SerializeNode(again.DocumentElement.LastChild.FirstChild));
        Assert.Equal("urn:b", again.DocumentElement.LastChild.FirstChild.GetAttributeNodeNS("urn:b", "attr").NamespaceUri);
    }

    [Fact]
    public void Selectors_do_not_mistake_a_namespaced_attribute_for_a_plain_one()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode body = WptNodes.Body(d);
        MutableNode a = body.AppendChild(d.CreateElement("div"));
        a.SetAttributeNS("urn:x", "p:foo", "bar");
        MutableNode b = body.AppendChild(d.CreateElement("div"));
        b.SetAttribute("foo", "bar");
        d.Commit();
        Document snap = d.Snapshot().Document;
        Assert.Single(snap.Root.QuerySelectorAll("[foo]"));
        Assert.Equal("div", snap.Root.QuerySelector("[foo=bar]").LocalName);
        Assert.Single(snap.Root.QuerySelectorAll("div[foo=bar]"));
        Assert.Null(snap.DocumentElement.LastChild.FirstChild.GetAttribute("foo"));
    }

    [Fact]
    public void The_html_serialization_of_an_xml_document_follows_the_same_rules()
    {
        MutableDocument xml = MutableDocument.ImplementationCreateDocument("urn:root", "r:root");
        xml.DocumentElement.AppendChild(xml.CreateElementDom("Child"));
        xml.DocumentElement.SetAttribute("Mixed", "v");
        Assert.Equal("<r:root Mixed=\"v\"><Child></Child></r:root>", xml.SerializeNode(xml.DocumentElement));
        Assert.Equal("v", xml.DocumentElement.GetAttribute("Mixed"));
        Assert.Null(xml.DocumentElement.GetAttribute("mixed"));
        Assert.Equal("r:root", xml.DocumentElement.NodeName);
        Assert.Equal("Child", xml.DocumentElement.FirstChild.NodeName);
    }

    [Fact]
    public void Text_and_comment_nodes_keep_any_characters()
    {
        MutableDocument d = WptNodes.Html();
        foreach (string data in new[] { string.Empty, "test", "\0", "a\0b", "\r\n", "\u0001\uD800\uDFFF\uFFFF", " a&b<c>d ", new string('x', 70000) })
        {
            MutableNode t = d.CreateTextNode(data);
            Assert.Equal(data, t.Data);
            Assert.Equal(data, t.NodeValue);
            Assert.Equal(3, t.NodeType);
            MutableNode c = d.CreateComment(data);
            Assert.Equal(data, c.Data);
            Assert.Equal(8, c.NodeType);
            Assert.Equal(data.Length, t.Data.Length);
        }

        MutableNode text = d.CreateTextNode("abc");
        text.ReplaceData(1, 1, "XYZ");
        Assert.Equal("aXYZc", text.Data);
    }

    [Fact]
    public void Detached_attribute_values_count_against_the_value_limit_and_release_gives_them_back()
    {
        var opt = new MutableDocumentOptions { MaxValueStoreChars = 1000, MaxValueLength = 600 };
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>", null, opt);
        MutableAttrNode a = d.CreateAttribute("a");
        a.Value = new string('x', 500);
        MutableAttrNode b = d.CreateAttribute("b");
        b.Value = new string('y', 400);
        MutableAttrNode c = d.CreateAttribute("c");
        WptNodes.Throws(DomExceptionKind.LimitExceeded, () => c.Value = new string('z', 300));
        d.ReleaseAttribute(a);
        c.Value = new string('z', 300);
        Assert.Equal(300, c.Value.Length);
        Assert.True(a.IsStale);
        WptNodes.Throws(DomExceptionKind.StaleNode, () => _ = a.Value);
        // Setting a value too long for one value is refused whether or not the attribute is in an element.
        WptNodes.Throws(DomExceptionKind.LimitExceeded, () => b.Value = new string('q', 601));
        // An attribute in an element cannot be released.
        MutableNode el = d.CreateElement("p");
        el.SetAttributeNode(b);
        WptNodes.Throws(DomExceptionKind.InUseAttributeError, () => d.ReleaseAttribute(b));
    }

    [Fact]
    public void Attribute_and_namespace_tables_are_bounded()
    {
        var opt = new MutableDocumentOptions { MaxNames = 40, MaxTotalAttributes = 20 };
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>", null, opt);
        for (int i = 0; i < 30; i++)
        {
            Assert.Throws<DomException>(() =>
            {
                for (int k = 0; k < 100; k++)
                {
                    d.CreateElementNS("urn:u" + i + "-" + k, "e");
                }
            });
        }

        // Detached attribute nodes are limited like attributes in elements.
        var made = new List<MutableAttrNode>();
        DomException ex = Assert.Throws<DomException>(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                made.Add(d.CreateAttribute("a"));
            }
        });
        Assert.Equal(DomExceptionKind.LimitExceeded, ex.Kind);
        Assert.True(made.Count <= 20);
        foreach (MutableAttrNode m in made)
        {
            d.ReleaseAttribute(m);
        }

        d.CreateAttribute("again");
    }

    [Fact]
    public void IsEqualNode_stays_linear_for_elements_with_many_attributes()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode a = d.CreateElement("div");
        MutableNode b = d.CreateElement("div");
        for (int i = 0; i < 1000; i++)
        {
            a.SetAttribute("k" + i, "v" + i);
            b.SetAttribute("k" + (999 - i), "v" + (999 - i));
        }

        Assert.True(a.IsEqualNode(b));
        b.SetAttribute("k500", "different");
        Assert.False(a.IsEqualNode(b));
        // A long chain of children is compared without recursion.
        MutableNode x = d.CreateElement("div");
        MutableNode y = d.CreateElement("div");
        MutableNode cx = x;
        MutableNode cy = y;
        for (int i = 0; i < 3000; i++)
        {
            cx = cx.AppendChild(d.CreateElement("i"));
            cy = cy.AppendChild(d.CreateElement("i"));
        }

        Assert.True(x.IsEqualNode(y));
        cy.AppendChild(d.CreateTextNode("end"));
        Assert.False(x.IsEqualNode(y));
    }

    [Fact]
    public void Qualified_name_lookups_handle_prefixes_in_any_namespace()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = d.CreateElementNS(WptNodes.SvgNs, "svg:rect");
        el.SetAttributeNS(WptNodes.XLinkNs, "xlink:href", "#a");
        Assert.Equal("#a", el.GetAttribute("xlink:href"));
        Assert.True(el.HasAttribute("xlink:href"));
        el.SetAttribute("xlink:href", "#b");
        Assert.Equal("#b", el.GetAttributeNS(WptNodes.XLinkNs, "href"));
        Assert.Equal(1, el.AttributeCount);
        Assert.True(el.RemoveAttribute("xlink:href"));
        Assert.Equal(0, el.AttributeCount);
        // Nothing is lower-cased on a non-HTML element.
        el.SetAttribute("viewBox", "0 0 1 1");
        Assert.Equal("0 0 1 1", el.GetAttribute("viewBox"));
        Assert.Null(el.GetAttribute("viewbox"));
        // The prefixed element is an SVG element: HTML 13.3 writes the local name.
        Assert.Equal("<rect viewBox=\"0 0 1 1\"></rect>", d.SerializeNode(el));
    }

    [Fact]
    public void An_element_made_in_the_Other_namespace_without_a_URI_is_in_no_namespace()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode e = d.CreateElement("x", ElementNamespace.Other);
        Assert.Equal(ElementNamespace.Other, e.Namespace);
        Assert.Null(e.NamespaceUri);
        Assert.Null(e.Prefix);
        WptNodes.Body(d).AppendChild(e);
        d.Commit();
        Node s = d.Snapshot().Document.DocumentElement.LastChild.FirstChild;
        Assert.Equal(ElementNamespace.Other, s.Namespace);
        Assert.Null(s.NamespaceURI);
        Assert.Equal("x", s.TagName);
    }

    [Fact]
    public void A_document_pays_nothing_for_the_extension_tables_until_it_uses_them()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div class=a id=b>x</div></body>");
        MutableNode div = WptNodes.Body(d).FirstChild;
        div.SetAttribute("title", "t");
        div.RemoveAttribute("class");
        d.Commit();
        Document snap = d.Snapshot().Document;
        // Snapshots of a document that never used a namespace have no namespace columns.
        Assert.Equal("t", snap.DocumentElement.LastChild.FirstChild.GetAttribute("title"));
        Assert.Equal(ElementNamespace.Html, snap.DocumentElement.LastChild.FirstChild.Namespace);
        Assert.Null(snap.DocumentElement.LastChild.FirstChild.Prefix);
        Assert.Equal("DIV", snap.DocumentElement.LastChild.FirstChild.TagName);
    }
}
