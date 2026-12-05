using System;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// XML documents: DOMParser.parseFromString for the XML types, the error document, and the XML routes of serialization and fragment parsing.
public sealed partial class MutableDocument
{
    /// <summary>The namespace of the root element of an XML error document (the one browsers' DOMParser documents use).</summary>
    public const string ParserErrorNamespace = "http://www.mozilla.org/newlayout/xml/parsererror.xml";

    private XmlParseError? _xmlError;
    private string? _xmlSource;

    /// <summary>
    /// The exact text <see cref="ParseXml"/> was given, for a document it made from well-formed text; <see langword="null"/> for any other document
    /// and for the error document. It is the lossless no-edit round trip of an XML document: the returned string is the input, character for character. Editing
    /// does not change it, so it describes the document as parsed, not as it stands.
    /// </summary>
    public string? XmlSource => _xmlSource;

    /// <summary>
    /// The first well-formedness error when this document is the error document <see cref="ParseXml"/> made for text that was not well-formed;
    /// <see langword="null"/> for every other document.
    /// </summary>
    public XmlParseError? XmlError => _xmlError;

    /// <summary>
    /// Parses XML text into a document (HTML Standard 14.2 "Parsing XML documents", XML 1.0 Fifth Edition and Namespaces in XML 1.0). Text that is not
    /// well-formed does not throw: the result is the error document, a document whose only element is <c>parsererror</c> in
    /// <see cref="ParserErrorNamespace"/> holding the message, with <see cref="XmlError"/> set. Nothing is fetched: an external subset
    /// or entity is not loaded, and one of the XHTML public identifiers makes the HTML named character references available as entities.
    /// Scripts are inert text. The document is a window's: it has the global custom element registry, so defining a name upgrades the parsed elements. Text before parsing reads CR LF and CR as LF and a lone surrogate as U+FFFD.
    /// </summary>
    /// <param name="xml">The XML text.</param>
    /// <param name="contentType">An XML media type: <c>application/xml</c>, <c>text/xml</c>, <c>application/xhtml+xml</c>, <c>image/svg+xml</c> or any other <c>+xml</c> type; ASCII case-insensitive. It becomes <see cref="ContentType"/>.</param>
    /// <param name="options">Limits for the document, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="contentType"/> is not an XML media type.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/> when the text or its entity expansion is over a limit (<see cref="MutableDocumentOptions.MaxXmlInputLength"/>, <see cref="MutableDocumentOptions.MaxEntityExpansionChars"/>, <see cref="MutableDocumentOptions.MaxEntityNesting"/>, the node, depth and attribute limits).</exception>
    public static MutableDocument ParseXml(string xml, string contentType = "application/xml", MutableDocumentOptions? options = null) =>
        ParseXmlCore(xml, contentType, options, windowDocument: true);

    // A parsed document is the one a window browses to and has the global custom element registry (DOM 4.5 Document, HTML 4.13.4), like Parse does
    // for HTML; DOMParser.parseFromString makes documents without a browsing context, which have none.
    internal static MutableDocument ParseXmlCore(string xml, string contentType, MutableDocumentOptions? options, bool windowDocument)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(contentType);
        string ct = AsciiLower(contentType);
        int semi = ct.IndexOf(';', StringComparison.Ordinal);
        if (semi >= 0)
        {
            ct = ct[..semi].Trim();
        }

        if (!(ct is "application/xml" or "text/xml" || (ct.EndsWith("+xml", StringComparison.Ordinal) && ct.Contains('/', StringComparison.Ordinal))))
        {
            throw new ArgumentException("The content type is not an XML media type.", nameof(contentType));
        }

        options ??= new MutableDocumentOptions();
        if (xml.Length > options.MaxXmlInputLength)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxXmlInputLength (" + options.MaxXmlInputLength + ") would be exceeded.");
        }

        MutableDocument d = NewEmpty(options, QuirksMode.NoQuirks, true, ct);
        if (windowDocument)
        {
            d._ceDocMode = RegMode.Global;
        }

        d.SealFirstVersion();
        XmlParseError? error = XmlParser.Parse(d, xml);
        if (error is null)
        {
            d._xmlSource = xml;
            d.Commit();
            return d;
        }

        MutableDocument e = NewEmpty(options, QuirksMode.NoQuirks, true, ct);
        if (windowDocument)
        {
            e._ceDocMode = RegMode.Global;
        }

        e.SealFirstVersion();
        MutableNode root = e.XmlNewElement(ParserErrorNamespace, null, "parsererror");
        e.Root.AppendChild(root);
        root.AppendChild(e.CreateTextNode("XML Parsing Error: " + error.Message + "\nLocation: \nLine Number " + error.Line + ", Column " + error.Column + ":"));
        e._xmlError = error;
        e.Commit();
        return e;
    }

    // Makes an element as the XML parser does (HTML 14.2 "create an element for a token"): the name is kept as written and the element is in
    // the namespace the prefix resolved to. No custom element definition is looked up: a document made by the parser has no registry.
    internal MutableNode XmlNewElement(string? uri, string? prefix, string local)
    {
        ElementNamespace en = XmlNames.ElementNamespaceOf(uri);
        int s = CreateElementAtom(en, InternName(local.AsSpan()));
        if (en == ElementNamespace.Other || prefix is not null)
        {
            SetElementNamespace(s, uri, prefix);
        }

        return Make(s);
    }

    /// <summary>
    /// HTML 14.4 "XML fragment parsing": parses <paramref name="xml"/> as the content of <paramref name="context"/>, declaring the namespace prefixes in
    /// scope on it, and returns the result as a detached document fragment of this document. Nothing in the document changes.
    /// </summary>
    /// <param name="xml">The XML content.</param>
    /// <param name="context">The element the content would go in.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.SyntaxError"/> when the text is not well-formed, <see cref="DomExceptionKind.HierarchyRequest"/> when <paramref name="context"/> is not an element, <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode ParseXmlFragment(string xml, MutableNode context)
    {
        ArgumentNullException.ThrowIfNull(xml);
        int c = Check(context);
        if (_kind[c] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "The context must be an element.");
        }

        return ParseXmlFragment(xml, c);
    }

    // HTML 14.4 "XML fragment parsing": the content of the element at slot c, as a detached fragment.
    internal MutableNode ParseXmlFragment(string text, int c)
    {
        MutableNode fragment = CreateDocumentFragment();
        XmlParseError? error = XmlParser.ParseFragment(this, Make(c), fragment, text);
        if (error is not null)
        {
            ReleaseDetached(fragment.Slot);
            throw new DomException(DomExceptionKind.SyntaxError, "The markup is not well-formed XML: " + error.Message);
        }

        return fragment;
    }

    /// <summary>
    /// <c>Range.createContextualFragment</c> (HTML 13.4) for the start node of a range: parses <paramref name="markup"/> in the context of the nearest
    /// element and returns a detached fragment. An XML document uses the XML fragment parsing algorithm, so <c>html</c>, <c>head</c> and <c>body</c> elements
    /// in the markup stay; any other document uses the HTML fragment parser. The start node's element is the node itself, or the parent element of a text or
    /// comment node; with none, or with an HTML document's <c>html</c> element, the context is a new <c>body</c> element.
    /// </summary>
    /// <param name="startNode">The range's start node.</param>
    /// <param name="markup">HTML or XML text, by the document's kind.</param>
    /// <exception cref="ArgumentNullException"><paramref name="markup"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.SyntaxError"/> for XML that is not well-formed; <see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    /// <exception cref="HtmlLimitExceededException">HTML markup exceeds <see cref="MutableDocumentOptions.FragmentLimits"/>.</exception>
    public MutableNode CreateContextualFragment(MutableNode startNode, string markup)
    {
        ArgumentNullException.ThrowIfNull(markup);
        int s = Check(startNode);
        int element = -1;
        if (_kind[s] == (byte)NodeKind.Element)
        {
            element = s;
        }
        else if (_kind[s] is (byte)NodeKind.Text or (byte)NodeKind.Comment)
        {
            int p = _parent[s];
            element = p >= 0 && _kind[p] == (byte)NodeKind.Element ? p : -1;
        }

        MutableNode body = default;
        if (element < 0 || (!_xml && _ns[element] == (byte)ElementNamespace.Html && _name[element] == N.Html))
        {
            body = CreateElement("body");
            element = body.Slot;
        }

        try
        {
            return _xml ? ParseXmlFragment(markup, element) : ParseFragmentCore(markup, element, false, CeContextSel(element));
        }
        finally
        {
            if (!body.IsNull)
            {
                ReleaseDetached(body.Slot);
            }
        }
    }
}
