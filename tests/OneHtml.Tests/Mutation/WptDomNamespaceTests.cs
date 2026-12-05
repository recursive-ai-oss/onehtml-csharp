using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Helpers the translated <c>dom/nodes</c> pages share: the page's assertion helpers, and a reader for its data tables.</summary>
public static class WptNodes
{
    public const string Xml = "http://www.w3.org/XML/1998/namespace";
    public const string XmlnsNs = "http://www.w3.org/2000/xmlns/";
    public const string XhtmlNs = "http://www.w3.org/1999/xhtml";
    public const string SvgNs = "http://www.w3.org/2000/svg";
    public const string MathNs = "http://www.w3.org/1998/Math/MathML";
    public const string XLinkNs = "http://www.w3.org/1999/xlink";

    public static string File(string name) => System.IO.Path.Combine(TestPaths.TestData, "wpt", "dom-nodes", name);

    /// <summary>A document with the shape of the pages' own: doctype, html, head, body.</summary>
    public static MutableDocument Html(string body = "") => MutableDocument.Parse("<!doctype html><html><head><title>t</title></head><body>" + body + "</body></html>");

    public static MutableNode Body(MutableDocument d) => d.DocumentElement.LastChild;

    public static void Throws(DomExceptionKind kind, Action a)
    {
        DomException e = Assert.Throws<DomException>(a);
        Assert.Equal(kind, e.Kind);
    }

    /// <summary>The page's <c>attr_is</c>.</summary>
    public static void AttrIs(MutableAttrNode a, string value, string localName, string? ns, string? prefix, string name)
    {
        Assert.Equal(value, a.Value);
        Assert.Equal(localName, a.LocalName);
        Assert.Equal(ns, a.NamespaceUri);
        Assert.Equal(prefix, a.Prefix);
        Assert.Equal(name, a.Name);
    }

    /// <summary>The page's <c>attributes_are</c>: each entry is (name, value) or (name, value, namespace).</summary>
    public static void AttributesAre(MutableNode el, params (string Name, string Value, string? Ns)[] list)
    {
        for (int i = 0; i < list.Length; i++)
        {
            MutableAttrNode a = el.AttributeNodeAt(i);
            AttrIs(a, list[i].Value, list[i].Name, list[i].Ns, null, list[i].Name);
            Assert.Equal(el, a.OwnerElement);
        }
    }

    public static MutableNode[] Kids(MutableNode n) => n.Children.ToArray();

    // ---- a reader for the pages' data tables: lines of the form [ns, "qualifiedName", "EXCEPTION"], ----

    /// <summary>One row of <c>createElementNS_tests</c>. A JavaScript <c>null</c> or <c>undefined</c> stays null here and the flags say which it was.</summary>
    public sealed record Vector(string? Ns, string? Name, bool NameUndefined, string? Exception);

    public static List<Vector> ReadVectors(string file, string startMarker, string endMarker)
    {
        string text = System.IO.File.ReadAllText(File(file));
        int a = text.IndexOf(startMarker, StringComparison.Ordinal);
        int b = text.IndexOf(endMarker, a, StringComparison.Ordinal);
        var rows = new List<Vector>();
        foreach (string raw in text[a..b].Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith('[') || !(line.EndsWith("],", StringComparison.Ordinal) || line.EndsWith(']')))
            {
                continue;
            }

            var p = new JsReader(line);
            p.Expect('[');
            (string? ns, _) = p.Value();
            p.Expect(',');
            (string? name, bool undef) = p.Value();
            p.Expect(',');
            (string? exc, _) = p.Value();
            rows.Add(new Vector(ns, name, undef, exc));
        }

        return rows;
    }

    /// <summary>The rows of a table of arrays of any width, one array per line.</summary>
    public static List<string?[]> ReadTable(string file, string startMarker, string endMarker)
    {
        string text = System.IO.File.ReadAllText(File(file));
        int a = text.IndexOf(startMarker, StringComparison.Ordinal);
        int b = text.IndexOf(endMarker, a, StringComparison.Ordinal);
        var rows = new List<string?[]>();
        foreach (string raw in text[a..b].Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith('[') || !(line.EndsWith("],", StringComparison.Ordinal) || line.EndsWith(']')))
            {
                continue;
            }

            var p = new JsReader(line);
            p.Expect('[');
            var row = new List<string?>();
            while (true)
            {
                row.Add(p.Value().Value);
                if (!p.NextIsComma())
                {
                    break;
                }
            }

            rows.Add([.. row]);
        }

        return rows;
    }

    private sealed class JsReader(string s)
    {
        private int _i;

        public bool NextIsComma()
        {
            SkipWs();
            if (s[_i] == ',')
            {
                _i++;
                return true;
            }

            return false;
        }

        public void Expect(char c)
        {
            SkipWs();
            Assert.Equal(c, s[_i]);
            _i++;
        }

        private void SkipWs()
        {
            while (_i < s.Length && char.IsWhiteSpace(s[_i]))
            {
                _i++;
            }
        }

        public (string? Value, bool Undefined) Value()
        {
            SkipWs();
            if (s.AsSpan(_i).StartsWith("null"))
            {
                _i += 4;
                return (null, false);
            }

            if (s.AsSpan(_i).StartsWith("undefined"))
            {
                _i += 9;
                return (null, true);
            }

            char q = s[_i++];
            Assert.True(q is '"' or '\'');
            var sb = new StringBuilder();
            while (s[_i] != q)
            {
                char c = s[_i++];
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                char e = s[_i++];
                switch (e)
                {
                    case 'u':
                        sb.Append((char)Convert.ToInt32(s.Substring(_i, 4), 16));
                        _i += 4;
                        break;
                    case 'n':
                        sb.Append('\n');
                        break;
                    default:
                        sb.Append(e);
                        break;
                }
            }

            _i++;
            return (sb.ToString(), false);
        }
    }

    public static DomExceptionKind KindOf(string wptName) => wptName switch
    {
        "INVALID_CHARACTER_ERR" => DomExceptionKind.InvalidCharacterError,
        "NAMESPACE_ERR" => DomExceptionKind.NamespaceError,
        _ => throw new InvalidOperationException(wptName),
    };
}

/// <summary>
/// The WPT <c>dom/nodes</c> pages on names and namespaces, vendored in <c>testdata/wpt/dom-nodes</c> and translated by file:
/// <c>Document-createElementNS</c> (whose table is read from the vendored <c>.js</c> file), <c>DOMImplementation-createDocument</c>,
/// <c>DOMImplementation-createHTMLDocument</c>, <c>DOMImplementation-createDocumentType</c>, <c>attributes.html</c>, <c>Attr-prefix</c>,
/// <c>Element-removeAttributeNS</c>, <c>Element-setAttributeNodeNS</c>, <c>Document-createAttribute</c> and <c>Node-lookupNamespaceURI</c>.
/// What is not translated, and why, is listed in <c>docs/dom-node-model.md</c>.
/// </summary>
public class WptDomNamespaceTests
{
    private static readonly List<WptNodes.Vector> s_createElementNsTable = WptNodes.ReadVectors("Document-createElementNS.js", "createElementNS_tests = [", "\n]");

    private static readonly WptNodes.Vector[] s_extra =
    [
        new("", "", false, "INVALID_CHARACTER_ERR"),
        new(null, "", false, "INVALID_CHARACTER_ERR"),
        new("http://example.com/", null, false, null),
        new("http://example.com/", "", false, "INVALID_CHARACTER_ERR"),
        new("/", null, false, null),
        new("/", "", false, "INVALID_CHARACTER_ERR"),
        new(WptNodes.Xml, null, false, null),
        new(WptNodes.Xml, "", false, "INVALID_CHARACTER_ERR"),
        new(WptNodes.XmlnsNs, null, false, "NAMESPACE_ERR"),
        new(WptNodes.XmlnsNs, "", false, "INVALID_CHARACTER_ERR"),
        new("foo:", null, false, null),
        new("foo:", "", false, "INVALID_CHARACTER_ERR"),
    ];

    public static IEnumerable<object[]> ElementNsRows()
    {
        foreach (WptNodes.Vector v in s_createElementNsTable.Concat(s_extra))
        {
            yield return [v];
        }
    }

    // The page runs every row in an HTML document, an XML document and an XHTML document.
    private static MutableDocument DocumentOf(string kind) => kind switch
    {
        "html" => WptNodes.Html(),
        "xml" => MutableDocument.ImplementationCreateDocument(null, null),
        _ => MutableDocument.ImplementationCreateDocument(WptNodes.XhtmlNs, "html"),
    };

    [Fact]
    public void The_vendored_createElementNS_table_was_read_whole()
    {
        Assert.True(s_createElementNsTable.Count > 150, "rows: " + s_createElementNsTable.Count);
    }

    [Theory]
    [MemberData(nameof(ElementNsRows))]
    public void CreateElementNS_in_html_xml_and_xhtml_documents(WptNodes.Vector v)
    {
        foreach (string kind in new[] { "html", "xml", "xhtml" })
        {
            MutableDocument d = DocumentOf(kind);
            // String(null) and String(undefined) are the qualified names "null" and "undefined".
            string q = v.Name ?? (v.NameUndefined ? "undefined" : "null");
            if (v.Exception is not null)
            {
                WptNodes.Throws(WptNodes.KindOf(v.Exception), () => d.CreateElementNS(v.Ns, q));
                continue;
            }

            MutableNode e = d.CreateElementNS(v.Ns, q);
            Assert.False(e.IsNull);
            Assert.Equal(1, e.NodeType);
            Assert.Null(e.NodeValue);
            Assert.Same(d, e.Document);
            string?[] names = q.Contains(':') ? [q[..q.IndexOf(':')], q[(q.IndexOf(':') + 1)..]] : [null, q];
            Assert.Equal(names[0], e.Prefix);
            Assert.Equal(names[1], e.LocalName);
            Assert.Equal(q, e.TagName);
            Assert.Equal(q, e.NodeName);
            Assert.Equal(string.IsNullOrEmpty(v.Ns) ? null : v.Ns, e.NamespaceUri);
        }
    }

    // ---- DOMImplementation.createDocument ----

    private static readonly (string? Ns, string? Q, bool QUndef, string? Exc)[] s_docRows = BuildDocRows();

    private static (string?, string?, bool, string?)[] BuildDocRows()
    {
        var rows = new List<(string?, string?, bool, string?)>();
        foreach (WptNodes.Vector v in s_createElementNsTable)
        {
            rows.Add((v.Ns, v.Name, v.NameUndefined, v.Exception));
        }

        rows.AddRange([
            (null, "", false, null),
            ("http://example.com/", null, false, null),
            ("http://example.com/", "", false, null),
            ("/", null, false, null),
            ("/", "", false, null),
            (WptNodes.Xml, null, false, null),
            (WptNodes.Xml, "", false, null),
            (WptNodes.XmlnsNs, null, false, null),
            (WptNodes.XmlnsNs, "", false, null),
            ("foo:", null, false, null),
            ("foo:", "", false, null),
            (WptNodes.XhtmlNs, "", false, null),
            (WptNodes.SvgNs, "", false, null),
            (WptNodes.MathNs, "", false, null),
            (null, "html", false, null),
            (null, "svg", false, null),
            (null, "math", false, null),
        ]);
        return [.. rows];
    }

    public static IEnumerable<object[]> DocRows() => Enumerable.Range(0, s_docRows.Length).Select(i => new object[] { i });

    [Theory]
    [MemberData(nameof(DocRows))]
    public void CreateDocument_makes_an_XML_document_with_the_element_and_metadata(int row)
    {
        (string? ns, string? q, bool undef, string? exc) = s_docRows[row];
        // The qualified name is [LegacyNullToEmptyString]: null means no element, undefined is the string "undefined".
        string? qualified = q ?? (undef ? "undefined" : null);
        if (exc is not null)
        {
            WptNodes.Throws(WptNodes.KindOf(exc), () => MutableDocument.ImplementationCreateDocument(ns, qualified));
            return;
        }

        MutableDocument doc = MutableDocument.ImplementationCreateDocument(ns, qualified);
        Assert.Equal(9, doc.Root.NodeType);
        Assert.Equal("#document", doc.Root.NodeName);
        Assert.Null(doc.Root.NodeValue);
        Assert.True(doc.IsXmlDocument);
        bool omit = string.IsNullOrEmpty(qualified);
        if (omit)
        {
            Assert.True(doc.DocumentElement.IsNull);
        }
        else
        {
            MutableNode element = doc.DocumentElement;
            Assert.Equal(1, element.NodeType);
            Assert.Same(doc, element.Document);
            string?[] names = qualified!.Contains(':') ? [qualified[..qualified.IndexOf(':')], qualified[(qualified.IndexOf(':') + 1)..]] : [null, qualified];
            Assert.Equal(names[0], element.Prefix);
            Assert.Equal(names[1], element.LocalName);
            Assert.Equal(string.IsNullOrEmpty(ns) ? null : ns, element.NamespaceUri);
        }

        Assert.True(doc.Doctype.IsNull);
        Assert.Equal(omit ? 0 : 1, doc.Root.Children.Count());
        Assert.Equal("CSS1Compat", doc.CompatMode);
        Assert.Equal(ns == WptNodes.XhtmlNs ? "application/xhtml+xml" : ns == WptNodes.SvgNs ? "image/svg+xml" : "application/xml", doc.ContentType);
        Assert.Equal("DIV", doc.CreateElementDom("DIV").LocalName);
    }

    [Fact]
    public void CreateDocument_takes_the_doctype_and_the_doctype_leaves_where_it_was()
    {
        MutableDocument impl = WptNodes.Html();
        MutableNode doctype = impl.CreateDocumentType("foo", "", "");
        MutableDocument doc = MutableDocument.ImplementationCreateDocument(null, null, doctype);
        Assert.False(doc.Doctype.IsNull);
        Assert.Equal("foo", doc.Doctype.NodeName);
        Assert.Same(doc, doc.Doctype.Document);
        Assert.Single(doc.Root.Children);

        // document.doctype passed in: the doctype of the page moves to the new document (pre-insert adopts it).
        MutableDocument page = WptNodes.Html();
        MutableNode pageDoctype = page.Doctype;
        Assert.False(pageDoctype.IsNull);
        MutableDocument doc2 = MutableDocument.ImplementationCreateDocument(null, null, pageDoctype);
        Assert.Equal("html", doc2.Doctype.NodeName);
        Assert.True(page.Doctype.IsNull);

        // A doctype with an element: the doctype comes first.
        MutableNode dt = impl.CreateDocumentType("html", "-//W3C//DTD XHTML 1.0 Transitional//EN", "http://www.w3.org/TR/xhtml1/DTD/xhtml1-transitional.dtd");
        MutableDocument doc3 = MutableDocument.ImplementationCreateDocument(WptNodes.XhtmlNs, "html", dt);
        Assert.Equal(["#document-doctype", "html"], doc3.Root.Children.Select(c => c.NodeType == 10 ? "#document-doctype" : c.TagName).ToArray());
        Assert.Equal("-//W3C//DTD XHTML 1.0 Transitional//EN", doc3.Doctype.PublicId);
    }

    [Fact]
    public void CreateDocument_keeps_the_case_of_element_names_it_creates()
    {
        MutableDocument doc = MutableDocument.ImplementationCreateDocument(null, null);
        Assert.Equal("DIV", doc.CreateElementDom("DIV").LocalName);
        Assert.Equal("DIV", doc.CreateElementDom("DIV").TagName);
        Assert.Null(doc.CreateElementDom("DIV").NamespaceUri);
        MutableDocument xhtml = MutableDocument.ImplementationCreateDocument(WptNodes.XhtmlNs, "html");
        Assert.Equal(WptNodes.XhtmlNs, xhtml.CreateElementDom("div").NamespaceUri);
    }

    // ---- DOMImplementation.createHTMLDocument ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("test")]
    [InlineData("a < b")]
    public void CreateHTMLDocument_builds_the_basic_tree(string? title)
    {
        MutableDocument doc = MutableDocument.CreateHtmlDocument(title);
        Assert.Equal(2, doc.Root.Children.Count());
        MutableNode doctype = doc.Doctype;
        Assert.Equal(10, doctype.NodeType);
        Assert.Equal("html", doctype.NodeName);
        Assert.Equal("", doctype.PublicId);
        Assert.Equal("", doctype.SystemId);
        MutableNode html = doc.DocumentElement;
        Assert.Equal(2, html.Children.Count());
        Assert.Equal("html", html.LocalName);
        Assert.Equal("HTML", html.TagName);
        MutableNode head = html.FirstChild;
        Assert.Equal("head", head.LocalName);
        if (title is not null)
        {
            Assert.Single(head.Children);
            MutableNode t = head.FirstChild;
            Assert.Equal("title", t.LocalName);
            Assert.Equal("TITLE", t.TagName);
            Assert.Single(t.Children);
            Assert.Equal(title, t.FirstChild.Data);
        }
        else
        {
            Assert.Empty(head.Children);
        }

        MutableNode body = html.LastChild;
        Assert.Equal("BODY", body.TagName);
        Assert.Empty(body.Children);
        Assert.Equal("CSS1Compat", doc.CompatMode);
        Assert.Equal("text/html", doc.ContentType);
        Assert.False(doc.IsXmlDocument);
        Assert.Equal("div", doc.CreateElementDom("DIV").LocalName);
        // The snapshot is the same tree.
        Document snap = doc.Snapshot().Document;
        Assert.Equal(NodeKind.DocumentType, snap.Root.FirstChild.Kind);
        Assert.Equal("html", snap.DocumentElement.LocalName);
        Assert.Equal("", snap.Root.FirstChild.PublicId);
    }

    // ---- DOMImplementation.createDocumentType ----

    [Fact]
    public void CreateDocumentType_rows_of_the_page()
    {
        List<string?[]> rows = WptNodes.ReadTable("DOMImplementation-createDocumentType.html", "var tests = [", "\n  ]");
        Assert.True(rows.Count > 70, "rows: " + rows.Count);
        MutableDocument doc = MutableDocument.CreateHtmlDocument("title");
        foreach (string?[] row in rows)
        {
            string label = string.Join(" | ", row);
            if (row[3] is not null)
            {
                WptNodes.Throws(WptNodes.KindOf(row[3]!), () => doc.CreateDocumentType(row[0]!, row[1]!, row[2]!));
                continue;
            }

            MutableNode dt = doc.CreateDocumentType(row[0]!, row[1]!, row[2]!);
            Assert.True(dt.NodeType == 10, label);
            Assert.Equal(row[0], dt.NodeName);
            Assert.Equal(row[1], dt.PublicId);
            Assert.Equal(row[2], dt.SystemId);
            Assert.Same(doc, dt.Document);
            Assert.True(dt.IsSameNode(dt));
        }
    }

    [Fact]
    public void CreateDocumentType_validates_the_name_and_keeps_the_identifiers()
    {
        MutableDocument d = WptNodes.Html();
        foreach (string bad in new[] { "a b", "a\tb", "a\nb", "a>b", "a\0b", "a\fb", "a\rb" })
        {
            WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => d.CreateDocumentType(bad, "", ""));
        }

        // The empty string, and names that were once rejected, are valid doctype names.
        foreach (string ok in new[] { "", "foo", "1foo", ":foo", "foo:", "a:b:c", "f<oo", "foo\u00b7", "}foo" })
        {
            MutableNode dt = d.CreateDocumentType(ok, "pub", "sys");
            Assert.Equal(10, dt.NodeType);
            Assert.Equal(ok, dt.NodeName);
            Assert.Equal("pub", dt.PublicId);
            Assert.Equal("sys", dt.SystemId);
            Assert.Same(d, dt.Document);
            Assert.True(dt.Parent.IsNull);
        }
    }

    // ---- attributes.html ----

    private static MutableNode El(MutableDocument d, string name) => d.CreateElementDom(name);

    private static readonly string[] s_validNames = ["x", "X", ":", "a:0", "invalid^Name", "\\", "'", "\"", "0", "0:a", ":a", "x:y:x", "~"];

    [Fact]
    public void ToggleAttribute_rejects_the_empty_name_and_lower_cases_html_names()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "foo");
        foreach (bool? force in new bool?[] { true, null, false })
        {
            WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => el.ToggleAttribute("", force));
        }

        MutableNode div = El(d, "div");
        Assert.True(div.ToggleAttribute("ALIGN"));
        Assert.False(div.HasAttributeNS("", "ALIGN"));
        Assert.True(div.HasAttributeNS("", "align"));
        Assert.True(div.HasAttribute("align"));
        Assert.False(div.ToggleAttribute("ALIGN"));
        Assert.False(div.HasAttribute("align"));
        Assert.True(div.ToggleAttribute("CHEEseCaKe"));
        Assert.True(div.HasAttributeNS("", "cheesecake"));

        foreach (string name in new[] { "xmlns", "xmlns:a", "xmlnsx", "xmlns0" })
        {
            Assert.True(el.ToggleAttribute(name));
            Assert.True(el.HasAttribute(name));
        }

        MutableNode e2 = El(d, "foo");
        foreach (string name in s_validNames)
        {
            Assert.True(e2.ToggleAttribute(name));
            Assert.True(e2.HasAttribute(name));
            Assert.False(e2.ToggleAttribute(name));
            Assert.False(e2.HasAttribute(name));
            Assert.True(e2.ToggleAttribute(name, true));
            Assert.True(e2.ToggleAttribute(name, true));
            Assert.True(e2.HasAttribute(name));
            Assert.False(e2.ToggleAttribute(name, false));
            Assert.False(e2.HasAttribute(name));
        }
    }

    [Fact]
    public void ToggleAttribute_keeps_the_order_and_finds_by_qualified_name()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "foo");
        el.ToggleAttribute("a");
        el.ToggleAttribute("b");
        el.SetAttribute("a", "thing");
        el.ToggleAttribute("c");
        WptNodes.AttributesAre(el, ("a", "thing", null), ("b", "", null), ("c", "", null));

        MutableNode baz = El(d, "baz");
        baz.SetAttributeNS("ab", "attr", "fail");
        baz.SetAttributeNS("kl", "attr", "pass");
        baz.ToggleAttribute("attr");
        WptNodes.AttributesAre(baz, ("attr", "pass", "kl"));

        MutableNode e3 = El(d, "baz");
        e3.SetAttributeNS("foo", "foo:bar", "1");
        e3.SetAttributeNS("foo", "foo:bat", "2");
        Assert.Equal("1", e3.GetAttribute("foo:bar"));
        Assert.Equal("2", e3.GetAttribute("foo:bat"));
        WptNodes.AttrIs(e3.AttributeNodeAt(0), "1", "bar", "foo", "foo", "foo:bar");
        e3.ToggleAttribute("foo:bar");
        Assert.False(e3.HasAttribute("foo:bar"));
        WptNodes.AttrIs(e3.AttributeNodeAt(0), "2", "bat", "foo", "foo", "foo:bat");

        MutableNode styled = El(d, "foo");
        styled.SetAttribute("style", "color: red; background-color: green");
        Assert.False(styled.ToggleAttribute("style"));
    }

    [Fact]
    public void SetAttribute_follows_the_qualified_name_rules()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "foo");
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => el.SetAttribute("", "test"));

        MutableNode div = El(d, "div");
        div.SetAttribute("ALIGN", "left");
        Assert.Null(div.GetAttributeNS("", "ALIGN"));
        Assert.Equal("left", div.GetAttributeNS("", "align"));
        Assert.Equal("left", div.GetAttribute("align"));
        div.SetAttribute("CHEEseCaKe", "tasty");
        Assert.Equal("tasty", div.GetAttributeNS("", "cheesecake"));

        foreach (string name in new[] { "xmlns", "xmlns:a", "xmlnsx", "xmlns0" })
        {
            el.SetAttribute(name, "success");
        }

        foreach (string name in s_validNames)
        {
            el.SetAttribute(name, "test");
            Assert.Equal("test", el.GetAttribute(name));
        }

        MutableNode order = El(d, "foo");
        order.SetAttribute("a", "1");
        order.SetAttribute("b", "2");
        order.SetAttribute("a", "3");
        order.SetAttribute("c", "4");
        WptNodes.AttributesAre(order, ("a", "3", null), ("b", "2", null), ("c", "4", null));

        MutableNode baz = El(d, "baz");
        baz.SetAttributeNS("ab", "attr", "fail");
        baz.SetAttributeNS("kl", "attr", "pass");
        baz.SetAttribute("attr", "pass");
        WptNodes.AttributesAre(baz, ("attr", "pass", "ab"), ("attr", "pass", "kl"));

        MutableNode q = El(d, "baz");
        q.SetAttributeNS("foo", "foo:bar", "1");
        Assert.Equal("1", q.GetAttribute("foo:bar"));
        WptNodes.AttrIs(q.AttributeNodeAt(0), "1", "bar", "foo", "foo", "foo:bar");
        q.SetAttribute("foo:bar", "2");
        Assert.Equal("2", q.GetAttribute("foo:bar"));
        WptNodes.AttrIs(q.AttributeNodeAt(0), "2", "bar", "foo", "foo", "foo:bar");
    }

    [Fact]
    public void SetAttributeNS_validates_and_extracts()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "foo");
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => el.SetAttributeNS("a", "", "fail"));
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => el.SetAttributeNS("a", "b:", "fail"));
        el.SetAttributeNS(null, "aa", "bb");
        el.SetAttributeNS("", "xx", "bb");
        WptNodes.AttributesAre(el, ("aa", "bb", null), ("xx", "bb", null));

        WptNodes.Throws(DomExceptionKind.NamespaceError, () => el.SetAttributeNS("", "aa:bb", "fail"));
        WptNodes.Throws(DomExceptionKind.NamespaceError, () => el.SetAttributeNS(null, "aa:bb", "fail"));
        WptNodes.Throws(DomExceptionKind.NamespaceError, () => el.SetAttributeNS("a", "xml:bb", "fail"));
        el.SetAttributeNS(WptNodes.Xml, "a:bb", "pass");
        Assert.Equal(3, el.AttributeCount);
        WptNodes.AttrIs(el.AttributeNodeAt(2), "pass", "bb", WptNodes.Xml, "a", "a:bb");

        MutableNode e2 = El(d, "foo");
        WptNodes.Throws(DomExceptionKind.NamespaceError, () => e2.SetAttributeNS("a", "xmlns:bb", "fail"));
        WptNodes.Throws(DomExceptionKind.NamespaceError, () => e2.SetAttributeNS("a", "xmlns", "fail"));
        e2.SetAttributeNS("ns", "a:xmlns", "pass");
        Assert.Equal(1, e2.AttributeCount);
        WptNodes.AttrIs(e2.AttributeNodeAt(0), "pass", "xmlns", "ns", "a", "a:xmlns");

        MutableNode e3 = El(d, "foo");
        WptNodes.Throws(DomExceptionKind.NamespaceError, () => e3.SetAttributeNS(WptNodes.XmlnsNs, "a:xmlns", "fail"));
        WptNodes.Throws(DomExceptionKind.NamespaceError, () => e3.SetAttributeNS(WptNodes.XmlnsNs, "b:foo", "fail"));
        e3.SetAttributeNS(WptNodes.XmlnsNs, "xmlns:a", "pass");
        Assert.Equal(1, e3.AttributeCount);
        WptNodes.AttrIs(e3.AttributeNodeAt(0), "pass", "a", WptNodes.XmlnsNs, "xmlns", "xmlns:a");
        MutableNode e4 = El(d, "foo");
        e4.SetAttributeNS(WptNodes.XmlnsNs, "xmlns", "pass");
        WptNodes.AttrIs(e4.AttributeNodeAt(0), "pass", "xmlns", WptNodes.XmlnsNs, null, "xmlns");

        MutableNode e5 = El(d, "foo");
        e5.SetAttributeNS("a", "foo:bar", "X");
        WptNodes.AttrIs(e5.AttributeNodeAt(0), "X", "bar", "a", "foo", "foo:bar");
        e5.SetAttributeNS("a", "quux:bar", "Y");
        Assert.Equal(1, e5.AttributeCount);
        WptNodes.AttrIs(e5.AttributeNodeAt(0), "Y", "bar", "a", "foo", "foo:bar");
        e5.RemoveAttributeNS("a", "bar");
        Assert.Equal(0, e5.AttributeCount);
    }

    [Fact]
    public void Attribute_lookups_by_namespace_and_name()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "div");
        Assert.False(el.HasAttribute("bar"));
        Assert.False(el.HasAttributeNS(null, "bar"));
        Assert.Null(el.GetAttribute("bar"));
        Assert.Null(el.GetAttributeNS("", "bar"));

        el.SetAttributeNS("ab", "attr", "t1");
        el.SetAttributeNS("kl", "attr", "t2");
        Assert.True(el.HasAttribute("attr"));
        Assert.Equal("t1", el.GetAttribute("attr"));
        Assert.Equal("t1", el.GetAttributeNS("ab", "attr"));
        Assert.Equal("t2", el.GetAttributeNS("kl", "attr"));
        Assert.Null(el.GetAttributeNS(null, "attr"));

        MutableNode styled = El(d, "div");
        styled.SetAttribute("style", "color:#fff;");
        Assert.Equal("color:#fff;", styled.GetAttributeNS(null, "style"));

        MutableNode upper = El(d, "div");
        upper.SetAttributeNS("", "ALIGN", "left");
        Assert.False(upper.HasAttribute("ALIGN"));
        Assert.False(upper.HasAttribute("align"));
        Assert.True(upper.HasAttributeNS(null, "ALIGN"));
        Assert.False(upper.HasAttributeNS(null, "align"));
        Assert.Null(upper.GetAttribute("ALIGN"));
        Assert.Equal("left", upper.GetAttributeNS("", "ALIGN"));
        upper.RemoveAttributeNS("", "ALIGN");
        Assert.Equal(0, upper.AttributeCount);

        MutableNode both = Append(WptNodes.Body(d), El(d, "div"));
        both.SetAttributeNS("", "align", "left");
        both.SetAttributeNS("xx", "align", "right");
        both.SetAttributeNS("", "foo", "left");
        both.SetAttributeNS("xx", "foo", "right");
        Assert.Equal("left", both.GetAttribute("align"));
        Assert.Equal("left", both.GetAttribute("foo"));
        Assert.Equal("right", both.GetAttributeNS("xx", "align"));
        Assert.Equal("left", both.GetAttributeNS(null, "foo"));

        MutableNode later = El(d, "div");
        later.SetAttributeNS("xx", "align", "right");
        later.SetAttributeNS("", "align", "left");
        Assert.Equal("right", later.GetAttribute("align"));
        Assert.Equal("left", later.GetAttributeNS("", "align"));

        MutableNode foreign = d.CreateElementNS("http://www.example.com", "foo");
        foreign.SetAttribute("A", "test");
        Assert.True(foreign.HasAttribute("A"));
        Assert.True(foreign.HasAttributeNS("", "A"));
        Assert.False(foreign.HasAttributeNS("foo", "A"));
        Assert.Equal("test", foreign.GetAttributeNS(null, "A"));

        MutableNode colon = El(d, "div");
        colon.SetAttribute("pre:fix", "value 1");
        colon.SetAttribute("fix", "value 2");
        MutableAttrNode prefixed = colon.AttributeNodeAt(0);
        Assert.Equal("pre:fix", prefixed.LocalName);
        Assert.Null(prefixed.NamespaceUri);
        MutableAttrNode unprefixed = colon.AttributeNodeAt(1);
        colon.RemoveAttributeNS(null, "pre:fix");
        Assert.Equal(unprefixed, colon.AttributeNodeAt(0));
    }

    private static MutableNode Append(MutableNode parent, MutableNode child) => parent.AppendChild(child);

    [Fact]
    public void Attributes_work_in_fragments_and_values_are_not_parsed()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode frag = d.CreateDocumentFragment();
        MutableNode n = El(d, "newElement");
        n.SetAttribute("newdomestic", "Yes");
        frag.AppendChild(n);
        WptNodes.AttrIs(frag.FirstChild.AttributeNodeAt(0), "Yes", "newdomestic", null, null, "newdomestic");

        MutableNode el = El(d, "foo");
        el.SetAttribute("x", "y");
        MutableAttrNode attr = el.AttributeNodeAt(0);
        attr.Value = "Y&lt;";
        WptNodes.AttrIs(attr, "Y&lt;", "x", null, null, "x");
        Assert.Equal("Y&lt;", el.GetAttribute("x"));
    }

    [Fact]
    public void Parsed_attributes_have_nodes_with_the_names_the_page_expects()
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><span id=\"test1\"></span><span class=\"&amp;&lt;&gt;foo\"></span>");
        MutableNode body = WptNodes.Body(d);
        WptNodes.AttrIs(body.FirstChild.AttributeNodeAt(0), "test1", "id", null, null, "id");
        WptNodes.AttrIs(body.LastChild.AttributeNodeAt(0), "&<>foo", "class", null, null, "class");
    }

    [Fact]
    public void An_attribute_loses_its_owner_when_removed_and_keeps_its_value()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "div");
        el.SetAttribute("foo", "bar");
        MutableAttrNode attr = el.AttributeNodeAt(0);
        Assert.Equal(el, attr.OwnerElement);
        el.RemoveAttribute("foo");
        Assert.True(attr.OwnerElement.IsNull);
        Assert.Equal("bar", attr.Value);
        Assert.Equal("foo", attr.Name);
        // A detached attribute takes a new value without an element.
        attr.Value = "baz";
        Assert.Equal("baz", attr.Value);
    }

    [Fact]
    public void GetAttributeNode_and_SetAttributeNode_keep_identity()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "div");
        el.SetAttribute("foo", "bar");
        MutableAttrNode attr = el.AttributeNodeAt(0);
        Assert.Equal(attr, el.GetAttributeNode("foo"));
        Assert.Equal(attr, el.GetAttributeNodeNS("", "foo"));
        el.SetAttributeNS("x", "foo2", "bar2");
        Assert.Equal(el.AttributeNodeAt(1), el.GetAttributeNodeNS("x", "foo2"));

        el.RemoveAttribute("foo");
        MutableNode el2 = El(d, "div");
        Assert.True(el2.SetAttributeNode(attr).IsNull);
        Assert.Equal(attr, el2.GetAttributeNode("foo"));
        Assert.Equal(attr, el2.AttributeNodeAt(0));
        Assert.Equal(el2, attr.OwnerElement);
        Assert.Equal("bar", attr.Value);

        MutableNode el3 = El(d, "div");
        el2.RemoveAttribute("foo");
        el3.SetAttribute("foo", "baz");
        MutableAttrNode replaced = el3.GetAttributeNode("foo");
        Assert.Equal(replaced, el3.SetAttributeNode(attr));
        Assert.Equal("bar", el3.GetAttribute("foo"));
        Assert.True(replaced.OwnerElement.IsNull);
        Assert.Equal("baz", replaced.Value);
    }

    [Fact]
    public void An_attribute_node_survives_value_changes_and_is_the_same_handle()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "div");
        el.SetAttribute("a", "1");
        MutableAttrNode a = el.GetAttributeNode("a");
        el.SetAttribute("a", "2");
        Assert.Equal("2", a.Value);
        Assert.Equal(a, el.GetAttributeNode("a"));
        a.Value = "3";
        Assert.Equal("3", el.GetAttribute("a"));
        // Rows move when others are added and removed; the node follows its attribute.
        for (int i = 0; i < 30; i++)
        {
            el.SetAttribute("x" + i, "v");
        }

        for (int i = 0; i < 29; i++)
        {
            el.RemoveAttribute("x" + i);
        }

        el.SetAttribute("a", "4");
        Assert.Equal("4", a.Value);
        Assert.Equal(el, a.OwnerElement);
    }

    [Fact]
    public void SetAttributeNode_tells_attributes_of_different_namespaces_apart()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "div");
        MutableAttrNode attr1 = d.CreateAttributeNS("ns1", "p1:name");
        attr1.Value = "value1";
        MutableAttrNode attr2 = d.CreateAttributeNS("ns2", "p2:name");
        attr2.Value = "value2";
        el.SetAttributeNode(attr1);
        el.SetAttributeNode(attr2);
        Assert.Equal("value1", el.GetAttributeNodeNS("ns1", "name").Value);
        Assert.Equal("value2", el.GetAttributeNodeNS("ns2", "name").Value);

        MutableNode e2 = El(d, "div");
        MutableAttrNode a1 = d.CreateAttributeNS("ns1", "p1:name");
        a1.Value = "value1";
        MutableAttrNode a2 = d.CreateAttributeNS("ns1", "p1:NAME");
        a2.Value = "VALUE2";
        e2.SetAttributeNode(a1);
        e2.SetAttributeNode(a2);
        Assert.Equal("value1", e2.GetAttributeNodeNS("ns1", "name").Value);
        Assert.Equal("VALUE2", e2.GetAttributeNodeNS("ns1", "NAME").Value);

        MutableNode e3 = El(d, "div");
        MutableAttrNode f1 = d.CreateAttributeNS("ns1", "FOOBAR");
        MutableAttrNode f2 = d.CreateAttributeNS("ns1", "FOOBAR");
        Assert.True(e3.SetAttributeNode(f1).IsNull);
        Assert.Equal(e3, f1.OwnerElement);
        Assert.True(f2.OwnerElement.IsNull);
        Assert.Equal(f1, e3.SetAttributeNode(f2));
        Assert.True(f1.OwnerElement.IsNull);
        Assert.Equal(e3, f2.OwnerElement);

        MutableNode e4 = El(d, "div");
        MutableAttrNode g1 = d.CreateAttributeNS("ns1", "foobar");
        MutableAttrNode g2 = d.CreateAttributeNS("ns1", "FOOBAR");
        Assert.True(e4.SetAttributeNode(g1).IsNull);
        Assert.True(e4.SetAttributeNode(g2).IsNull);
        Assert.Equal(e4, g1.OwnerElement);
        Assert.Equal(e4, g2.OwnerElement);
    }

    [Fact]
    public void SetAttributeNode_moves_an_attribute_between_elements_and_refuses_one_in_use()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode a = El(d, "div");
        a.SetAttributeNS("x", "foo", "bar");
        MutableAttrNode node = a.GetAttributeNodeNS("x", "foo");
        MutableNode b = El(d, "div");
        WptNodes.Throws(DomExceptionKind.InUseAttributeError, () => b.SetAttributeNode(node));
        Assert.Equal(a, node.OwnerElement);
        Assert.Equal("bar", a.GetAttributeNS("x", "foo"));
        a.RemoveAttributeNode(node);
        b.SetAttributeNS("x", "foo", "baz");
        MutableAttrNode old = b.SetAttributeNode(node);
        Assert.Equal("baz", old.Value);
        Assert.Equal("bar", b.GetAttributeNS("x", "foo"));
        Assert.Equal(b, node.OwnerElement);

        // Removing an attribute that is not in the element.
        WptNodes.Throws(DomExceptionKind.NotFoundError, () => a.RemoveAttributeNode(node));
        // Setting a node that is already in the element changes nothing and returns it.
        Assert.Equal(node, b.SetAttributeNode(node));
    }

    [Fact]
    public void Attr_prefix_of_parsed_attributes()
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><div id=\"test\" xml:lang=\"value with prefix\" class=\"value without prefix\"></div>"
            + "<svg><g xlink:href=\"value with prefix\" class=\"value without prefix\"/></svg>"
            + "<math xml:lang=\"value with prefix\" class=\"value without prefix\"></math>");
        MutableNode body = WptNodes.Body(d);
        MutableNode div = body.FirstChild;
        WptNodes.AttrIs(div.GetAttributeNodeNS(null, "xml:lang"), "value with prefix", "xml:lang", null, null, "xml:lang");
        WptNodes.AttrIs(div.GetAttributeNodeNS(null, "class"), "value without prefix", "class", null, null, "class");
        MutableNode g = body.Children.ElementAt(1).FirstChild;
        Assert.Equal("g", g.LocalName);
        WptNodes.AttrIs(g.GetAttributeNodeNS(WptNodes.XLinkNs, "href"), "value with prefix", "href", WptNodes.XLinkNs, "xlink", "xlink:href");
        WptNodes.AttrIs(g.GetAttributeNodeNS(null, "class"), "value without prefix", "class", null, null, "class");
        MutableNode math = body.Children.ElementAt(2);
        WptNodes.AttrIs(math.GetAttributeNodeNS(WptNodes.Xml, "lang"), "value with prefix", "lang", WptNodes.Xml, "xml", "xml:lang");
    }

    [Fact]
    public void RemoveAttributeNS_takes_a_local_name()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode el = El(d, "foo");
        el.SetAttributeNS(WptNodes.Xml, "a:bb", "pass");
        WptNodes.AttrIs(el.AttributeNodeAt(0), "pass", "bb", WptNodes.Xml, "a", "a:bb");
        el.RemoveAttributeNS(WptNodes.Xml, "a:bb");
        Assert.Equal(1, el.AttributeCount);
        WptNodes.AttrIs(el.AttributeNodeAt(0), "pass", "bb", WptNodes.Xml, "a", "a:bb");
        Assert.True(el.RemoveAttributeNS(WptNodes.Xml, "bb"));
        Assert.Equal(0, el.AttributeCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Replacing_an_attribute_prefix_keeps_the_name_lookup_order(bool namespacedFirst)
    {
        MutableDocument d = WptNodes.Html();
        MutableNode element = El(d, "div");
        if (namespacedFirst)
        {
            element.SetAttributeNS("urn:test", "p:id", "namespaced");
        }

        element.SetAttributeNS(null, "id", "plain");
        if (!namespacedFirst)
        {
            element.SetAttributeNS("urn:test", "p:id", "namespaced");
        }

        MutableAttrNode replacement = d.CreateAttributeNS("urn:test", "id");
        replacement.Value = "replacement";
        element.SetAttributeNode(replacement);
        Assert.Null(element.GetAttribute("p:id"));
        Assert.False(element.HasAttribute("p:id"));
        Assert.Equal(namespacedFirst ? "replacement" : "plain", element.GetAttribute("id"));
        Assert.Equal("plain", element.GetAttributeNS(null, "id"));
        Assert.Equal("replacement", element.GetAttributeNS("urn:test", "id"));
        element.RemoveAttributeNS("urn:test", "id");
        Assert.Equal("plain", element.GetAttribute("id"));
    }

    [Fact]
    public void Replacing_an_attribute_prefix_preserves_other_attributes_with_the_old_qualified_name()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode element = El(d, "div");
        element.SetAttributeNS("urn:test", "p:id", "namespaced");
        MutableAttrNode attribute = d.CreateAttribute("p:id");
        attribute.Value = "plain";
        element.SetAttributeNode(attribute);
        MutableAttrNode replacement = d.CreateAttributeNS("urn:test", "q:id");
        replacement.Value = "replacement";
        element.SetAttributeNode(replacement);
        Assert.Equal("plain", element.GetAttribute("p:id"));
        Assert.Equal(attribute, element.GetAttributeNode("p:id"));
        Assert.Equal("replacement", element.GetAttribute("q:id"));
        element.RemoveAttribute("q:id");
        Assert.Equal("plain", element.GetAttribute("p:id"));
        Assert.Null(element.GetAttribute("q:id"));
    }

    [Fact]
    public void CreateAttribute_validates_and_folds_case_in_html_documents_only()
    {
        MutableDocument html = WptNodes.Html();
        MutableDocument xml = MutableDocument.ImplementationCreateDocument(null, null);
        foreach (MutableDocument d in new[] { html, xml })
        {
            WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => d.CreateAttribute(""));
        }

        foreach (string name in s_validNames.Concat(["title", "TITLE", "null", "undefined"]))
        {
            MutableAttrNode h = html.CreateAttribute(name);
            WptNodes.AttrIs(h, "", name.ToLowerInvariant(), null, null, name.ToLowerInvariant());
            Assert.True(h.OwnerElement.IsNull);
            MutableAttrNode x = xml.CreateAttribute(name);
            WptNodes.AttrIs(x, "", name, null, null, name);
        }
    }

    [Fact]
    public void CreateAttributeNS_validates_like_setAttributeNS()
    {
        MutableDocument d = WptNodes.Html();
        WptNodes.Throws(DomExceptionKind.NamespaceError, () => d.CreateAttributeNS(null, "a:b"));
        WptNodes.Throws(DomExceptionKind.InvalidCharacterError, () => d.CreateAttributeNS("a", "b="));
        MutableAttrNode a = d.CreateAttributeNS(WptNodes.XLinkNs, "xlink:href");
        WptNodes.AttrIs(a, "", "href", WptNodes.XLinkNs, "xlink", "xlink:href");
        MutableAttrNode b = d.CreateAttributeNS(WptNodes.XLinkNs, "foo:href");
        WptNodes.AttrIs(b, "", "href", WptNodes.XLinkNs, "foo", "foo:href");
    }

    // ---- Node-lookupNamespaceURI.html ----

    [Fact]
    public void LookupNamespaceURI_and_IsDefaultNamespace()
    {
        MutableDocument d = WptNodes.Html();
        MutableNode frag = d.CreateDocumentFragment();
        foreach (string? p in new string?[] { null, "", "foo", "xml", "xmlns" })
        {
            Assert.Null(frag.LookupNamespaceUri(p));
            Assert.Null(d.Doctype.LookupNamespaceUri(p));
        }

        foreach (MutableNode n in new[] { frag, d.Doctype })
        {
            Assert.True(n.IsDefaultNamespace(null));
            Assert.True(n.IsDefaultNamespace(""));
            Assert.False(n.IsDefaultNamespace("foo"));
            Assert.False(n.IsDefaultNamespace("xmlns"));
        }

        MutableNode fooElem = d.CreateElementNS("fooNamespace", "prefix:elem");
        fooElem.SetAttribute("bar", "value");
        Assert.Null(fooElem.LookupNamespaceUri(null));
        Assert.Null(fooElem.LookupNamespaceUri(""));
        Assert.Null(fooElem.LookupNamespaceUri("fooNamespace"));
        Assert.Equal(WptNodes.Xml, fooElem.LookupNamespaceUri("xml"));
        Assert.Equal(WptNodes.XmlnsNs, fooElem.LookupNamespaceUri("xmlns"));
        Assert.Equal("fooNamespace", fooElem.LookupNamespaceUri("prefix"));
        Assert.True(fooElem.IsDefaultNamespace(null));
        Assert.True(fooElem.IsDefaultNamespace(""));
        Assert.False(fooElem.IsDefaultNamespace("fooNamespace"));
        Assert.False(fooElem.IsDefaultNamespace(WptNodes.XmlnsNs));

        fooElem.SetAttributeNS(WptNodes.XmlnsNs, "xmlns:bar", "barURI");
        fooElem.SetAttributeNS(WptNodes.XmlnsNs, "xmlns", "bazURI");
        Assert.Equal("bazURI", fooElem.LookupNamespaceUri(null));
        Assert.Equal("bazURI", fooElem.LookupNamespaceUri(""));
        Assert.Equal(WptNodes.XmlnsNs, fooElem.LookupNamespaceUri("xmlns"));
        Assert.Equal("barURI", fooElem.LookupNamespaceUri("bar"));
        Assert.False(fooElem.IsDefaultNamespace(null));
        Assert.False(fooElem.IsDefaultNamespace(""));
        Assert.False(fooElem.IsDefaultNamespace("barURI"));
        Assert.True(fooElem.IsDefaultNamespace("bazURI"));

        // lookupPrefix: the element's own prefix, then xmlns declarations.
        Assert.Equal("prefix", fooElem.LookupPrefix("fooNamespace"));
        Assert.Equal("bar", fooElem.LookupPrefix("barURI"));
        Assert.Null(fooElem.LookupPrefix("bazURI"));
        Assert.Null(fooElem.LookupPrefix(null));
        Assert.Null(fooElem.LookupPrefix(""));

        // A child element finds what its parent declares and answers for its own namespace.
        MutableNode fooChild = d.CreateElementNS("childNamespace", "prefix:child");
        fooElem.AppendChild(fooChild);
        Assert.Equal("childNamespace", fooChild.LookupNamespaceUri("prefix"));
        Assert.Equal("bazURI", fooChild.LookupNamespaceUri(null));
        Assert.Equal("barURI", fooChild.LookupNamespaceUri("bar"));

        // The document answers for its document element; a comment for its parent element.
        d.DocumentElement.SetAttributeNS(WptNodes.XmlnsNs, "xmlns:bar", "barURI");
        d.DocumentElement.SetAttributeNS(WptNodes.XmlnsNs, "xmlns", "bazURI");
        Assert.Equal(WptNodes.XhtmlNs, d.Root.LookupNamespaceUri(null));
        Assert.Equal(WptNodes.XhtmlNs, d.Root.LookupNamespaceUri(""));
        Assert.Equal("barURI", d.Root.LookupNamespaceUri("bar"));
        Assert.Null(d.Root.LookupNamespaceUri("prefix"));

        MutableDocument empty = MutableDocument.CreateEmpty();
        Assert.Null(empty.Root.LookupNamespaceUri("xml"));
        Assert.Null(empty.Root.LookupNamespaceUri("xmlns"));
        MutableAttrNode attr = d.CreateAttribute("foo");
        Assert.Null(attr.LookupNamespaceUri("xml"));
        Assert.Null(attr.LookupNamespaceUri("xmlns"));
        WptNodes.Body(d).SetAttributeNode(attr);
        Assert.Equal(WptNodes.Xml, attr.LookupNamespaceUri("xml"));
        Assert.Equal(WptNodes.XmlnsNs, attr.LookupNamespaceUri("xmlns"));
        MutableNode comment = d.CreateComment("comment");
        d.Root.AppendChild(comment);
        Assert.Null(comment.LookupNamespaceUri("bar"));
    }

    [Fact]
    public void The_default_namespace_of_an_html_document_is_xhtml()
    {
        MutableDocument d = WptNodes.Html();
        // An HTML document's element is in the HTML namespace with no prefix, so the default namespace is XHTML.
        Assert.Equal(WptNodes.XhtmlNs, d.Root.LookupNamespaceUri(null));
        Assert.Equal(WptNodes.XhtmlNs, d.Root.LookupNamespaceUri(""));
        Assert.True(d.Root.IsDefaultNamespace(WptNodes.XhtmlNs));
        Assert.False(d.Root.IsDefaultNamespace(null));
    }
}
