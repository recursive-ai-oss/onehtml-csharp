using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The WPT <c>dom/nodes</c> pages on node types and comparisons, vendored in <c>testdata/wpt/dom-nodes</c> and translated by file:
/// <c>Document-createProcessingInstruction</c>, <c>Document-createCDATASection</c>, <c>DocumentType-literal</c>, <c>DocumentType-remove</c>,
/// <c>Node-isEqualNode</c>, <c>Node-compareDocumentPosition</c> (over a node set built as <c>dom/common.js</c> builds it), <c>Node-normalize</c>,
/// <c>Node-nodeName</c>, <c>Node-nodeValue</c>, <c>Node-textContent</c>, <c>Node-isSameNode</c>, <c>Node-contains</c> and the part-name pages of
/// CSS Shadow Parts. What is not translated, and why, is listed in <c>docs/dom-node-model.md</c>.
/// </summary>
public class WptDomNodeTypeTests
{
    private static MutableDocument Html() => WptNodes.Html();

    // ---- Document-createProcessingInstruction ----

    [Theory]
    [InlineData("A", "?>")]
    [InlineData("\u00B7A", "x")]
    [InlineData("\u00D7A", "x")]
    [InlineData("A\u00D7", "x")]
    [InlineData("\\A", "x")]
    [InlineData("\f", "x")]
    [InlineData("0", "x")]
    [InlineData("", "x")]
    public void CreateProcessingInstruction_rejects_bad_targets_and_data(string target, string data)
    {
        MutableDocument d = Html();
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => d.CreateProcessingInstruction(target, data));
    }

    [Theory]
    [InlineData("xml:fail", "x")]
    [InlineData("A\u00B7A", "x")]
    [InlineData("a0", "x")]
    public void CreateProcessingInstruction_makes_a_node(string target, string data)
    {
        MutableDocument d = Html();
        MutableNode pi = d.CreateProcessingInstruction(target, data);
        Assert.Equal(target, pi.LocalName);
        Assert.Equal(data, pi.Data);
        Assert.Equal(7, pi.NodeType);
        Assert.Equal(target, pi.NodeName);
        Assert.Equal(data, pi.NodeValue);
        Assert.Same(d, pi.Document);
        Assert.Equal(NodeKind.ProcessingInstruction, pi.Kind);
        // It goes into elements, fragments and documents, and serializes as <?target data?>.
        MutableNode div = d.CreateElement("div");
        div.AppendChild(pi);
        Assert.Equal("<div><?" + target + " " + data + "?></div>", d.SerializeNode(div));
        Assert.Equal(data, pi.TextContent);
        pi.NodeValue = "other";
        Assert.Equal("other", pi.Data);
    }

    [Fact]
    public void A_processing_instruction_can_be_a_child_of_a_document()
    {
        MutableDocument d = Html();
        MutableNode pi = d.CreateProcessingInstruction("t", "d");
        d.Root.InsertBefore(pi, d.DocumentElement);
        Assert.Equal(pi, d.DocumentElement.PreviousSibling);
        d.Commit();
        Assert.Equal(NodeKind.ProcessingInstruction, d.Snapshot().Document.Root.FirstChild.NextSibling.Kind);
    }

    // ---- Document-createCDATASection, createCDATASection in an XML document ----

    [Fact]
    public void CreateCDATASection_throws_in_html_documents()
    {
        WptNodes.Throws(DomExceptionKind.NotSupportedError, () => Html().CreateCDataSection("foo"));
    }

    [Fact]
    public void CreateCDATASection_in_an_xml_document()
    {
        MutableDocument xml = MutableDocument.CreateEmpty();
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => xml.CreateCDataSection("a]]>b"));
        MutableNode c = xml.CreateCDataSection("1234");
        Assert.Equal(4, c.NodeType);
        Assert.Equal("#cdata-section", c.NodeName);
        Assert.True(c.IsCDataSection);
        Assert.Equal("1234", c.NodeValue);
        Assert.Equal("1234", c.TextContent);
        Assert.Equal(NodeKind.Text, c.Kind);
        // It inserts as text does: into an element of an HTML document (the page's common.js does this), not into a document.
        MutableDocument page = Html();
        MutableNode p = page.CreateElement("p");
        p.AppendChild(c);
        Assert.Same(page, p.FirstChild.Document);
        Assert.True(p.FirstChild.IsCDataSection);
        p.AppendChild(xml.CreateCDataSection("5678"));
        p.AppendChild(page.CreateTextNode("9012"));
        Assert.Equal("123456789012", p.TextContent);
        Assert.Equal(4, p.FirstChild.NodeType);
        Assert.Equal(3, p.LastChild.NodeType);
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => xml.Root.AppendChild(xml.CreateCDataSection("x")));
        // The clone is a CDATA section; equality tells it from text.
        MutableNode clone = p.FirstChild.Document!.CloneNode(p.FirstChild);
        Assert.True(clone.IsCDataSection);
        Assert.False(clone.IsEqualNode(page.CreateTextNode("1234")));
        Assert.True(clone.IsEqualNode(p.FirstChild));
    }

    // ---- DocumentType ----

    [Fact]
    public void A_parsed_doctype_keeps_its_name_and_identifiers()
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html PUBLIC \"STAFF\" \"staffNS.dtd\"><title>x</title>");
        MutableNode doctype = d.Root.FirstChild;
        Assert.Equal(10, doctype.NodeType);
        Assert.Equal("html", doctype.NodeName);
        Assert.Equal("STAFF", doctype.PublicId);
        Assert.Equal("staffNS.dtd", doctype.SystemId);
        Assert.Equal(doctype, d.Doctype);
        // The snapshot has the same identifiers, also after a commit.
        d.DocumentElement.SetAttribute("lang", "en");
        d.Commit();
        Node snapDoctype = d.Snapshot().Document.Root.FirstChild;
        Assert.Equal("STAFF", snapDoctype.PublicId);
        Assert.Equal("staffNS.dtd", snapDoctype.SystemId);
    }

    [Fact]
    public void DocumentType_remove_and_the_insertion_rules()
    {
        MutableDocument d = MutableDocument.CreateEmpty();
        MutableNode doctype = d.CreateDocumentType("html", "", "");
        d.Root.AppendChild(doctype);
        Assert.Equal(doctype, d.Doctype);
        doctype.Remove();
        Assert.True(doctype.Parent.IsNull);
        Assert.True(d.Doctype.IsNull);
        // remove() on a detached doctype does nothing.
        doctype.Remove();
        // A doctype only goes into a document, before its element, once.
        MutableNode el = d.CreateElement("a");
        d.Root.AppendChild(el);
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.AppendChild(doctype));
        d.Root.InsertBefore(doctype, el);
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(d.CreateDocumentType("x", "", ""), el));
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => el.AppendChild(d.CreateDocumentType("y", "", "")));
        WptNodes.Throws(DomExceptionKind.HierarchyRequestError, () => d.CreateDocumentFragment().AppendChild(d.CreateDocumentType("y", "", "")));
    }

    [Fact]
    public void A_doctype_clone_keeps_name_and_identifiers_and_the_snapshot_writes_them()
    {
        MutableDocument d = Html();
        MutableNode dt = d.CreateDocumentType("html", "public", "system");
        MutableNode copy = d.CloneNode(dt);
        Assert.NotEqual(dt, copy);
        Assert.Equal("html", copy.NodeName);
        Assert.Equal("public", copy.PublicId);
        Assert.Equal("system", copy.SystemId);
        Assert.True(dt.IsEqualNode(copy));
        MutableDocument fresh = MutableDocument.CreateEmpty();
        fresh.Root.AppendChild(dt);
        fresh.Commit();
        Assert.Equal("public", fresh.Snapshot().Document.Root.FirstChild.PublicId);
    }

    // ---- Node-isEqualNode ----

    [Fact]
    public void IsEqualNode_doctypes_elements_attributes_and_character_data()
    {
        MutableDocument d = Html();
        MutableNode d1 = d.CreateDocumentType("qualifiedName", "publicId", "systemId");
        Assert.True(d1.IsEqualNode(d1));
        Assert.True(d1.IsEqualNode(d.CreateDocumentType("qualifiedName", "publicId", "systemId")));
        Assert.False(d1.IsEqualNode(d.CreateDocumentType("qualifiedName2", "publicId", "systemId")));
        Assert.False(d1.IsEqualNode(d.CreateDocumentType("qualifiedName", "publicId2", "systemId")));
        Assert.False(d1.IsEqualNode(d.CreateDocumentType("qualifiedName", "publicId", "systemId3")));

        MutableNode e1 = d.CreateElementNS("namespace", "prefix:localName");
        Assert.True(e1.IsEqualNode(e1));
        Assert.True(e1.IsEqualNode(d.CreateElementNS("namespace", "prefix:localName")));
        Assert.False(e1.IsEqualNode(d.CreateElementNS("namespace2", "prefix:localName")));
        Assert.False(e1.IsEqualNode(d.CreateElementNS("namespace", "prefix2:localName")));
        Assert.False(e1.IsEqualNode(d.CreateElementNS("namespace", "prefix:localName2")));
        MutableNode e6 = d.CreateElementNS("namespace", "prefix:localName");
        e6.SetAttribute("foo", "bar");
        Assert.False(e1.IsEqualNode(e6));

        MutableNode a1 = AttrElement(d, "namespace", "prefix:localName", "value");
        Assert.True(a1.IsEqualNode(a1));
        Assert.True(a1.IsEqualNode(AttrElement(d, "namespace", "prefix:localName", "value")));
        Assert.False(a1.IsEqualNode(AttrElement(d, "namespace2", "prefix:localName", "value")));
        Assert.True(a1.IsEqualNode(AttrElement(d, "namespace", "prefix2:localName", "value")));
        Assert.False(a1.IsEqualNode(AttrElement(d, "namespace", "prefix:localName2", "value")));
        Assert.False(a1.IsEqualNode(AttrElement(d, "namespace", "prefix:localName", "value2")));

        // Attributes in a different order are equal.
        MutableNode o1 = d.CreateElement("x");
        o1.SetAttribute("a", "1");
        o1.SetAttribute("b", "2");
        MutableNode o2 = d.CreateElement("x");
        o2.SetAttribute("b", "2");
        o2.SetAttribute("a", "1");
        Assert.True(o1.IsEqualNode(o2));

        MutableNode pi1 = d.CreateProcessingInstruction("target", "data");
        Assert.True(pi1.IsEqualNode(d.CreateProcessingInstruction("target", "data")));
        Assert.False(pi1.IsEqualNode(d.CreateProcessingInstruction("target2", "data")));
        Assert.False(pi1.IsEqualNode(d.CreateProcessingInstruction("target", "data2")));
        Assert.True(d.CreateTextNode("data").IsEqualNode(d.CreateTextNode("data")));
        Assert.False(d.CreateTextNode("data").IsEqualNode(d.CreateTextNode("data2")));
        Assert.True(d.CreateComment("data").IsEqualNode(d.CreateComment("data")));
        Assert.False(d.CreateComment("data").IsEqualNode(d.CreateComment("data2")));
        Assert.False(d.CreateComment("data").IsEqualNode(d.CreateTextNode("data")));
        Assert.True(d.CreateDocumentFragment().IsEqualNode(d.CreateDocumentFragment()));
        Assert.False(d.CreateComment("data").IsEqualNode(default));
    }

    private static MutableNode AttrElement(MutableDocument d, string ns, string qname, string value)
    {
        MutableNode e = d.CreateElement("element");
        e.SetAttributeNS(ns, qname, value);
        return e;
    }

    [Fact]
    public void IsEqualNode_compares_documents_by_their_children()
    {
        MutableDocument one = MutableDocument.ImplementationCreateDocument("", "");
        MutableDocument two = MutableDocument.ImplementationCreateDocument("", "");
        Assert.True(one.Root.IsEqualNode(one.Root));
        Assert.True(one.Root.IsEqualNode(two.Root));
        MutableDocument impl = Html();
        MutableDocument three = MutableDocument.ImplementationCreateDocument(WptNodes.XhtmlNs, "html", impl.CreateDocumentType("html", "", ""));
        three.DocumentElement.AppendChild(three.CreateElementDom("head"));
        three.DocumentElement.AppendChild(three.CreateElementDom("body"));
        MutableDocument four = MutableDocument.CreateHtmlDocument();
        Assert.True(three.Root.IsEqualNode(four.Root));

        foreach (Func<MutableNode> factory in new Func<MutableNode>[]
        {
            () => impl.CreateElement("foo"),
            () => impl.CreateDocumentFragment(),
            () => MutableDocument.ImplementationCreateDocument("", "").Root,
            () => MutableDocument.CreateHtmlDocument().Root,
        })
        {
            MutableNode a = factory();
            MutableNode b = factory();
            a.AppendChild(a.Document!.CreateComment("data"));
            Assert.False(a.IsEqualNode(b));
            b.AppendChild(b.Document!.CreateComment("data"));
            Assert.True(a.IsEqualNode(b));
        }
    }

    // ---- Node-isSameNode, Node-contains ----

    [Fact]
    public void IsSameNode_and_Contains()
    {
        MutableDocument d = Html();
        MutableNode body = WptNodes.Body(d);
        MutableNode div = body.AppendChild(d.CreateElement("div"));
        MutableNode t = div.AppendChild(d.CreateTextNode("x"));
        Assert.True(div.IsSameNode(div));
        Assert.False(div.IsSameNode(t));
        Assert.False(div.IsSameNode(default));
        Assert.True(div.Contains(div));
        Assert.True(div.Contains(t));
        Assert.False(t.Contains(div));
        Assert.True(d.Root.Contains(t));
        Assert.False(div.Contains(default));
        Assert.False(div.Contains(MutableDocument.CreateEmpty().Root));
        Assert.False(d.CreateElement("p").Contains(t));
    }

    // ---- Node-nodeName, Node-nodeValue, Node-textContent ----

    [Fact]
    public void NodeName_NodeValue_and_TextContent_per_node_type()
    {
        MutableDocument d = Html();
        MutableNode div = d.CreateElement("div");
        Assert.Equal("DIV", div.NodeName);
        Assert.Equal("DIV", div.TagName);
        Assert.Null(div.NodeValue);
        Assert.Equal(1, div.NodeType);
        div.NodeValue = "ignored";
        Assert.Null(div.NodeValue);
        MutableNode svg = d.CreateElementNS(WptNodes.SvgNs, "svg:Rect");
        Assert.Equal("svg:Rect", svg.NodeName);
        Assert.Equal("Rect", svg.LocalName);
        Assert.Equal("svg", svg.Prefix);
        MutableNode xhtml = d.CreateElementNS(WptNodes.XhtmlNs, "h:div");
        Assert.Equal("H:DIV", xhtml.NodeName);
        MutableNode t = d.CreateTextNode("hello");
        Assert.Equal("#text", t.NodeName);
        Assert.Equal("hello", t.NodeValue);
        t.NodeValue = "changed";
        Assert.Equal("changed", t.Data);
        Assert.Equal("#comment", d.CreateComment("c").NodeName);
        Assert.Equal("#document", d.Root.NodeName);
        Assert.Equal(9, d.Root.NodeType);
        Assert.Null(d.Root.NodeValue);
        Assert.Null(d.Root.DomTextContent);
        Assert.Null(d.Doctype.DomTextContent);
        Assert.Equal("html", d.Doctype.NodeName);
        Assert.Equal("#document-fragment", d.CreateDocumentFragment().NodeName);
        Assert.Equal(11, d.CreateDocumentFragment().NodeType);
        Assert.Equal("", d.CreateDocumentFragment().DomTextContent);
        div.AppendChild(d.CreateTextNode("a"));
        div.AppendChild(d.CreateComment("zz"));
        MutableNode inner = div.AppendChild(d.CreateElement("b"));
        inner.AppendChild(d.CreateTextNode("b"));
        div.AppendChild(d.CreateProcessingInstruction("pi", "qq"));
        Assert.Equal("ab", div.TextContent);
        Assert.Equal("ab", div.DomTextContent);
    }

    // ---- Node-compareDocumentPosition ----

    internal sealed class Nodes
    {
        public readonly Dictionary<string, MutableNode> ByName = [];
        public readonly Dictionary<string, MutableAttrNode> Attrs = [];
    }

    // The node set of dom/common.js: the page, a detached tree, a foreign HTML document and an XML document, with text, comments, a processing instruction and CDATA.
    internal static Nodes BuildSet()
    {
        var set = new Nodes();
        MutableDocument document = Html();
        MutableDocument foreignDoc = MutableDocument.CreateHtmlDocument("");
        MutableDocument xmlDoc = MutableDocument.ImplementationCreateDocument(null, null, MutableDocument.CreateEmpty().CreateDocumentType("qorflesnorf", "abcde", "x\"'y"));
        MutableNode testDiv = WptNodes.Body(document).AppendChild(document.CreateElement("div"));
        testDiv.SetAttribute("id", "test");
        var paras = new List<MutableNode>();
        for (int i = 0; i < 5; i++)
        {
            MutableNode p = document.CreateElement("p");
            p.SetAttribute("id", "p" + i);
            p.SetTextContent("text " + i);
            testDiv.AppendChild(p);
            paras.Add(p);
        }

        MutableNode p5 = document.CreateElement("p");
        p5.AppendChild(MutableDocument.CreateEmpty().CreateCDataSection("1234"));
        p5.AppendChild(MutableDocument.CreateEmpty().CreateCDataSection("5678"));
        p5.AppendChild(document.CreateTextNode("9012"));
        testDiv.AppendChild(p5);
        paras.Add(p5);
        MutableNode detachedDiv = document.CreateElement("div");
        MutableNode detachedPara1 = document.CreateElement("p");
        detachedPara1.AppendChild(document.CreateTextNode("Opqrstuv"));
        MutableNode detachedPara2 = document.CreateElement("p");
        detachedPara2.AppendChild(document.CreateTextNode("Wxyzabcd"));
        detachedDiv.AppendChild(detachedPara1);
        detachedDiv.AppendChild(detachedPara2);
        MutableNode foreignPara1 = foreignDoc.CreateElement("p");
        foreignPara1.AppendChild(foreignDoc.CreateTextNode("Efghijkl"));
        MutableNode foreignPara2 = foreignDoc.CreateElement("p");
        foreignPara2.AppendChild(foreignDoc.CreateTextNode("Mnopqrst"));
        MutableNode foreignBody = foreignDoc.DocumentElement.LastChild;
        foreignBody.AppendChild(foreignPara1);
        foreignBody.AppendChild(foreignPara2);
        MutableNode xmlElement = xmlDoc.CreateElementDom("igiveuponcreativenames");
        MutableNode xmlText = xmlDoc.CreateTextNode("do re mi fa so la ti");
        xmlElement.AppendChild(xmlText);
        MutableNode pi = xmlDoc.CreateProcessingInstruction("somePI", "Did you know that \":syn sync fromstart\" is very useful?");
        xmlDoc.Root.AppendChild(xmlElement);
        xmlDoc.Root.AppendChild(pi);
        MutableNode xmlComment = xmlDoc.CreateComment("a comment");
        xmlDoc.Root.AppendChild(xmlComment);
        MutableNode comment = document.CreateComment("comment");
        document.Root.AppendChild(comment);
        MutableNode foreignComment = foreignDoc.CreateComment("a foreign comment");
        foreignDoc.Root.AppendChild(foreignComment);
        MutableNode foreignText = foreignDoc.CreateTextNode("foreign text");
        foreignBody.AppendChild(foreignText);
        MutableNode docfrag = document.CreateDocumentFragment();
        docfrag.AppendChild(document.CreateElement("span"));

        void Add(string name, MutableNode n) => set.ByName[name] = n;
        Add("document", document.Root);
        Add("doctype", document.Doctype);
        Add("documentElement", document.DocumentElement);
        Add("head", document.DocumentElement.FirstChild);
        Add("body", WptNodes.Body(document));
        Add("testDiv", testDiv);
        for (int i = 0; i < paras.Count; i++)
        {
            Add("paras" + i, paras[i]);
            Add("paras" + i + ".firstChild", paras[i].FirstChild);
        }

        Add("paras5.lastChild", p5.LastChild);
        Add("detachedDiv", detachedDiv);
        Add("detachedPara1", detachedPara1);
        Add("detachedPara1.firstChild", detachedPara1.FirstChild);
        Add("detachedPara2", detachedPara2);
        Add("detachedTextNode", document.CreateTextNode("Uvwxyzab"));
        Add("detachedComment", document.CreateComment("Stuvwxyz"));
        Add("comment", comment);
        Add("docfrag", docfrag);
        Add("docfrag.firstChild", docfrag.FirstChild);
        Add("foreignDoc", foreignDoc.Root);
        Add("foreignDoctype", foreignDoc.Doctype);
        Add("foreignPara1", foreignPara1);
        Add("foreignPara1.firstChild", foreignPara1.FirstChild);
        Add("foreignPara2", foreignPara2);
        Add("foreignComment", foreignComment);
        Add("foreignTextNode", foreignText);
        Add("detachedForeignTextNode", foreignDoc.CreateTextNode("Cdefghij"));
        Add("xmlDoc", xmlDoc.Root);
        Add("xmlDoctype", xmlDoc.Doctype);
        Add("xmlElement", xmlElement);
        Add("xmlTextNode", xmlText);
        Add("processingInstruction", pi);
        Add("xmlComment", xmlComment);
        Add("detachedXmlElement", xmlDoc.CreateElementDom("everyone-hates-hyphenated-element-names"));
        Add("detachedXmlTextNode", xmlDoc.CreateTextNode("Klmnopqr"));
        Add("detachedProcessingInstruction", xmlDoc.CreateProcessingInstruction("whippoorwill", "chirp chirp chirp"));
        return set;
    }

    private static MutableNode Furthest(MutableNode n)
    {
        MutableNode root = n;
        while (!root.Parent.IsNull)
        {
            root = root.Parent;
        }

        return root;
    }

    private static MutableNode PreviousNode(MutableNode n)
    {
        if (!n.PreviousSibling.IsNull)
        {
            MutableNode p = n.PreviousSibling;
            while (!p.FirstChild.IsNull)
            {
                p = p.LastChild;
            }

            return p;
        }

        return n.Parent;
    }

    [Fact]
    public void CompareDocumentPosition_over_every_pair_of_the_common_node_set()
    {
        Nodes set = BuildSet();
        const DocumentPosition disconnected = DocumentPosition.Disconnected | DocumentPosition.ImplementationSpecific;
        int pairs = 0;
        foreach ((string rn, MutableNode reference) in set.ByName)
        {
            foreach ((string on, MutableNode other) in set.ByName)
            {
                pairs++;
                string label = rn + ".compareDocumentPosition(" + on + ")";
                DocumentPosition result = reference.CompareDocumentPosition(other);
                if (other == reference)
                {
                    Assert.True(result == 0, label);
                    continue;
                }

                if (Furthest(reference) != Furthest(other))
                {
                    Assert.True(result == (disconnected | DocumentPosition.Preceding) || result == (disconnected | DocumentPosition.Following), label);
                    DocumentPosition back = other.CompareDocumentPosition(reference);
                    Assert.True(result == (disconnected | DocumentPosition.Preceding) ? back == (disconnected | DocumentPosition.Following) : back == (disconnected | DocumentPosition.Preceding), label + " anticommutes");
                    continue;
                }

                MutableNode ancestor = reference.Parent;
                while (!ancestor.IsNull && ancestor != other)
                {
                    ancestor = ancestor.Parent;
                }

                if (ancestor == other)
                {
                    Assert.True(result == (DocumentPosition.Contains | DocumentPosition.Preceding), label);
                    continue;
                }

                ancestor = other.Parent;
                while (!ancestor.IsNull && ancestor != reference)
                {
                    ancestor = ancestor.Parent;
                }

                if (ancestor == reference)
                {
                    Assert.True(result == (DocumentPosition.ContainedBy | DocumentPosition.Following), label);
                    continue;
                }

                MutableNode prev = PreviousNode(reference);
                while (!prev.IsNull && prev != other)
                {
                    prev = PreviousNode(prev);
                }

                Assert.True(result == (prev == other ? DocumentPosition.Preceding : DocumentPosition.Following), label);
            }
        }

        Assert.True(pairs > 1000, "pairs: " + pairs);
    }

    [Fact]
    public void CompareDocumentPosition_with_attributes()
    {
        MutableDocument d = Html();
        MutableNode el = WptNodes.Body(d).AppendChild(d.CreateElement("div"));
        el.SetAttribute("a", "1");
        el.SetAttribute("b", "2");
        MutableAttrNode a = el.GetAttributeNode("a");
        MutableAttrNode b = el.GetAttributeNode("b");
        const DocumentPosition impl = DocumentPosition.ImplementationSpecific;
        Assert.Equal(DocumentPosition.None, a.CompareDocumentPosition(a));
        Assert.Equal(impl | DocumentPosition.Following, a.CompareDocumentPosition(b));
        Assert.Equal(impl | DocumentPosition.Preceding, b.CompareDocumentPosition(a));
        // An attribute is contained by its element and follows it.
        Assert.Equal(DocumentPosition.Contains | DocumentPosition.Preceding, a.CompareDocumentPosition(el));
        Assert.Equal(DocumentPosition.ContainedBy | DocumentPosition.Following, el.CompareDocumentPosition(a));
        // A detached attribute is disconnected from everything.
        MutableAttrNode loose = d.CreateAttribute("z");
        DocumentPosition r = loose.CompareDocumentPosition(el);
        Assert.True((r & DocumentPosition.Disconnected) != 0);
        Assert.True((el.CompareDocumentPosition(loose) & DocumentPosition.Disconnected) != 0);
    }

    // ---- Node-normalize ----

    [Fact]
    public void Normalize_merges_and_removes_text_nodes()
    {
        MutableDocument d = Html();
        MutableNode df = d.CreateDocumentFragment();
        MutableNode t1 = df.AppendChild(d.CreateTextNode("1"));
        MutableNode t2 = df.AppendChild(d.CreateTextNode("2"));
        Assert.Equal(2, df.Children.Count());
        Assert.Equal("12", df.TextContent);
        MutableNode el = df.AppendChild(d.CreateElement("x"));
        MutableNode t3 = el.AppendChild(d.CreateTextNode("3"));
        MutableNode t4 = el.AppendChild(d.CreateTextNode("4"));
        d.Root.Normalize();
        Assert.Equal(2, el.Children.Count());
        Assert.Equal("34", el.TextContent);
        Assert.Equal(3, df.Children.Count());
        Assert.Equal("1", t1.Data);
        df.Normalize();
        Assert.Equal(2, df.Children.Count());
        Assert.Equal(t1, df.FirstChild);
        Assert.Equal("12", t1.Data);
        Assert.Equal("2", t2.Data);
        Assert.Equal(t3, el.FirstChild);
        Assert.Equal("34", t3.Data);
        Assert.Equal("4", t4.Data);
    }

    [Fact]
    public void Normalize_removes_empty_text_nodes_whatever_surrounds_them()
    {
        MutableDocument d = Html();
        MutableNode div = d.CreateElement("div");
        MutableNode t1 = div.AppendChild(d.CreateTextNode(""));
        MutableNode t2 = div.AppendChild(d.CreateTextNode("a"));
        MutableNode t3 = div.AppendChild(d.CreateTextNode(""));
        Assert.Equal([t1, t2, t3], div.Children.ToArray());
        div.Normalize();
        Assert.Equal([t2], div.Children.ToArray());
        MutableNode div2 = d.CreateElement("div");
        div2.AppendChild(d.CreateTextNode(""));
        div2.AppendChild(d.CreateTextNode(""));
        div2.Normalize();
        Assert.Empty(div2.Children);
    }

    [Fact]
    public void Normalize_leaves_cdata_processing_instructions_and_comments_alone()
    {
        MutableDocument doc = MutableDocument.CreateEmpty();
        MutableNode div = doc.CreateElementDom("div");
        doc.Root.AppendChild(div);
        MutableNode[] kids =
        [
            div.AppendChild(doc.CreateTextNode("a")),
            div.AppendChild(doc.CreateProcessingInstruction("pi", "")),
            div.AppendChild(doc.CreateTextNode("b")),
            div.AppendChild(doc.CreateCDataSection("")),
            div.AppendChild(doc.CreateTextNode("c")),
            div.AppendChild(doc.CreateComment("")),
            div.AppendChild(doc.CreateTextNode("d")),
            div.AppendChild(doc.CreateElementDom("el")),
            div.AppendChild(doc.CreateTextNode("e")),
        ];
        Assert.Equal(kids, div.Children.ToArray());
        div.Normalize();
        Assert.Equal(kids, div.Children.ToArray());
        // A CDATA section between two text nodes keeps them apart, and a CDATA section after text is not merged into it.
        MutableNode p = doc.CreateElementDom("p");
        MutableNode a = p.AppendChild(doc.CreateTextNode("x"));
        MutableNode c = p.AppendChild(doc.CreateCDataSection("y"));
        MutableNode b = p.AppendChild(doc.CreateTextNode("z"));
        MutableNode b2 = p.AppendChild(doc.CreateTextNode("w"));
        p.Normalize();
        Assert.Equal([a, c, b], p.Children.ToArray());
        Assert.Equal("zw", b.Data);
        Assert.Equal("y", c.Data);
    }

    // ---- CSS Shadow Parts: part-name-idl ----

    [Fact]
    public void Part_is_a_DOMTokenList_over_the_part_attribute()
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><span id=s_no_part></span><span id=s_part part=part1></span><span id=s_2_parts part=\"part1 part2\"></span>");
        MutableNode body = WptNodes.Body(d);
        MutableNode none = body.FirstChild;
        MutableNode one = none.NextSibling;
        MutableNode two = one.NextSibling;

        MutableTokenList parts = none.Part;
        Assert.Equal(0, parts.Count);
        Assert.Equal("", parts.Value);

        MutableTokenList parts2 = two.Part;
        Assert.Equal(2, parts2.Count);
        Assert.Equal("part1", parts2.Item(0));
        Assert.Equal("part2", parts2.Item(1));
        Assert.Null(parts2.Item(2));
        Assert.Equal("part1 part2", parts2.Value);

        // The list created by access is persisted: adding a name writes the attribute.
        Assert.False(none.HasAttribute("part"));
        parts.Add("part1");
        Assert.Equal(1, parts.Count);
        Assert.Equal("part1", parts.Value);
        Assert.Equal("part1", none.GetAttribute("part"));

        MutableTokenList p1 = one.Part;
        p1.Add("part2");
        Assert.Equal(2, p1.Count);
        Assert.Equal("part1 part2", p1.Value);
        Assert.Equal(p1.Value, one.GetAttribute("part"));
        p1.Remove("part1");
        Assert.Equal(1, p1.Count);
        Assert.Equal("part2", p1.Value);
        Assert.Equal(p1.Value, one.GetAttribute("part"));
    }

    [Fact]
    public void A_token_list_follows_the_DOMTokenList_rules()
    {
        MutableDocument d = Html();
        MutableNode el = d.CreateElement("div");
        MutableTokenList list = el.Part;
        // Removing from an absent attribute with an empty set does not create it (the update steps return early).
        list.Remove("a");
        Assert.False(el.HasAttribute("part"));
        list.Add();
        Assert.False(el.HasAttribute("part"));
        WptNodes.Throws(DomExceptionKind.SyntaxError, () => list.Add(""));
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => list.Add("a b"));
        WptNodes.Throws(DomExceptionKind.SyntaxError, () => list.Toggle(""));
        // Nothing was added by the call that threw halfway.
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => list.Add("ok", "bad token"));
        Assert.False(el.HasAttribute("part"));

        list.Add("a", "b", "a", "c");
        Assert.Equal("a b c", el.GetAttribute("part"));
        Assert.True(list.Contains("b"));
        Assert.False(list.Contains("B"));
        Assert.False(list.Toggle("b"));
        Assert.True(list.Toggle("b"));
        Assert.True(list.Toggle("b", true));
        Assert.False(list.Toggle("x", false));
        Assert.Equal("a c b", el.GetAttribute("part"));
        Assert.False(list.Replace("zzz", "q"));
        Assert.True(list.Replace("a", "b"));
        Assert.Equal("b c", el.GetAttribute("part"));
        Assert.True(list.Replace("c", "d"));
        Assert.Equal("b d", el.GetAttribute("part"));
        list.Value = "  p   q  p ";
        Assert.Equal(2, list.Count);
        Assert.Equal("  p   q  p ", el.GetAttribute("part"));
        list.Remove("p");
        Assert.Equal("q", el.GetAttribute("part"));
        WptNodes.Throws(DomExceptionKind.TypeError, () => list.Supports("x"));

        // classList is the same thing over class, and the older helpers agree with it.
        el.ClassList.Add("x", "y");
        Assert.True(el.HasClass("y"));
        el.RemoveClass("x");
        Assert.Equal("y", el.GetAttribute("class"));
    }
}
