using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The WPT pages <c>Node-nodeName</c>, <c>Node-nodeValue</c>, <c>Node-textContent</c>, <c>Node-isSameNode</c> and <c>Node-contains</c>
/// (vendored in <c>testdata/wpt/dom-nodes</c>), translated. <c>Node-contains</c> runs over the node set of <c>dom/common.js</c>.
/// </summary>
public class WptDomNodePropertyTests
{
    // ---- Node-nodeName ----

    [Fact]
    public void NodeName_per_node_type()
    {
        MutableDocument d = WptNodes.Html();
        Assert.Equal("I", d.CreateElementNS(WptNodes.XhtmlNs, "I").NodeName);
        Assert.Equal("I", d.CreateElementNS(WptNodes.XhtmlNs, "i").NodeName);
        Assert.Equal("svg", d.CreateElementNS(WptNodes.SvgNs, "svg").NodeName);
        Assert.Equal("SVG", d.CreateElementNS(WptNodes.SvgNs, "SVG").NodeName);
        Assert.Equal("X:B", d.CreateElementNS(WptNodes.XhtmlNs, "x:b").NodeName);
        Assert.Equal("#text", d.CreateTextNode("foo").NodeName);
        Assert.Equal("#comment", d.CreateComment("foo").NodeName);
        Assert.Equal("#document", d.Root.NodeName);
        Assert.Equal("html", d.Doctype.NodeName);
        Assert.Equal("#document-fragment", d.CreateDocumentFragment().NodeName);
    }

    // ---- Node-nodeValue ----

    [Fact]
    public void NodeValue_of_character_data_and_other_nodes()
    {
        MutableDocument d = WptNodes.Html();
        foreach (MutableNode n in new[] { d.CreateTextNode("A span!"), d.CreateComment("A span!"), d.CreateProcessingInstruction("pi", "A span!") })
        {
            Assert.Equal("A span!", n.NodeValue);
            Assert.Equal("A span!", n.Data);
            n.NodeValue = "test again";
            Assert.Equal("test again", n.NodeValue);
            Assert.Equal("test again", n.Data);
            n.NodeValue = null;
            Assert.Equal("", n.NodeValue);
            Assert.Equal("", n.Data);
        }

        foreach (MutableNode n in new[] { d.CreateElement("a"), d.Root, d.CreateDocumentFragment(), d.Doctype })
        {
            Assert.Null(n.NodeValue);
            n.NodeValue = "foo";
            Assert.Null(n.NodeValue);
        }
    }

    // ---- Node-textContent ----

    private static MutableNode Children(MutableNode parent)
    {
        parent.AppendChild(parent.Document!.CreateComment(" abc "));
        parent.AppendChild(parent.Document!.CreateTextNode("\tDEF\t"));
        parent.AppendChild(parent.Document!.CreateProcessingInstruction("x", " ghi "));
        return parent;
    }

    [Fact]
    public void TextContent_get()
    {
        MutableDocument d = WptNodes.Html();
        Assert.Equal("", d.CreateElement("div").TextContent);
        Assert.Equal("", d.CreateDocumentFragment().TextContent);
        Assert.Equal("\tDEF\t", Children(d.CreateElement("div")).TextContent);
        MutableNode el = d.CreateElement("div");
        Children(el.AppendChild(d.CreateElement("div")));
        Assert.Equal("\tDEF\t", el.TextContent);
        Assert.Equal("\tDEF\t", Children(d.CreateDocumentFragment()).TextContent);
        MutableNode df = d.CreateDocumentFragment();
        Children(df.AppendChild(d.CreateElement("div")));
        Assert.Equal("\tDEF\t", df.TextContent);
        Assert.Equal("", d.CreateTextNode("").TextContent);
        Assert.Equal("", d.CreateProcessingInstruction("x", "").TextContent);
        Assert.Equal("", d.CreateComment("").TextContent);
        Assert.Equal("abc", d.CreateTextNode("abc").TextContent);
        Assert.Equal("abc", d.CreateProcessingInstruction("x", "abc").TextContent);
        Assert.Equal("abc", d.CreateComment("abc").TextContent);
        foreach (MutableDocument doc in new[] { d, MutableDocument.ImplementationCreateDocument("", "test"), MutableDocument.CreateHtmlDocument("title") })
        {
            Assert.Null(doc.Root.DomTextContent);
        }

        Assert.Null(d.Doctype.DomTextContent);
        Assert.Null(d.CreateDocumentType("x", "", "").DomTextContent);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("42", "42")]
    [InlineData("abc", "abc")]
    [InlineData("<b>xyz</b>", "<b>xyz</b>")]
    [InlineData("d\0e", "d\0e")]
    public void TextContent_set(string? argument, string? expectation)
    {
        MutableDocument d = WptNodes.Html();
        void Check(MutableNode n)
        {
            if (expectation is null)
            {
                Assert.Equal("", n.TextContent);
                Assert.True(n.FirstChild.IsNull);
            }
            else
            {
                Assert.Equal(expectation, n.TextContent);
                Assert.Single(n.Children);
                Assert.Equal(NodeKind.Text, n.FirstChild.Kind);
                Assert.Equal(expectation, n.FirstChild.Data);
            }
        }

        foreach (bool fragment in new[] { false, true })
        {
            MutableNode Make() => fragment ? d.CreateDocumentFragment() : d.CreateElement("div");
            MutableNode a = Make();
            a.SetTextContent(argument ?? string.Empty);
            Check(a);
            MutableNode b = Make();
            MutableNode text = b.AppendChild(d.CreateTextNode(""));
            b.SetTextContent(argument ?? string.Empty);
            Check(b);
            Assert.True(text.Parent.IsNull);
            MutableNode c = Children(Make());
            c.SetTextContent(argument ?? string.Empty);
            Check(c);
            MutableNode e = Make();
            MutableNode child = e.AppendChild(d.CreateElement("div"));
            Children(child);
            e.SetTextContent(argument ?? string.Empty);
            Check(e);
            Assert.Equal(3, child.Children.Count());
        }

        // Character data takes the string as its data.
        foreach (MutableNode n in new[] { d.CreateTextNode("x"), d.CreateComment("x"), d.CreateProcessingInstruction("t", "x") })
        {
            n.SetTextContent(argument ?? string.Empty);
            Assert.Equal(argument ?? string.Empty, n.Data);
        }
    }

    // ---- Node-isSameNode, Node-contains ----

    [Fact]
    public void IsSameNode_compares_on_reference()
    {
        MutableDocument d = WptNodes.Html();
        Func<MutableNode>[] factories =
        [
            () => d.CreateDocumentType("qualifiedName", "publicId", "systemId"),
            () => d.CreateElementNS("namespace", "prefix:localName"),
            () =>
            {
                MutableNode e = d.CreateElement("element");
                e.SetAttributeNS("namespace", "prefix:localName", "value");
                return e;
            },
            () => d.CreateProcessingInstruction("target", "data"),
            () => d.CreateTextNode("data"),
            () => d.CreateComment("data"),
            () => d.CreateDocumentFragment(),
            () => MutableDocument.ImplementationCreateDocument("", "").Root,
        ];
        foreach (Func<MutableNode> f in factories)
        {
            MutableNode a = f();
            MutableNode b = f();
            Assert.True(a.IsSameNode(a));
            Assert.False(a.IsSameNode(b));
            Assert.False(a.IsSameNode(default));
        }

        MutableAttrNode attr1 = d.CreateAttribute("href");
        MutableAttrNode attr2 = d.CreateAttribute("href");
        Assert.True(attr1.Equals(attr1));
        Assert.False(attr1.Equals(attr2));
        Assert.True(attr1 != attr2);
        Assert.False(attr1.IsNull);
    }

    [Fact]
    public void Contains_over_the_common_node_set()
    {
        var set = WptDomNodeTypeTests.BuildSet();
        foreach ((string rn, MutableNode reference) in set.ByName)
        {
            Assert.False(reference.Contains(default), rn + ".contains(null)");
            foreach ((string on, MutableNode other) in set.ByName)
            {
                MutableNode ancestor = other;
                while (!ancestor.IsNull && ancestor != reference)
                {
                    ancestor = ancestor.Parent;
                }

                Assert.True((ancestor == reference) == reference.Contains(other), rn + ".contains(" + on + ")");
            }
        }
    }
}
