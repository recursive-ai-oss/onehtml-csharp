using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The XML parser and serializer: well-formedness, namespaces, entities and limits (XML 1.0, Namespaces in XML, HTML 14.2, DOM Parsing 5.2).</summary>
public sealed class XmlTests
{
    private const string Xhtml = "http://www.w3.org/1999/xhtml";
    private const string Xmlns = "http://www.w3.org/2000/xmlns/";
    private const string XmlNs = "http://www.w3.org/XML/1998/namespace";

    internal static MutableDocument P(string xml, string type = "application/xml", MutableDocumentOptions? options = null) => MutableDocument.ParseXml(xml, type, options);

    private static string Ser(MutableDocument d) => d.Root.SerializeToXml();

    [Fact]
    public void A_simple_document_has_the_expected_tree()
    {
        MutableDocument d = P("<?xml version=\"1.0\"?>\n<!-- c --><?pi data ?><a x='1' y=\"2\">t<b/>u</a>\n<!--after-->");
        Assert.True(d.IsXmlDocument);
        Assert.Null(d.XmlError);
        Assert.Equal("application/xml", d.ContentType);
        var kinds = new List<int>();
        foreach (MutableNode n in d.Root.Children)
        {
            kinds.Add(n.NodeType);
        }

        Assert.Equal([8, 7, 1, 8], kinds);
        MutableNode a = d.DocumentElement;
        Assert.Equal("a", a.LocalName);
        Assert.Null(a.NamespaceUri);
        Assert.Equal("1", a.GetAttribute("x"));
        Assert.Equal("2", a.GetAttribute("y"));
        Assert.Equal(3, a.Children.Count());
        Assert.Equal("tu", a.TextContent);
        Assert.Equal("data ", d.Root.FirstChild.NextSibling.Data);
    }

    [Fact]
    public void Namespaces_prefixes_and_defaults_resolve()
    {
        MutableDocument d = P("<r xmlns='urn:d' xmlns:p='urn:p' xmlns:x='" + Xhtml + "'><c p:a='1' b='2' xml:lang='fr'/><p:e xmlns='' f='3'><g/></p:e><x:div/></r>");
        MutableNode r = d.DocumentElement;
        Assert.Equal("urn:d", r.NamespaceUri);
        Assert.Equal(3, r.AttributeCount);
        MutableNode c = r.FirstChild;
        Assert.Equal("urn:d", c.NamespaceUri);
        Assert.Equal("1", c.GetAttributeNS("urn:p", "a"));
        Assert.Equal("2", c.GetAttributeNS(null, "b"));
        Assert.Equal("fr", c.GetAttributeNS(XmlNs, "lang"));
        MutableNode e = c.NextSibling;
        Assert.Equal("urn:p", e.NamespaceUri);
        Assert.Equal("p", e.Prefix);
        Assert.Null(e.FirstChild.NamespaceUri);
        MutableNode div = e.NextSibling;
        Assert.Equal(Xhtml, div.NamespaceUri);
        Assert.Equal("x:div", div.QualifiedName);
        Assert.Equal(ElementNamespace.Html, div.Namespace);
        Assert.Equal(Xmlns, r.AttributeNodeAt(0).NamespaceUri);
    }

    [Theory]
    [InlineData("<a><b></a></b>")]
    [InlineData("<a>")]
    [InlineData("</a>")]
    [InlineData("<a/><b/>")]
    [InlineData("text<a/>")]
    [InlineData("<a/>text")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<a b=c/>")]
    [InlineData("<a b='1' b='2'/>")]
    [InlineData("<a b='<'/>")]
    [InlineData("<a>&nope;</a>")]
    [InlineData("<a>&#0;</a>")]
    [InlineData("<a>&#x110000;</a>")]
    [InlineData("<a>&amp</a>")]
    [InlineData("<a>]]></a>")]
    [InlineData("<a><!-- -- --></a>")]
    [InlineData("<a><!-- x ---></a>")]
    [InlineData("<a><![CDATA[x</a>")]
    [InlineData("<a><?xml x?></a>")]
    [InlineData("<a><?x:y z?></a>")]
    [InlineData("<?xml version='1.0'?><?xml version='1.0'?><a/>")]
    [InlineData(" <?xml version='1.0'?><a/>")]
    [InlineData("<?xml version='2.0'?><a/>")]
    [InlineData("<a\u0001/>")]
    [InlineData("<a>\u0001</a>")]
    [InlineData("<a>\uFFFE</a>")]
    [InlineData("<!DOCTYPE a><!DOCTYPE a><a/>")]
    [InlineData("<a/><!DOCTYPE a>")]
    [InlineData("<!DOCTYPE a PUBLIC 'x'><a/>")]
    [InlineData("<!DOCTYPE a [ <!ENTITY e '<b>'> ]><a>&e;</a>")]
    [InlineData("<!DOCTYPE a [ <!ENTITY e '&e;'> ]><a>&e;</a>")]
    [InlineData("<!DOCTYPE a [ <!ENTITY e '&f;'> <!ENTITY f '&e;'> ]><a>&e;</a>")]
    [InlineData("<!DOCTYPE a [ <!ENTITY e '&#38;'> ]><a b='&e;'/>")]
    [InlineData("<p:a/>")]
    [InlineData("<a p:b='1'/>")]
    [InlineData("<a:b:c/>")]
    [InlineData("<:a/>")]
    [InlineData("<a:/>")]
    [InlineData("<a xmlns:p=''/>")]
    [InlineData("<a xmlns:xmlns='urn:x'/>")]
    [InlineData("<a xmlns:xml='urn:x'/>")]
    [InlineData("<a xmlns='http://www.w3.org/XML/1998/namespace'/>")]
    [InlineData("<a xmlns='http://www.w3.org/2000/xmlns/'/>")]
    [InlineData("<xmlns:a xmlns:xmlns='urn:x'/>")]
    [InlineData("<a xmlns:p='urn:1' xmlns:q='urn:1' p:x='1' q:x='2'/>")]
    public void Not_well_formed_text_gives_an_error_document(string xml)
    {
        MutableDocument d = P(xml);
        Assert.NotNull(d.XmlError);
        Assert.Equal("parsererror", d.DocumentElement.LocalName);
        Assert.Equal(MutableDocument.ParserErrorNamespace, d.DocumentElement.NamespaceUri);
        Assert.Contains("XML Parsing Error", d.DocumentElement.TextContent, StringComparison.Ordinal);
        Assert.True(d.XmlError.Line >= 1 && d.XmlError.Column >= 1);
        Assert.Single(d.Root.Children);
    }

    [Fact]
    public void An_error_reports_its_line_and_column()
    {
        MutableDocument d = P("<a>\n  <b>\n  </c>\n</a>");
        Assert.Equal(3, d.XmlError!.Line);
        Assert.StartsWith("Opening and ending tag mismatch", d.XmlError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Line_ends_normalize_and_lone_surrogates_become_replacement_characters()
    {
        MutableDocument d = P("<a b='x\r\ny\rz\n&#13;'>1\r\n2\r3</a>");
        Assert.Equal("x y z \r", d.DocumentElement.GetAttribute("b"));
        Assert.Equal("1\n2\n3", d.DocumentElement.TextContent);
        MutableDocument s = P("<a>x\uD800y\uDC00z\uD83D\uDD25</a>");
        Assert.Equal("x\uFFFDy\uFFFDz\uD83D\uDD25", s.DocumentElement.TextContent);
    }

    [Fact]
    public void Attribute_values_normalize_white_space_but_not_character_references()
    {
        MutableDocument d = P("<a b='1\t2\n3&#9;4&#10;5&lt;&amp;&gt;&quot;&apos;'/>");
        Assert.Equal("1 2 3\t4\n5<&>\"'", d.DocumentElement.GetAttribute("b"));
    }

    [Fact]
    public void Text_cdata_and_references_make_the_expected_nodes()
    {
        MutableDocument d = P("<a>x&lt;y&#65;&#x42;<![CDATA[<z>]]>w<!--c-->v&amp;</a>");
        var parts = new List<string>();
        foreach (MutableNode n in d.DocumentElement.Children)
        {
            parts.Add(n.NodeType + ":" + n.Data);
        }

        Assert.Equal(["3:x<yAB", "4:<z>", "3:w", "8:c", "3:v&"], parts);
        Assert.Equal("#cdata-section", d.DocumentElement.FirstChild.NextSibling.NodeName);
    }

    [Fact]
    public void Internal_subset_entities_expand_in_content_and_attributes()
    {
        MutableDocument d = P("<!DOCTYPE a [ <!ENTITY e 'v&#38;#65;<b>in</b>w'> <!ENTITY f 'F'> <!ENTITY g \"&f;&f;\"> <!ELEMENT a ANY> <!ATTLIST a x CDATA 'd'> ]><a t='&g;'>[&e;]</a>");
        Assert.Null(d.XmlError);
        Assert.Equal("FF", d.DocumentElement.GetAttribute("t"));
        Assert.Equal("[vAinw]", d.DocumentElement.TextContent);
        Assert.Equal("b", d.DocumentElement.FirstChild.NextSibling.LocalName);
        Assert.Equal("a", d.Doctype.NodeName);
        Assert.Equal(string.Empty, d.Doctype.PublicId);
    }

    [Fact]
    public void An_external_entity_is_declared_but_never_read()
    {
        MutableDocument d = P("<!DOCTYPE a [ <!ENTITY e SYSTEM 'file:///etc/passwd'> ]><a>[&e;]</a>");
        Assert.Null(d.XmlError);
        Assert.Equal("[]", d.DocumentElement.TextContent);
        MutableDocument bad = P("<!DOCTYPE a [ <!ENTITY e SYSTEM 'x'> ]><a b='&e;'/>");
        Assert.NotNull(bad.XmlError);
    }

    [Fact]
    public void An_unknown_external_subset_leaves_undeclared_entities_empty_but_none_means_an_error()
    {
        Assert.Equal("[]", P("<!DOCTYPE a SYSTEM 'x.dtd'><a>[&e;]</a>").DocumentElement.TextContent);
        Assert.NotNull(P("<!DOCTYPE a><a>&e;</a>").XmlError);
        Assert.NotNull(P("<?xml version='1.0' standalone='yes'?><!DOCTYPE a SYSTEM 'x.dtd'><a>&e;</a>").XmlError);
    }

    [Theory]
    [InlineData("-//W3C//DTD XHTML 1.0 Transitional//EN")]
    [InlineData("-//W3C//DTD XHTML 1.1//EN")]
    [InlineData("-//W3C//DTD XHTML 1.0 Strict//EN")]
    [InlineData("-//W3C//DTD XHTML 1.0 Frameset//EN")]
    [InlineData("-//W3C//DTD XHTML Basic 1.0//EN")]
    [InlineData("-//W3C//DTD XHTML 1.1 plus MathML 2.0//EN")]
    [InlineData("-//W3C//DTD XHTML 1.1 plus MathML 2.0 plus SVG 1.1//EN")]
    [InlineData("-//W3C//DTD MathML 2.0//EN")]
    [InlineData("-//WAPFORUM//DTD XHTML Mobile 1.0//EN")]
    [InlineData("-//WAPFORUM//DTD XHTML Mobile 1.1//EN")]
    [InlineData("-//WAPFORUM//DTD XHTML Mobile 1.2//EN")]
    public void The_xhtml_public_identifiers_define_the_html_named_character_references(string id)
    {
        MutableDocument d = P("<!DOCTYPE html PUBLIC \"" + id + "\" \"x\"><html xmlns=\"" + Xhtml + "\"><p t=\"&copy;\">&nbsp;&times;&NotEqualTilde;</p></html>", "application/xhtml+xml");
        Assert.Null(d.XmlError);
        MutableNode p = d.DocumentElement.FirstChild;
        Assert.Equal("\u00A9", p.GetAttribute("t"));
        Assert.Equal("\u00A0\u00D7\u2242\u0338", p.TextContent);
        Assert.Equal(id, d.Doctype.PublicId);
        Assert.NotNull(P("<!DOCTYPE html PUBLIC \"" + id + "\" \"x\"><html xmlns=\"" + Xhtml + "\">&nosuchentity;</html>").XmlError);
    }

    [Fact]
    public void Without_a_known_identifier_html_entities_are_not_defined()
    {
        Assert.NotNull(P("<foo>&times;</foo>").XmlError);
        Assert.NotNull(P("<!DOCTYPE html><html>&nbsp;</html>").XmlError);
    }

    [Fact]
    public void Internal_declarations_win_over_the_html_entities_and_the_first_declaration_wins()
    {
        MutableDocument d = P("<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\" \"x\" [ <!ENTITY times 'T'> <!ENTITY times 'U'> ]><html>&times;&amp;</html>");
        Assert.Equal("T&", d.DocumentElement.TextContent);
    }

    [Fact]
    public void Entity_expansion_is_bounded_so_a_billion_laughs_document_does_not_hang_or_allocate()
    {
        var sb = new StringBuilder("<!DOCTYPE lolz [ <!ENTITY lol \"lol\">");
        string prev = "lol";
        for (int i = 1; i <= 9; i++)
        {
            string name = "lol" + i;
            sb.Append("<!ENTITY ").Append(name).Append(" \"");
            for (int k = 0; k < 10; k++)
            {
                sb.Append('&').Append(prev).Append(';');
            }

            sb.Append("\">");
            prev = name;
        }

        sb.Append("]><lolz>&").Append(prev).Append(";</lolz>");
        DomException e = Assert.Throws<DomException>(() => P(sb.ToString()));
        Assert.Equal(DomExceptionKind.LimitExceeded, e.Kind);
    }

    [Fact]
    public void Entity_nesting_and_expansion_limits_are_options()
    {
        string doc = "<!DOCTYPE a [ <!ENTITY a 'xxxx'> <!ENTITY b '&a;&a;&a;'> <!ENTITY c '&b;&b;'> ]><r>&c;</r>";
        Assert.Equal(new string('x', 24), P(doc).DocumentElement.TextContent);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => P(doc, options: new MutableDocumentOptions { MaxEntityExpansionChars = 20 })).Kind);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => P(doc, options: new MutableDocumentOptions { MaxEntityNesting = 2 })).Kind);
    }

    [Fact]
    public void Entity_replacement_text_must_be_balanced()
    {
        Assert.NotNull(P("<!DOCTYPE a [ <!ENTITY e '<b>'> ]><a>&e;</b></a>").XmlError);
        Assert.NotNull(P("<!DOCTYPE a [ <!ENTITY e '</a>'> ]><a>&e;").XmlError);
        MutableDocument ok = P("<!DOCTYPE a [ <!ENTITY e '<b><c/></b>'> ]><a>&e;&e;</a>");
        Assert.Null(ok.XmlError);
        Assert.Equal(2, ok.DocumentElement.Children.Count());
    }

    [Fact]
    public void Depth_size_and_attribute_limits_throw_before_the_work()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 6000; i++)
        {
            sb.Append("<a>");
        }

        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => P(sb.ToString())).Kind);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => P("<a/>", options: new MutableDocumentOptions { MaxXmlInputLength = 3 })).Kind);
        var attrs = new StringBuilder("<a");
        for (int i = 0; i < 20; i++)
        {
            attrs.Append(" x").Append(i).Append("='1'");
        }

        attrs.Append("/>");
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => P(attrs.ToString(), options: new MutableDocumentOptions { MaxAttributesPerElement = 10 })).Kind);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => P("<a>" + new string('x', 100) + "</a>", options: new MutableDocumentOptions { MaxValueLength = 50 })).Kind);
    }

    [Fact]
    public void Deep_documents_within_the_limit_parse_without_recursion()
    {
        int n = 4000;
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            sb.Append("<a xmlns:p").Append(i).Append("=\"u").Append(i).Append("\">");
        }

        for (int i = 0; i < n; i++)
        {
            sb.Append("</a>");
        }

        MutableDocument d = P(sb.ToString());
        Assert.Null(d.XmlError);
        int depth = 0;
        for (MutableNode x = d.DocumentElement; !x.IsNull; x = x.FirstChild)
        {
            depth++;
        }

        Assert.Equal(n, depth);
        string xml = d.Root.SerializeToXml(true);
        Assert.StartsWith("<a xmlns:p0=\"u0\"><a xmlns:p1", xml, StringComparison.Ordinal);
        Assert.Equal(sb.ToString(), xml.Replace("/>", "></a>", StringComparison.Ordinal));
    }

    [Fact]
    public void The_document_type_keeps_its_name_and_identifiers_and_not_its_internal_subset()
    {
        MutableDocument d = P("<!DOCTYPE svg PUBLIC '-//W3C//DTD SVG 1.1//EN' 'http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd' [ <!ENTITY x 'y'> ]><svg xmlns='http://www.w3.org/2000/svg'>&x;</svg>", "image/svg+xml");
        Assert.Equal("svg", d.Doctype.NodeName);
        Assert.Equal("-//W3C//DTD SVG 1.1//EN", d.Doctype.PublicId);
        Assert.Equal("http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd", d.Doctype.SystemId);
        Assert.Equal(ElementNamespace.Svg, d.DocumentElement.Namespace);
        Assert.Equal("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\"><svg xmlns=\"http://www.w3.org/2000/svg\">y</svg>", Ser(d));
    }

    [Fact]
    public void A_template_element_in_the_html_namespace_keeps_its_children_in_its_content()
    {
        MutableDocument d = P("<html xmlns='" + Xhtml + "'><template><b>x</b></template></html>", "application/xhtml+xml");
        MutableNode t = d.DocumentElement.FirstChild;
        Assert.True(t.FirstChild.IsNull);
        Assert.Equal("b", t.TemplateContent.FirstChild.LocalName);
        Assert.Equal("<html xmlns=\"" + Xhtml + "\"><template><b>x</b></template></html>", Ser(d));
    }

    [Fact]
    public void The_snapshot_of_an_xml_document_is_case_sensitive_and_reads_xml_lang()
    {
        MutableDocument d = P("<html xmlns='" + Xhtml + "' xml:lang='fr'><DIV id='A' CLASS='x'><p xml:lang='de'/></DIV><div/></html>", "application/xhtml+xml");
        Document s = d.Snapshot().Document;
        Assert.True(s.IsXmlContent);
        Assert.Single(s.DocumentElement.QuerySelectorAll("div"));
        Assert.Single(s.DocumentElement.QuerySelectorAll("DIV"));
        Assert.Empty(s.DocumentElement.QuerySelectorAll("div[class]"));
        Assert.Single(s.DocumentElement.QuerySelectorAll("DIV[CLASS]"));
        Assert.Equal("de", s.DocumentElement.QuerySelector("p").Language);
        Assert.Equal("fr", s.DocumentElement.QuerySelector("DIV").Language);
        Assert.Equal(2, s.DocumentElement.QuerySelectorAll(":lang(fr)").Count);
    }

    // DOM "get an attribute by name" folds case only for an HTML-namespace element of an HTML document; CSS Values 5 attr() names the attribute the same way.
    [Fact]
    public void Attribute_names_match_exactly_in_an_xml_document_and_case_insensitively_in_an_html_one()
    {
        MutableDocument x = P("<html xmlns='" + Xhtml + "'><head><style>#a::before{content:attr(Data-X)} #b::before{content:attr(data-x)}</style></head>"
            + "<body><div id='a' Data-X='v'/><div id='b' Data-X='v'/></body></html>", "application/xhtml+xml");
        Document xs = x.Snapshot().Document;
        Assert.True(xs.IsXmlContent);
        Node a = xs.GetElementById("a");
        Assert.Equal("v", a.GetAttribute("Data-X"));
        Assert.Null(a.GetAttribute("data-x"));
        Assert.False(a.HasAttribute("DATA-X"));
        Assert.Equal("v", x.GetElementById("a").GetAttribute("Data-X"));
        Assert.Null(x.GetElementById("a").GetAttribute("data-x"));
        DocumentStyles s = DocumentStyles.Create(xs);
        Assert.Equal("\"v\"", s.GetPseudoStyle(a, PseudoElementKind.Before)!.GetComputedValue("content"));
        Assert.Equal("\"\"", s.GetPseudoStyle(xs.GetElementById("b"), PseudoElementKind.Before)!.GetComputedValue("content"));

        Document hs = Document.Parse("<style>#a::before{content:attr(DATA-X)}</style><div id=a Data-X=v></div>");
        Assert.False(hs.IsXmlContent);
        Node h = hs.GetElementById("a");
        Assert.Equal("v", h.GetAttribute("DATA-X"));
        Assert.Equal("\"v\"", DocumentStyles.Create(hs).GetPseudoStyle(h, PseudoElementKind.Before)!.GetComputedValue("content"));
    }

    [Fact]
    public void ParseFromString_routes_the_xml_types_and_keeps_the_type()
    {
        foreach (string type in new[] { "text/xml", "application/xml", "application/xhtml+xml", "image/svg+xml", "Application/XML" })
        {
            MutableDocument d = MutableDocument.ParseFromString("<foo/>", type);
            Assert.True(d.IsXmlDocument);
            Assert.Equal(type.ToLowerInvariant(), d.ContentType);
            Assert.Null(d.DocumentElement.NamespaceUri);
        }

        Assert.Equal(DomExceptionKind.TypeError, Assert.Throws<DomException>(() => MutableDocument.ParseFromString("<a/>", "text/plain")).Kind);
        Assert.Throws<ArgumentException>(() => MutableDocument.ParseXml("<a/>", "text/html"));
    }

    [Fact]
    public void The_error_document_keeps_the_content_type()
    {
        foreach (string type in new[] { "text/xml", "application/xhtml+xml", "image/svg+xml" })
        {
            MutableDocument d = MutableDocument.ParseFromString("<a x:b='1'/>", type);
            Assert.Equal(type, d.ContentType);
            Assert.Equal("parsererror", d.DocumentElement.LocalName);
        }
    }

    [Fact]
    public void A_parsed_document_can_be_edited_and_serialized_again()
    {
        MutableDocument d = P("<r xmlns:p='urn:p'><p:a/></r>");
        MutableNode a = d.DocumentElement.FirstChild;
        a.SetAttribute("k", "v&\"");
        a.AppendChild(d.CreateTextNode("a<b"));
        d.Commit();
        Assert.Equal("<r xmlns:p=\"urn:p\"><p:a k=\"v&amp;&quot;\">a&lt;b</p:a></r>", Ser(d));
        Assert.Equal("<p:a xmlns:p=\"urn:p\" k=\"v&amp;&quot;\">a&lt;b</p:a>", d.DocumentElement.FirstChild.SerializeToXml());
        Assert.Equal("<p:a xmlns:p=\"urn:p\" k=\"v&amp;&quot;\">a&lt;b</p:a>", d.DocumentElement.SerializeChildrenToXml());
    }

    [Fact]
    public void The_xml_serializer_is_separate_from_the_html_one_in_an_xml_document()
    {
        MutableDocument d = P("<r><a/><b>t</b></r>");
        Assert.Equal("<a/><b>t</b>", d.DocumentElement.SerializeChildrenToXml());
        Assert.Equal("<b>t</b>", d.DocumentElement.LastChild.SerializeToXml());
        Assert.Equal("<a></a><b>t</b>", d.DocumentElement.GetHtml());
        MutableNode c = d.CreateComment("a--b");
        d.DocumentElement.AppendChild(c);
        Assert.Equal(DomExceptionKind.InvalidStateError, Assert.Throws<DomException>(() => d.DocumentElement.SerializeChildrenToXml()).Kind);
        Assert.Equal("<!--a--b-->", c.SerializeToXml());
    }

    [Fact]
    public void Setting_inner_xml_parses_xml_in_the_context_of_the_element()
    {
        MutableDocument d = P("<r xmlns='urn:d' xmlns:p='urn:p'><t/></r>");
        MutableNode t = d.DocumentElement.FirstChild;
        t.SetInnerXml("a<p:b c='1'>x&amp;y</p:b><d/>");
        Assert.Equal(3, t.Children.Count());
        Assert.Equal("urn:p", t.FirstChild.NextSibling.NamespaceUri);
        Assert.Equal("urn:d", t.LastChild.NamespaceUri);
        Assert.Equal("a<p:b xmlns:p=\"urn:p\" c=\"1\">x&amp;y</p:b><d xmlns=\"urn:d\"/>", t.SerializeChildrenToXml());
        DomException e = Assert.Throws<DomException>(() => t.SetInnerXml("<b>"));
        Assert.Equal(DomExceptionKind.SyntaxError, e.Kind);
        Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => t.SetInnerXml("</t><x/>")).Kind);
        Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => t.SetInnerXml("<z:q/>")).Kind);
        Assert.Equal(3, t.Children.Count());
        t.SetInnerXml("<![CDATA[<>]]>");
        Assert.True(t.FirstChild.IsCDataSection);
        t.SetInnerXml(string.Empty);
        Assert.True(t.FirstChild.IsNull);
    }

    [Fact]
    public void An_xml_fragment_parses_into_a_detached_fragment_and_the_html_parser_is_unchanged()
    {
        MutableDocument d = P("<r xmlns:p='urn:p'><t/></r>");
        MutableNode t = d.DocumentElement.FirstChild;
        MutableNode frag = d.ParseXmlFragment("<p:u/><v/>", t);
        Assert.Equal(2, frag.Children.Count());
        Assert.Equal("urn:p", frag.FirstChild.NamespaceUri);
        Assert.True(t.FirstChild.IsNull);
        t.SetInnerHtml("<B>x</B>");
        Assert.Equal("b", t.FirstChild.NodeName);
    }

    [Fact]
    public void A_byte_order_mark_is_skipped()
    {
        Assert.Null(P("\uFEFF<a/>").XmlError);
        Assert.Null(P("\uFEFF<?xml version='1.0' encoding='UTF-8'?><a/>").XmlError);
    }

    [Fact]
    public void Parsing_is_deterministic()
    {
        string xml = "<!DOCTYPE a [ <!ENTITY e 'v'> ]><a xmlns:p='u' p:q='&e;'><p:b/>&e;<![CDATA[x]]><?pi z?></a>";
        Assert.Equal(Ser(P(xml)), Ser(P(xml)));
        Assert.Equal("<!DOCTYPE a><a xmlns:p=\"u\" p:q=\"v\"><p:b/>v<![CDATA[x]]><?pi z?></a>", Ser(P(xml)));
    }
}
