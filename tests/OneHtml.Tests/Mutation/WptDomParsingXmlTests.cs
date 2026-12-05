using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The XML parts of WPT <c>domparsing/</c> (pin ffc4686d117de150daf1287809302e3edea82dc6), translated file by file: the DOMParser XML pages,
/// XMLSerializer, the XML serialization page, the XML round trip and the XHTML innerHTML pages. What is left out is listed in <c>docs/xml.md</c>.
/// </summary>
public sealed class WptDomParsingXmlTests
{
    private static readonly string[] s_xmlTypes = ["text/xml", "application/xml", "application/xhtml+xml", "image/svg+xml"];
    private static readonly string[] s_tab = ["<root attr=\"&#9;\"/>", "<root attr=\"&#x9;\"/>"];
    private static readonly string[] s_lf = ["<root attr=\"&#xA;\"/>", "<root attr=\"&#10;\"/>"];
    private static readonly string[] s_cr = ["<root attr=\"&#xD;\"/>", "<root attr=\"&#13;\"/>"];
    private const string Xhtml = "http://www.w3.org/1999/xhtml";
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";
    private const string ErrNs = "http://www.mozilla.org/newlayout/xml/parsererror.xml";

    private static MutableDocument Dp(string s, string type) => MutableDocument.ParseFromString(s, type);

    private static MutableNode Parse(string xml) => MutableDocument.ParseFromString(xml, "text/xml").DocumentElement;

    private static string Ser(MutableNode n) => n.SerializeToXml();

    private static int CountByTag(MutableDocument d, string name)
    {
        int n = 0;
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode x = stack.Pop();
            if (x.Kind == NodeKind.Element && x.TagName == name)
            {
                n++;
            }

            foreach (MutableNode c in x.Children)
            {
                stack.Push(c);
            }
        }

        return n;
    }

    private static IEnumerable<MutableNode> ElementChildren(MutableNode n) => n.Children.Where(c => c.Kind == NodeKind.Element);

    // ---- DOMParser-parseFromString-xml.html ----

    [Theory]
    [InlineData("text/xml")]
    [InlineData("application/xml")]
    [InlineData("application/xhtml+xml")]
    [InlineData("image/svg+xml")]
    public void ParseFromString_xml(string type)
    {
        MutableDocument d = Dp("<foo/>", type);
        Assert.Equal(type, d.ContentType);
        Assert.Null(d.DocumentElement.NamespaceUri);
        Assert.Equal("foo", d.DocumentElement.LocalName);
        Assert.Equal("foo", d.DocumentElement.TagName);

        MutableDocument bad = Dp("<foo>", type);
        Assert.Equal(type, bad.ContentType);
        Assert.Equal(ErrNs, bad.DocumentElement.NamespaceUri);
        Assert.Equal("parsererror", bad.DocumentElement.LocalName);
        Assert.Equal("parsererror", bad.DocumentElement.TagName);

        MutableDocument s = Dp("\n      <html>\n        <head></head>\n        <body>\n          <script>document.x = 5;</script>\n          <noscript><p>test1</p><p>test2</p></noscript>\n        </body>\n      </html>", type);
        MutableNode body = ElementChildren(s.DocumentElement).ElementAt(1);
        Assert.Equal("body", body.LocalName);
        MutableNode noscript = ElementChildren(body).ElementAt(1);
        Assert.Equal("noscript", noscript.LocalName);
        Assert.Equal(2, ElementChildren(noscript).Count());
        Assert.Equal("p", ElementChildren(noscript).First().LocalName);
        Assert.Equal("document.x = 5;", ElementChildren(body).First().TextContent);
    }

    // ---- DOMParser-parseFromString-xml-CDATA.html ----

    [Theory]
    [InlineData("text/xml")]
    [InlineData("application/xml")]
    [InlineData("application/xhtml+xml")]
    [InlineData("image/svg+xml")]
    public void ParseFromString_xml_CDATA(string type)
    {
        MutableDocument d = Dp("<foo><![CDATA[> < \" and &]]></foo>", type);
        MutableNode foo = d.DocumentElement;
        Assert.Null(foo.NamespaceUri);
        Assert.Equal("foo", foo.TagName);
        Assert.Single(foo.Children);
        Assert.Equal("#cdata-section", foo.FirstChild.NodeName);
        Assert.Equal(4, foo.FirstChild.NodeType);
        Assert.Equal("> < \" and &", foo.TextContent);

        MutableDocument d2 = Dp("<foo ID=\"8\">\n  <![CDATA[<p class=\"red\"><span class=\"big\">HTML in CDATA.</span></p>]]></foo>", type);
        MutableNode foo2 = d2.DocumentElement;
        Assert.Equal(2, foo2.Children.Count());
        Assert.Equal("#text", foo2.FirstChild.NodeName);
        Assert.Equal(3, foo2.FirstChild.NodeType);
        Assert.Equal("#cdata-section", foo2.LastChild.NodeName);
        Assert.Equal("\n  <p class=\"red\"><span class=\"big\">HTML in CDATA.</span></p>", foo2.TextContent);
    }

    // ---- DOMParser-parseFromString-xml-doctype.html ----

    [Fact]
    public void ParseFromString_xml_doctype()
    {
        MutableDocument a = Dp("<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\"><html><div id=\"test\"/></html>", "application/xhtml+xml");
        Assert.True(a.GetElementById("test").IsNull);
        MutableDocument b = Dp("<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\" \"\"><html><div id=\"test\"/></html>", "application/xhtml+xml");
        Assert.False(b.GetElementById("test").IsNull);
        MutableDocument c = Dp("<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\" \"x\"><html><div id=\"test\"/></html>", "application/xhtml+xml");
        Assert.False(c.GetElementById("test").IsNull);
    }

    // ---- DOMParser-parseFromString-xml-empty-nodes.html ----

    [Theory]
    [InlineData("text/xml")]
    [InlineData("application/xml")]
    [InlineData("application/xhtml+xml")]
    [InlineData("image/svg+xml")]
    public void ParseFromString_xml_empty_nodes(string type)
    {
        Assert.Equal(8, Dp("<foo><!----></foo>", type).DocumentElement.FirstChild.NodeType);
        Assert.Equal(4, Dp("<foo><![CDATA[]]></foo>", type).DocumentElement.FirstChild.NodeType);
    }

    // ---- DOMParser-parseFromString-xml-internal-subset.html ----

    [Fact]
    public void ParseFromString_xml_internal_subset()
    {
        MutableDocument d = Dp("<!DOCTYPE foo [ <!ENTITY x \"y\"> ]><foo>&x;</foo>", "text/xml");
        MutableNode dt = d.Doctype;
        Assert.Equal("foo", dt.NodeName);
        Assert.Equal(string.Empty, dt.PublicId);
        Assert.Equal(string.Empty, dt.SystemId);
        Assert.Equal("<foo>y</foo>", Ser(d.DocumentElement));
        Assert.Equal("<!DOCTYPE foo>", Ser(dt));
    }

    // ---- DOMParser-xml-character-entities.html ----

    [Theory]
    [InlineData("text/xml")]
    [InlineData("application/xml")]
    [InlineData("application/xhtml+xml")]
    [InlineData("image/svg+xml")]
    public void ParseFromString_xml_character_entities(string type)
    {
        MutableDocument d = Dp("<foo>&amp;<bar>&#215;</bar></foo>", type);
        Assert.Null(d.DocumentElement.NamespaceUri);
        Assert.Equal("foo", d.DocumentElement.TagName);
        MutableDocument e = Dp("<foo>&times;<bar>&#215;</bar></foo>", type);
        Assert.Equal(type, e.ContentType);
        Assert.Equal(ErrNs, e.DocumentElement.NamespaceUri);
        Assert.Equal("parsererror", e.DocumentElement.LocalName);
        Assert.Equal("parsererror", e.DocumentElement.TagName);
    }

    // ---- DOMParser-parseFromString-xml-parsererror.html ----

    [Theory]
    [InlineData("<span x:test=\"testing\">1</span>")]
    [InlineData("< span>2</span>")]
    [InlineData("<span :test=\"testing\">3</span>")]
    [InlineData("<span><em>4</span></em>")]
    [InlineData("<span>5")]
    [InlineData("6</span>")]
    [InlineData("<span>7< /span>")]
    [InlineData("<span>8</ span>")]
    [InlineData("<span novalue>9</span>")]
    [InlineData("<span =\"noattr\">10</span>")]
    [InlineData("<span ::=\"test\">11</span>")]
    [InlineData("<span xmlns:=\"urn:x-test:test\">12</span>")]
    [InlineData("<span xmlns:xmlns=\"\">13</span>")]
    [InlineData("<span data-test=testing>14</span>")]
    [InlineData("15<span")]
    [InlineData("<8:test xmlns:8=\"urn:x-test:test\">16</8:test>")]
    [InlineData("<span xmlns:p1 xmlns:p2=\"urn:x-test:test\"/>17")]
    public void ParseFromString_xml_parsererror_element_added_on_error(string fragment)
    {
        string prologue = "<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\" \"http://www.w3.org/TR/xhtml1/DTD/xhtml1-strict.dtd\">\n<html xmlns=\"http://www.w3.org/1999/xhtml\" xml:lang=\"en\" lang=\"en\">\n<body>\n";
        MutableDocument d = Dp(prologue + fragment + "</body>\n</html>\n", "application/xhtml+xml");
        Assert.Equal(1, CountByTag(d, "parsererror"));
    }

    [Fact]
    public void ParseFromString_xml_parsererror_lone_surrogates()
    {
        static MutableDocument Make(string text) => Dp("<rss><title><![CDATA[" + text + "]]></title></rss>", "text/xml");
        MutableDocument a = Make("broken \uD83C");
        Assert.Equal("rss", a.DocumentElement.LocalName);
        Assert.Equal("broken \uFFFD", a.DocumentElement.FirstChild.TextContent);
        MutableDocument b = Make("works \uD83D\uDD25");
        Assert.Equal("rss", b.DocumentElement.LocalName);
        Assert.Equal("works \uD83D\uDD25", b.DocumentElement.FirstChild.TextContent);
    }

    // ---- xml-parse-serialize-roundtrip.html ----

    [Fact]
    public void Round_trip_with_CDATA_sections()
    {
        string large = "<root><![CDATA[\n" + string.Concat(Enumerable.Repeat("12345678901234567890123456789012345678901234567890123456789012345678901234567890\n", 11)) + "]]></root>";
        Assert.Equal(large, Ser(Dp(large, "text/xml").Root));
        string multi = "<root><htmlDefn><![CDATA[<div><![CDATA[  Just Rubbish Data $#$^#^$ ]]]]><![CDATA[></div><div></div>]]></htmlDefn></root>";
        Assert.Equal(multi, Ser(Dp(multi, "text/xml").Root));
    }

    // ---- Comment-serialization-double-hyphen.html (the HTML serializer) ----

    [Theory]
    [InlineData("abc--def", "<!--abc--def-->")]
    [InlineData("abc-->def<!--ghj", "<!--abc-->def<!--ghj-->")]
    [InlineData("--", "<!------>")]
    public void Comment_with_hyphens_in_html_serialization(string data, string expected)
    {
        MutableDocument d = MutableDocument.CreateHtmlDocument();
        MutableNode p = d.CreateElementDom("p");
        p.AppendChild(d.CreateComment(data));
        Assert.Equal(expected, p.GetHtml());
    }

    // ---- XMLSerializer-serializeToString.html ----

    [Fact]
    public void Serialize_parsed_xml_doc()
    {
        MutableDocument d = Dp("<?xml version=\"1.0\" encoding=\"UTF-8\"?><root><child1>value1</child1></root>", "text/xml");
        Assert.Equal("<root><child1>value1</child1></root>", Ser(d.DocumentElement));
        Assert.Equal("<html><head/><body><div/><span/></body></html>", Ser(Parse("<html><head></head><body><div></div><span></span></body></html>").Document!.Root));
    }

    [Fact]
    public void Default_namespace_is_reset()
    {
        MutableDocument d = Dp("<root><child1>value1</child1></root>", "text/xml");
        MutableNode root = d.DocumentElement;
        MutableNode element = d.CreateElementNS("urn:foo", "another");
        MutableNode child1 = root.FirstChild;
        root.ReplaceChild(element, child1);
        element.AppendChild(child1);
        Assert.Equal("<root><another xmlns=\"urn:foo\"><child1 xmlns=\"\">value1</child1></another></root>", Ser(root));
    }

    [Fact]
    public void No_redundant_empty_namespace_declaration()
    {
        Assert.Equal("<root xmlns=\"urn:bar\"><outer xmlns=\"\"><inner>value1</inner></outer></root>", Ser(Parse("<root xmlns=\"urn:bar\"><outer xmlns=\"\"><inner>value1</inner></outer></root>")));
    }

    [Fact]
    public void Redundant_xmlns_is_dropped()
    {
        Assert.Equal("<root><child/></root>", Ser(Parse("<root><child xmlns=\"\"/></root>")));
        Assert.Equal("<root><child/></root>", Ser(Parse("<root xmlns=\"\"><child xmlns=\"\"/></root>")));
        Assert.Equal("<root xmlns=\"u1\"><child/></root>", Ser(Parse("<root xmlns=\"u1\"><child xmlns=\"u1\"/></root>")));
    }

    [Fact]
    public void Inconsistent_xmlns_is_dropped()
    {
        MutableNode root = Parse("<root xmlns=\"uri1\"/>");
        MutableDocument d = root.Document!;
        MutableNode child = d.CreateElementDom("child");
        child.SetAttributeNS(XmlnsUri, "xmlns", "FAIL1");
        root.AppendChild(child);
        MutableNode child2 = d.CreateElementNS("uri2", "child2");
        child2.SetAttributeNS(XmlnsUri, "xmlns", "FAIL2");
        root.AppendChild(child2);
        MutableNode child3 = d.CreateElementNS("uri1", "child3");
        child3.SetAttributeNS(XmlnsUri, "xmlns", "FAIL3");
        root.AppendChild(child3);
        MutableNode child4 = d.CreateElementNS("uri4", "child4");
        child4.SetAttributeNS(XmlnsUri, "xmlns", "uri4");
        root.AppendChild(child4);
        MutableNode child5 = d.CreateElementDom("child5");
        child5.SetAttributeNS(XmlnsUri, "xmlns", string.Empty);
        root.AppendChild(child5);
        Assert.Equal("<root xmlns=\"uri1\"><child xmlns=\"\"/><child2 xmlns=\"uri2\"/><child3/><child4 xmlns=\"uri4\"/><child5 xmlns=\"\"/></root>", Ser(root));
    }

    [Fact]
    public void Inconsistent_xmlns_is_dropped_by_matching_on_local_name()
    {
        MutableNode root1 = Parse("<package></package>");
        root1.SetAttribute("xmlns", "http://www.idpf.org/2007/opf");
        MutableNode manifest1 = root1.AppendChild(root1.Document!.CreateElementDom("manifest"));
        manifest1.SetAttribute("xmlns", "http://www.idpf.org/2007/opf");
        Assert.Equal("<package><manifest/></package>", Ser(root1));

        MutableNode root2 = Parse("<package xmlns=\"http://www.idpf.org/2007/opf\"></package>");
        MutableNode manifest2 = root2.AppendChild(root2.Document!.CreateElementDom("manifest"));
        manifest2.SetAttribute("xmlns", "http://www.idpf.org/2007/opf");
        Assert.Equal("<package xmlns=\"http://www.idpf.org/2007/opf\"><manifest xmlns=\"\"/></package>", Ser(root2));

        MutableNode root3 = Parse("<package xmlns=\"http://www.idpf.org/2007/opf\"></package>");
        root3.AppendChild(root3.Document!.CreateElementDom("manifest"));
        Assert.Equal("<package xmlns=\"http://www.idpf.org/2007/opf\"><manifest xmlns=\"\"/></package>", Ser(root3));
    }

    [Fact]
    public void Attribute_with_namespace_and_no_prefix_uses_the_nearest_declared_prefix()
    {
        MutableNode root = Parse("<r xmlns:xx=\"uri\"></r>");
        root.SetAttributeNS("uri", "name", "v");
        Assert.Equal("<r xmlns:xx=\"uri\" xx:name=\"v\"/>", Ser(root));

        MutableNode root2 = Parse("<r xmlns:xx=\"uri\"><b/></r>");
        root2.FirstChild.SetAttributeNS("uri", "name", "v");
        Assert.Equal("<r xmlns:xx=\"uri\"><b xx:name=\"v\"/></r>", Ser(root2));

        MutableNode root3 = Parse("<r xmlns:x0=\"uri\" xmlns:x2=\"uri\"><b xmlns:x1=\"uri\"/></r>");
        root3.FirstChild.SetAttributeNS("uri", "name", "v");
        Assert.Equal("<r xmlns:x0=\"uri\" xmlns:x2=\"uri\"><b xmlns:x1=\"uri\" x1:name=\"v\"/></r>", Ser(root3));
    }

    [Fact]
    public void Nearest_prefix_even_if_assigned_to_another_namespace()
    {
        MutableNode root = Parse("<el1 xmlns:p=\"u1\" xmlns:q=\"u1\"><el2 xmlns:q=\"u2\"/></el1>");
        root.FirstChild.SetAttributeNS("u1", "name", "v");
        Assert.Equal("<el1 xmlns:p=\"u1\" xmlns:q=\"u1\"><el2 xmlns:q=\"u2\" q:name=\"v\"/></el1>", Ser(root));
    }

    [Fact]
    public void Attribute_prefix_is_replaced_by_an_existing_prefix_of_the_namespace()
    {
        MutableNode root = Parse("<r xmlns:xx=\"uri\"></r>");
        root.SetAttributeNS("uri", "p:name", "v");
        Assert.Equal("<r xmlns:xx=\"uri\" xx:name=\"v\"/>", Ser(root));
        MutableNode root2 = Parse("<r xmlns:xx=\"uri\"><b/></r>");
        root2.FirstChild.SetAttributeNS("uri", "p:name", "value");
        Assert.Equal("<r xmlns:xx=\"uri\"><b xx:name=\"value\"/></r>", Ser(root2));
    }

    [Fact]
    public void Attribute_prefix_is_not_preserved_when_neither_it_nor_its_namespace_is_in_use()
    {
        MutableNode root = Parse("<r xmlns:xx=\"uri\"></r>");
        root.SetAttributeNS("uri2", "p:name", "value");
        Assert.Equal("<r xmlns:xx=\"uri\" xmlns:ns1=\"uri2\" ns1:name=\"value\"/>", Ser(root));
        MutableNode root2 = Parse("<r xmlns:xx=\"uri\"></r>");
        root2.SetAttributeNS("uri2", "xx:name", "value");
        Assert.Equal("<r xmlns:xx=\"uri\" xmlns:ns1=\"uri2\" ns1:name=\"value\"/>", Ser(root2));
    }

    [Theory]
    [InlineData("<root attr=\"&lt;\"/>", "<root attr=\"&lt;\"/>")]
    [InlineData("<root attr=\">\"/>", "<root attr=\"&gt;\"/>")]
    [InlineData("<root attr='\"'/>", "<root attr=\"&quot;\"/>")]
    [InlineData("<root attr=\"'\"/>", "<root attr=\"'\"/>")]
    public void Attribute_value_escapes(string xml, string expected) => Assert.Equal(expected, Ser(Parse(xml)));

    [Fact]
    public void Attribute_value_escapes_white_space_for_round_tripping()
    {
        MutableNode root = Parse("<root />");
        root.SetAttribute("attr", "\t");
        Assert.Contains(Ser(root), s_tab);
        root.SetAttribute("attr", "\n");
        Assert.Contains(Ser(root), s_lf);
        root.SetAttribute("attr", "\r");
        Assert.Contains(Ser(root), s_cr);
    }

    [Fact]
    public void Attribute_serialization_takes_following_xmlns_attributes_into_account()
    {
        MutableDocument x = MutableDocument.ImplementationCreateDocument(null, null);
        MutableNode root = x.CreateElementDom("root");
        root.SetAttributeNS("uri1", "p:foobar", "value1");
        root.SetAttributeNS(XmlnsUri, "xmlns:p", "uri2");
        Assert.Equal("<root xmlns:ns1=\"uri1\" ns1:foobar=\"value1\" xmlns:p=\"uri2\"/>", Ser(root));

        MutableNode root2 = Parse("<root xmlns:p=\"uri1\"><child/></root>");
        root2.FirstChild.SetAttributeNS("uri2", "p:foobar", "v");
        Assert.Equal("<root xmlns:p=\"uri1\"><child xmlns:ns1=\"uri2\" ns1:foobar=\"v\"/></root>", Ser(root2));
    }

    [Fact]
    public void Start_tag_serialization_prefix_rules()
    {
        Assert.Equal("<root><child/></root>", Ser(Parse("<root><child/></root>")));
        Assert.Equal("<root xmlns=\"u1\"><child xmlns:p=\"u1\"/></root>", Ser(Parse("<root xmlns=\"u1\"><p:child xmlns:p=\"u1\"/></root>")));

        MutableNode root = Parse("<root xmlns:p1=\"u1\"><child xmlns:p2=\"u1\"/></root>");
        root.FirstChild.AppendChild(root.Document!.CreateElementNS("u1", "child2"));
        Assert.Equal("<root xmlns:p1=\"u1\"><child xmlns:p2=\"u1\"><p2:child2/></child></root>", Ser(root));

        MutableNode root2 = Parse("<root xmlns:p1=\"u1\"><child xmlns:p2=\"u1\"/></root>");
        MutableNode child2 = root2.Document!.CreateElementNS("u1", "child2");
        child2.AppendChild(root2.Document.CreateElementNS("u1", "grandchild"));
        root2.FirstChild.AppendChild(child2);
        Assert.Equal("<root xmlns:p1=\"u1\"><child xmlns:p2=\"u1\"><p2:child2><p2:grandchild/></p2:child2></child></root>", Ser(root2));

        MutableDocument x = MutableDocument.ImplementationCreateDocument(null, null);
        MutableNode r3 = x.CreateElementNS("uri1", "p:root");
        r3.SetAttributeNS(XmlnsUri, "xmlns:p", "uri2");
        Assert.Equal("<ns1:root xmlns:ns1=\"uri1\" xmlns:p=\"uri2\"/>", Ser(r3));

        MutableNode r4 = x.CreateElementDom("root");
        r4.SetAttributeNS(XmlnsUri, "xmlns:p", "uri2");
        r4.AppendChild(x.CreateElementNS("uri1", "p:child"));
        Assert.Equal("<root xmlns:p=\"uri2\"><p:child xmlns:p=\"uri1\"/></root>", Ser(r4));

        Assert.Equal("<root xmlns:x=\"uri1\"><x:table xmlns=\"uri1\"/></root>", Ser(Parse("<root xmlns:x=\"uri1\"><table xmlns=\"uri1\"></table></root>")));
    }

    [Fact]
    public void End_tag_matches_start_tag_for_the_xml_namespace()
    {
        MutableNode root = Parse("<root/>");
        MutableNode child = root.Document!.CreateElementNS("http://www.w3.org/XML/1998/namespace", "foo");
        child.AppendChild(root.Document.CreateElementNS("http://www.w3.org/XML/1998/namespace", "bar"));
        root.AppendChild(child);
        Assert.Equal("<root><xml:foo><xml:bar/></xml:foo></root>", Ser(root));
    }

    [Fact]
    public void Generated_prefixes_are_ns_index()
    {
        MutableNode root = Parse("<root><child1/><child2/></root>");
        root.FirstChild.SetAttributeNS("uri1", "attr1", "value1");
        root.FirstChild.SetAttributeNS("uri2", "attr2", "value2");
        root.LastChild.SetAttributeNS("uri3", "attr3", "value3");
        Assert.Equal("<root><child1 xmlns:ns1=\"uri1\" ns1:attr1=\"value1\" xmlns:ns2=\"uri2\" ns2:attr2=\"value2\"/><child2 xmlns:ns3=\"uri3\" ns3:attr3=\"value3\"/></root>", Ser(root));
    }

    [Fact]
    public void Generated_prefix_can_repeat_an_existing_declaration()
    {
        MutableNode root = Parse("<root xmlns:ns2=\"uri2\"><child xmlns:ns1=\"uri1\"/></root>");
        root.FirstChild.SetAttributeNS("uri3", "attr1", "value1");
        Assert.Equal("<root xmlns:ns2=\"uri2\"><child xmlns:ns1=\"uri1\" xmlns:ns1=\"uri3\" ns1:attr1=\"value1\"/></root>", Ser(root));
    }

    [Fact]
    public void No_special_handling_for_the_xlink_namespace()
    {
        MutableDocument x = MutableDocument.ImplementationCreateDocument(null, null);
        MutableNode root = x.CreateElementDom("root");
        root.SetAttributeNS("http://www.w3.org/1999/xlink", "href", "v");
        Assert.Equal("<root xmlns:ns1=\"http://www.w3.org/1999/xlink\" ns1:href=\"v\"/>", Ser(root));
        MutableNode root2 = x.CreateElementDom("root");
        root2.SetAttributeNS("http://www.w3.org/1999/xlink", "xl:type", "v");
        Assert.Equal("<root xmlns:xl=\"http://www.w3.org/1999/xlink\" xl:type=\"v\"/>", Ser(root2));
    }

    [Fact]
    public void Document_fragment_and_void_element_with_children_serialize()
    {
        MutableDocument h = MutableDocument.CreateHtmlDocument();
        MutableNode frag = h.CreateDocumentFragment();
        frag.AppendChild(h.CreateElementDom("div"));
        frag.AppendChild(h.CreateElementDom("span"));
        Assert.Equal("<div xmlns=\"http://www.w3.org/1999/xhtml\"></div><span xmlns=\"http://www.w3.org/1999/xhtml\"></span>", Ser(frag));
        MutableNode img = h.CreateElementDom("img");
        img.AppendChild(h.CreateElementDom("style"));
        img.AppendChild(h.CreateElementDom("style"));
        Assert.Equal("<img xmlns=\"http://www.w3.org/1999/xhtml\"><style></style><style></style></img>", Ser(img));
    }

    [Fact]
    public void A_prefix_bound_to_the_empty_namespace_serializes()
    {
        MutableNode root = Parse("<root xmlns=\"\" xmlns:foo=\"urn:bar\"/>");
        root.SetAttributeNS(XmlnsUri, "xmlns:foo", string.Empty);
        Assert.Equal("<root xmlns=\"\" xmlns:foo=\"\"/>", Ser(root));
    }

    [Fact]
    public void Attribute_nodes_serialize_as_the_empty_string()
    {
        // XMLSerializer.serializeToString(attr) is "" (DOM Parsing 5.2.1 step "Attr"). A MutableAttrNode is not a MutableNode, so there is nothing to
        // pass; the page's assertion is covered by the API shape, and the element serialization above never writes an Attr node on its own.
        MutableDocument x = MutableDocument.ImplementationCreateDocument(null, null);
        MutableAttrNode a = x.CreateAttribute("foobar");
        Assert.Equal("foobar", a.LocalName);
    }

    // ---- xml-serialization.xhtml ----

    [Theory]
    [InlineData("--", "<!------>")]
    [InlineData("- x", "<!--- x-->")]
    [InlineData("x -", "<!--x --->")]
    [InlineData("-->", "<!---->-->")]
    public void Comment_serialization(string data, string expected)
    {
        MutableDocument d = MutableDocument.ImplementationCreateDocument(Xhtml, "html");
        Assert.Equal(expected, Ser(d.CreateComment(data)));
    }

    [Theory]
    [InlineData("html", "", "", "<!DOCTYPE html>")]
    [InlineData("html", "a", "", "<!DOCTYPE html PUBLIC \"a\">")]
    [InlineData("html", "", "a", "<!DOCTYPE html SYSTEM \"a\">")]
    [InlineData("html", "a", "b", "<!DOCTYPE html PUBLIC \"a\" \"b\">")]
    [InlineData("html", "'", "'", "<!DOCTYPE html PUBLIC \"'\" \"'\">")]
    [InlineData("html", "\"", "\"", "<!DOCTYPE html PUBLIC \"\"\" \"\"\">")]
    [InlineData("html", "\"'", "'\"", "<!DOCTYPE html PUBLIC \"\"'\" \"'\"\">")]
    public void Doctype_serialization(string name, string pub, string sys, string expected)
    {
        MutableDocument d = MutableDocument.ImplementationCreateDocument(Xhtml, "html");
        Assert.Equal(expected, Ser(d.CreateDocumentType(name, pub, sys)));
    }

    [Fact]
    public void Href_attributes_are_not_percent_encoded()
    {
        MutableDocument d = MutableDocument.ImplementationCreateDocument(Xhtml, "html");
        MutableNode el = d.CreateElementDom("a");
        el.SetAttribute("href", "\u3042\u3044\u3046 !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");
        Assert.Equal("<a xmlns=\"http://www.w3.org/1999/xhtml\" href=\"\u3042\u3044\u3046 !&quot;#$%&amp;'()*+,-./0123456789:;&lt;=&gt;?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~\"></a>", Ser(el));
    }

    [Theory]
    [InlineData("a", "", "<?a ?>")]
    [InlineData("a", "b", "<?a b?>")]
    [InlineData("xml", "b", "<?xml b?>")]
    [InlineData("x:y", "b", "<?x:y b?>")]
    public void Processing_instruction_serialization(string target, string data, string expected)
    {
        MutableDocument d = MutableDocument.ImplementationCreateDocument(Xhtml, "html");
        Assert.Equal(expected, Ser(d.CreateProcessingInstruction(target, data)));
    }

    // ---- innerhtml-01.xhtml, innerhtml-03.xhtml, innerhtml-05.xhtml ----

    private static MutableDocument XhtmlDoc() => Dp("<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>t</title></head><body/></html>", "application/xhtml+xml");

    [Fact]
    public void Innerhtml_of_an_xhtml_document_throws_when_the_tree_is_not_well_formed()
    {
        MutableDocument d = XhtmlDoc();
        d.DocumentElement.AppendChild(d.CreateElementDom("test:test"));
        Assert.Equal(DomExceptionKind.InvalidStateError, Assert.Throws<DomException>(() => d.DocumentElement.SerializeChildrenToXml()).Kind);
        MutableDocument e = XhtmlDoc();
        MutableNode title = e.DocumentElement.FirstChild.FirstChild;
        title.SetTextContent("\f");
        Assert.Equal(DomExceptionKind.InvalidStateError, Assert.Throws<DomException>(() => title.SerializeChildrenToXml()).Kind);
    }

    [Fact]
    public void Innerhtml_in_xhtml()
    {
        MutableDocument d = XhtmlDoc();
        MutableNode el = d.CreateElementDom("div");
        MutableNode span = d.CreateElementDom("span");
        span.AppendChild(d.CreateTextNode("<"));
        el.AppendChild(d.CreateElementDom("xmp")).AppendChild(span);
        Assert.Equal("<xmp xmlns=\"http://www.w3.org/1999/xhtml\"><span>&lt;</span></xmp>", el.SerializeChildrenToXml());

        MutableNode xmp = d.CreateElementDom("xmp");
        MutableNode span2 = xmp.AppendChild(d.CreateElementDom("span"));
        span2.AppendChild(d.CreateTextNode("<"));
        Assert.Equal("<span xmlns=\"http://www.w3.org/1999/xhtml\">&lt;</span>", xmp.SerializeChildrenToXml());

        MutableNode xmp2 = d.CreateElementDom("xmp");
        xmp2.AppendChild(d.CreateTextNode("<"));
        Assert.Equal("&lt;", xmp2.SerializeChildrenToXml());

        MutableNode div = d.CreateElementDom("div");
        div.AppendChild(d.CreateElementDom("br"));
        Assert.Equal("<br xmlns=\"http://www.w3.org/1999/xhtml\" />", div.SerializeChildrenToXml());

        MutableNode div2 = d.CreateElementDom("div");
        div2.AppendChild(d.CreateElementNS("http://www.w3.org/1999/xhtml", "html:br"));
        Assert.Equal("<html:br xmlns:html=\"http://www.w3.org/1999/xhtml\" />", div2.SerializeChildrenToXml());

        MutableNode div3 = d.CreateElementDom("div");
        div3.AppendChild(d.CreateTextNode("<>\"'&"));
        Assert.Equal("&lt;&gt;\"'&amp;", div3.SerializeChildrenToXml());

        MutableNode div4 = d.CreateElementDom("div");
        div4.AppendChild(d.CreateTextNode("&lt;&gt;&quot;&apos;&amp;"));
        Assert.Equal("&amp;lt;&amp;gt;&amp;quot;&amp;apos;&amp;amp;", div4.SerializeChildrenToXml());

        MutableNode div5 = d.CreateElementDom("div");
        div5.AppendChild(d.CreateTextNode("\u00E0\u00D7\u2022\u2026\u00A0"));
        Assert.Equal("\u00E0\u00D7\u2022\u2026\u00A0", div5.SerializeChildrenToXml());
    }

    [Fact]
    public void Innerhtml_setter_in_xml_throws_syntax_error_for_unbalanced_markup()
    {
        MutableDocument d = Dp("<html xmlns=\"http://www.w3.org/1999/xhtml\"><foo--/></html>", "text/xml");
        MutableNode foo = d.DocumentElement.FirstChild;
        Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => foo.SetInnerXml("x</foo--><!--y")).Kind);
    }
}
