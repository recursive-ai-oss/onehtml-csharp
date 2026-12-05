using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// Node types, document kinds, and the DOM's node comparisons: doctype, processing instruction and CDATA factories, DOMImplementation, isEqualNode,
// compareDocumentPosition and the namespace lookups.
public sealed partial class MutableDocument
{
    private static long s_nextDocumentId;
    private readonly long _docId = Interlocked.Increment(ref s_nextDocumentId);

    // ---- factories ----

    /// <summary>
    /// DOM <c>createProcessingInstruction</c>: a detached processing instruction.
    /// </summary>
    /// <param name="target">The target; it must match the XML <c>Name</c> production.</param>
    /// <param name="data">The data; it must not contain <c>?&gt;</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> for a bad target or data; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateProcessingInstruction(string target, string data)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(data);
        if (!XmlNames.IsName(target))
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The target is not a valid XML name.");
        }

        if (data.Contains("?>", StringComparison.Ordinal))
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The data must not contain ?>.");
        }

        CheckValue(data.Length);
        int atom = InternName(target.AsSpan());
        int s = NewSlot(NodeKind.ProcessingInstruction, ElementNamespace.Html, atom);
        try
        {
            _dataOff[s] = PoolAdd(data);
        }
        catch
        {
            ReleaseSlotNow(s);
            throw;
        }

        _dataLen[s] = data.Length;
        return Make(s);
    }

    /// <summary>
    /// DOM <c>createCDATASection</c>: a detached CDATA section. It is a text node (<see cref="NodeKind.Text"/>) for which
    /// <see cref="MutableNode.IsCDataSection"/> is true; snapshots and serialization treat it as text.
    /// </summary>
    /// <param name="data">The data; it must not contain <c>]]&gt;</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> in an HTML document; <see cref="DomExceptionKind.InvalidCharacterError"/> for bad data; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateCDataSection(string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!_xml)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "CDATA sections are only for XML documents.");
        }

        if (data.Contains("]]>", StringComparison.Ordinal))
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The data must not contain ]]>.");
        }

        MutableNode t = CreateData(NodeKind.Text, data);
        _flags[t.Slot] |= FCData;
        return t;
    }

    /// <summary>
    /// DOM <c>DOMImplementation.createDocumentType</c>: a detached doctype node of this document.
    /// </summary>
    /// <param name="name">A qualified name (the XML <c>Name</c> and <c>QName</c> productions).</param>
    /// <param name="publicId">The public identifier.</param>
    /// <param name="systemId">The system identifier.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> for a bad name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateDocumentType(string name, string publicId, string systemId)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(publicId);
        ArgumentNullException.ThrowIfNull(systemId);
        if (!XmlNames.IsValidDoctypeName(name))
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The string is not a valid doctype name.");
        }

        CheckValue(publicId.Length);
        CheckValue(systemId.Length);
        int s = NewSlot(NodeKind.DocumentType, ElementNamespace.Html, InternName(name.AsSpan()));
        (_doctypeIds ??= [])[s] = (publicId, systemId);
        return Make(s);
    }

    /// <summary>The document's doctype (<c>document.doctype</c>): its first doctype child, or the null node.</summary>
    public MutableNode Doctype
    {
        get
        {
            for (int c = _first[0]; c >= 0; c = _next[c])
            {
                if (_kind[c] == (byte)NodeKind.DocumentType)
                {
                    return Make(c);
                }
            }

            return default;
        }
    }

    // The parser records a doctype's identifiers on the document, not on the node.
    internal (string Public, string System) DoctypeIdsOf(int s) => _doctypeIds is not null && _doctypeIds.TryGetValue(s, out (string, string) ids) ? ids : (_publicId, _systemId);

    // ---- documents ----

    private static MutableDocument NewEmpty(MutableDocumentOptions? options, QuirksMode mode, bool xml, string contentType)
    {
        options ??= new MutableDocumentOptions();
        var d = new MutableDocument(options, new NameTable(), mode, false, 16)
        {
            _xml = xml,
            _contentType = contentType,
            // A document made without a browsing context has a null custom element registry (DOM 4.5 Document).
            _ceDocMode = RegMode.Null,
        };
        d._count = 1;
        d._live = 1;
        d._gen[0] = 1;
        d._flags[0] = FLive;
        d._kind[0] = (byte)NodeKind.Document;
        d._parent[0] = -1;
        d._first[0] = -1;
        d._last[0] = -1;
        d._next[0] = -1;
        d._prev[0] = -1;
        d._aux[0] = -1;
        d._owner[0] = -1;
        d.InitializeShadowState();
        return d;
    }

    /// <summary>
    /// <c>new Document()</c>: an empty document of the XML kind (content type <c>application/xml</c>, case-sensitive names) with no children.
    /// </summary>
    /// <param name="options">Limits for the new document, or <see langword="null"/> for the defaults.</param>
    public static MutableDocument CreateEmpty(MutableDocumentOptions? options = null)
    {
        MutableDocument d = NewEmpty(options, QuirksMode.NoQuirks, true, "application/xml");
        d.SealFirstVersion();
        return d;
    }

    /// <summary><c>compatMode</c>: <c>BackCompat</c> in quirks mode, <c>CSS1Compat</c> otherwise.</summary>
    public string CompatMode => _mode == QuirksMode.Quirks ? "BackCompat" : "CSS1Compat";

    private void SealFirstVersion()
    {
        _dirty = false;
        _baseOrder.Clear();
        _base.Clear();
        _orderSnap.Clear();
        _latest = null;
        Snapshot();
    }

    /// <summary>
    /// DOM <c>DOMImplementation.createHTMLDocument</c>: a new HTML document in standards mode with a doctype, an <c>html</c> element, a
    /// <c>head</c> (holding a <c>title</c> when <paramref name="title"/> is given) and a <c>body</c>. Content type <c>text/html</c>.
    /// </summary>
    /// <param name="title">The title text, or <see langword="null"/> for no <c>title</c> element.</param>
    /// <param name="options">Limits for the new document, or <see langword="null"/> for the defaults.</param>
    public static MutableDocument CreateHtmlDocument(string? title = null, MutableDocumentOptions? options = null)
    {
        MutableDocument d = NewEmpty(options, QuirksMode.NoQuirks, false, "text/html");
        MutableNode doctype = d.CreateDocumentType("html", string.Empty, string.Empty);
        d.AppendRaw(0, doctype.Slot);
        int html = d.CreateElementAtom(ElementNamespace.Html, N.Html);
        d.AppendRaw(0, html);
        int head = d.CreateElementAtom(ElementNamespace.Html, N.Head);
        d.AppendRaw(html, head);
        if (title is not null)
        {
            int t = d.CreateElementAtom(ElementNamespace.Html, N.Title);
            d.AppendRaw(head, t);
            d.AppendRaw(t, d.CreateTextNode(title).Slot);
        }

        d.AppendRaw(html, d.CreateElementAtom(ElementNamespace.Html, N.Body));
        d.SealFirstVersion();
        return d;
    }

    /// <summary>
    /// DOM <c>DOMImplementation.createDocument</c>: a new XML document. When <paramref name="qualifiedName"/> is not empty the document gets an
    /// element made as <see cref="CreateElementNS"/> does; a <paramref name="doctype"/> is adopted and inserted first. The content type is
    /// <c>application/xhtml+xml</c> for the HTML namespace, <c>image/svg+xml</c> for SVG and <c>application/xml</c> otherwise.
    /// </summary>
    /// <param name="namespaceUri">The namespace of the document element; null or empty for none.</param>
    /// <param name="qualifiedName">The document element's qualified name; null or empty for no element.</param>
    /// <param name="doctype">A doctype node of any document, or the null node. It is moved into the new document (adopted).</param>
    /// <param name="options">Limits for the new document, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="DomException">The errors of <see cref="CreateElementNS"/>, and <see cref="DomExceptionKind.HierarchyRequestError"/> when <paramref name="doctype"/> is not a doctype.</exception>
    public static MutableDocument ImplementationCreateDocument(string? namespaceUri, string? qualifiedName, MutableNode doctype = default, MutableDocumentOptions? options = null)
    {
        string content = namespaceUri switch
        {
            XmlNames.Html => "application/xhtml+xml",
            XmlNames.Svg => "image/svg+xml",
            _ => "application/xml",
        };
        MutableDocument d = NewEmpty(options, QuirksMode.NoQuirks, true, content);
        d.SealFirstVersion();
        MutableNode element = default;
        if (!string.IsNullOrEmpty(qualifiedName))
        {
            element = d.CreateElementNS(namespaceUri, qualifiedName);
        }

        if (!doctype.IsNull)
        {
            d.Root.AppendChild(doctype);
        }

        if (!element.IsNull)
        {
            d.Root.AppendChild(element);
        }

        d.Commit();
        return d;
    }

    /// <summary>
    /// <c>DOMParser.parseFromString</c> for <c>text/html</c>: parses <paramref name="html"/> as a document with scripting disabled and, when asked,
    /// declarative shadow roots allowed. The XML types (<c>application/xml</c>, <c>text/xml</c>, <c>application/xhtml+xml</c>, <c>image/svg+xml</c>) go to
    /// <see cref="ParseXml"/>, which returns an error document for text that is not well-formed.
    /// </summary>
    /// <param name="html">The markup.</param>
    /// <param name="mimeType">Must be <c>text/html</c>.</param>
    /// <param name="declarativeShadowRoots">Whether <c>template shadowrootmode</c> makes shadow roots (<c>parseHTMLUnsafe</c>).</param>
    /// <param name="options">Limits for the new document, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.TypeError"/> for an unknown type; <see cref="DomExceptionKind.LimitExceeded"/> as for <see cref="ParseXml"/>.</exception>
    public static MutableDocument ParseFromString(string html, string mimeType, bool declarativeShadowRoots = false, MutableDocumentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(mimeType);
        string m = AsciiLower(mimeType);
        if (m is "application/xml" or "text/xml" or "application/xhtml+xml" or "image/svg+xml")
        {
            return ParseXmlCore(html, m, options, windowDocument: false);
        }

        if (m != "text/html")
        {
            throw new DomException(DomExceptionKind.TypeError, "The MIME type is not a supported document type.");
        }

        MutableDocument d = Create(Document.Parse(html, new ParseOptions { ScriptingEnabled = false, DeclarativeShadowRoots = declarativeShadowRoots }), options);
        d.CeUseNullDocumentRegistry();
        return d;
    }

    // ---- node type queries ----

    internal int NodeTypeOf(int s) => (NodeKind)_kind[s] switch
    {
        NodeKind.Element => 1,
        NodeKind.Text => (_flags[s] & FCData) != 0 ? 4 : 3,
        NodeKind.ProcessingInstruction => 7,
        NodeKind.Comment => 8,
        NodeKind.Document => 9,
        NodeKind.DocumentType => 10,
        _ => 11,
    };

    internal string NodeNameOf(int s) => (NodeKind)_kind[s] switch
    {
        NodeKind.Element => _ns[s] == (byte)ElementNamespace.Html && !_xml ? AsciiUpper(ElementQualifiedName(s)) : ElementQualifiedName(s),
        NodeKind.Text => (_flags[s] & FCData) != 0 ? "#cdata-section" : "#text",
        NodeKind.ProcessingInstruction or NodeKind.DocumentType => _names.NameOf(_name[s]),
        NodeKind.Comment => "#comment",
        NodeKind.Document => "#document",
        _ => "#document-fragment",
    };

    private static string AsciiUpper(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] is >= 'a' and <= 'z')
            {
                return string.Create(s.Length, s, static (span, src) =>
                {
                    for (int k = 0; k < span.Length; k++)
                    {
                        char ch = src[k];
                        span[k] = ch is >= 'a' and <= 'z' ? (char)(ch - 0x20) : ch;
                    }
                });
            }
        }

        return s;
    }

    // ---- isEqualNode (DOM 4.4) ----

    internal static bool NodesEqual(MutableDocument da, int a, MutableDocument db, int b)
    {
        var stack = new Stack<(int A, int B)>();
        stack.Push((a, b));
        while (stack.Count > 0)
        {
            (int x, int y) = stack.Pop();
            if (!ShallowEqual(da, x, db, y))
            {
                return false;
            }

            int cx = da._first[x];
            int cy = db._first[y];
            var pairs = new List<(int, int)>();
            while (cx >= 0 && cy >= 0)
            {
                pairs.Add((cx, cy));
                cx = da._next[cx];
                cy = db._next[cy];
            }

            if (cx >= 0 || cy >= 0)
            {
                return false;
            }

            for (int i = pairs.Count - 1; i >= 0; i--)
            {
                stack.Push(pairs[i]);
            }
        }

        return true;
    }

    private static bool ShallowEqual(MutableDocument da, int a, MutableDocument db, int b)
    {
        if (da.NodeTypeOf(a) != db.NodeTypeOf(b))
        {
            return false;
        }

        switch ((NodeKind)da._kind[a])
        {
            case NodeKind.DocumentType:
                return da.NodeNameOf(a) == db.NodeNameOf(b) && da.DoctypeIdsOf(a) == db.DoctypeIdsOf(b);
            case NodeKind.Element:
                if (!string.Equals(da.ElementUriOf(a), db.ElementUriOf(b), StringComparison.Ordinal)
                    || !string.Equals(da.ElementPrefixOf(a), db.ElementPrefixOf(b), StringComparison.Ordinal)
                    || da._names.NameOf(da._name[a]) != db._names.NameOf(db._name[b])
                    || da._attrCount[a] != db._attrCount[b])
                {
                    return false;
                }

                // Many attributes: index the other element's by (namespace, local name) so the comparison stays linear.
                Dictionary<(string?, string), int>? index = null;
                if (da._attrCount[a] > 8)
                {
                    index = new Dictionary<(string?, string), int>(db._attrCount[b]);
                    for (int k = 0; k < db._attrCount[b]; k++)
                    {
                        AttrRec rb = db.AttrRecAt(db._attrStart[b] + k);
                        index.TryAdd((db.AttrUriOfRow(rb, 0), db._names.NameOf(rb.Name)), db._attrStart[b] + k);
                    }
                }

                for (int i = 0; i < da._attrCount[a]; i++)
                {
                    AttrRec ra = da.AttrRecAt(da._attrStart[a] + i);
                    string local = da._names.NameOf(ra.Name);
                    string? uri = da.AttrUriOfRow(ra, 0);
                    bool found = false;
                    if (index is not null)
                    {
                        found = index.TryGetValue((uri, local), out int row)
                            && da._pool.AsSpan(ra.Off, ra.Len).SequenceEqual(db._pool.AsSpan(db.AttrRecAt(row).Off, db.AttrRecAt(row).Len));
                    }
                    else
                    {
                        for (int k = 0; k < db._attrCount[b]; k++)
                        {
                            AttrRec rb = db.AttrRecAt(db._attrStart[b] + k);
                            if (db._names.NameOf(rb.Name) == local && string.Equals(db.AttrUriOfRow(rb, 0), uri, StringComparison.Ordinal))
                            {
                                found = da._pool.AsSpan(ra.Off, ra.Len).SequenceEqual(db._pool.AsSpan(rb.Off, rb.Len));
                                break;
                            }
                        }
                    }

                    if (!found)
                    {
                        return false;
                    }
                }

                return true;
            case NodeKind.ProcessingInstruction:
                return da._names.NameOf(da._name[a]) == db._names.NameOf(db._name[b])
                    && da._pool.AsSpan(da._dataOff[a], da._dataLen[a]).SequenceEqual(db._pool.AsSpan(db._dataOff[b], db._dataLen[b]));
            case NodeKind.Text:
            case NodeKind.Comment:
                return da._pool.AsSpan(da._dataOff[a], da._dataLen[a]).SequenceEqual(db._pool.AsSpan(db._dataOff[b], db._dataLen[b]));
            default:
                return true;
        }
    }

    internal static bool AttrsEqual(MutableAttrNode a, MutableAttrNode b)
    {
        MutableDocument da = a.Document!;
        MutableDocument db = b.Document!;
        int ia = da.AttrCheck(a);
        int ib = db.AttrCheck(b);
        return string.Equals(da.AttrNamespaceUri(ia), db.AttrNamespaceUri(ib), StringComparison.Ordinal)
            && da.AttrLocalName(ia) == db.AttrLocalName(ib)
            && da.AttrValueOfNode(ia) == db.AttrValueOfNode(ib);
    }

    // ---- compareDocumentPosition (DOM 4.4) ----

    // True when a is an ancestor of b (not inclusive).
    private bool IsAncestor(int a, int b)
    {
        int x = _parent[b];
        for (int steps = 0; x >= 0 && steps <= _count; steps++)
        {
            if (x == a)
            {
                return true;
            }

            x = _parent[x];
        }

        return false;
    }

    // True when a precedes b in tree order; both are in the same tree and neither is an ancestor of the other or equal.
    private bool Precedes(int a, int b)
    {
        var chainA = new List<int>();
        var chainB = new List<int>();
        for (int x = a; x >= 0; x = _parent[x])
        {
            chainA.Add(x);
        }

        for (int x = b; x >= 0; x = _parent[x])
        {
            chainB.Add(x);
        }

        int ia = chainA.Count - 1;
        int ib = chainB.Count - 1;
        while (ia > 0 && ib > 0 && chainA[ia - 1] == chainB[ib - 1])
        {
            ia--;
            ib--;
        }

        // chainA[ia] and chainB[ib] are the children of the lowest common ancestor on each side.
        for (int x = chainA[ia - 1]; x >= 0; x = _next[x])
        {
            if (x == chainB[ib - 1])
            {
                return true;
            }
        }

        return false;
    }

    internal static DocumentPosition ComparePositions(MutableAttrNode thisAttr, MutableNode thisNode, MutableAttrNode otherAttr, MutableNode otherNode)
    {
        // DOM 4.4: node1 is the argument, node2 is the receiver.
        MutableAttrNode attr1 = otherAttr;
        MutableAttrNode attr2 = thisAttr;
        MutableNode node1 = otherNode;
        MutableNode node2 = thisNode;
        if (!attr1.IsNull)
        {
            node1 = attr1.OwnerElement;
        }

        if (!attr2.IsNull)
        {
            node2 = attr2.OwnerElement;
        }

        if (!attr1.IsNull ? attr1 == attr2 : (attr2.IsNull && node1 == node2))
        {
            return DocumentPosition.None;
        }

        if (!attr1.IsNull && !node1.IsNull && !attr2.IsNull && !node2.IsNull && node1 == node2)
        {
            MutableDocument d = node1.Document!;
            int e = d.Check(node1);
            for (int k = 0; k < d._attrCount[e]; k++)
            {
                int ext = d.AttrRecAt(d._attrStart[e] + k).Ext;
                if (ext != 0 && ext == attr1.Index)
                {
                    return DocumentPosition.ImplementationSpecific | DocumentPosition.Preceding;
                }

                if (ext != 0 && ext == attr2.Index)
                {
                    return DocumentPosition.ImplementationSpecific | DocumentPosition.Following;
                }
            }
        }

        if (node1.IsNull || node2.IsNull || !ReferenceEquals(node1.Document, node2.Document) || node1.Document!.TreeRootOf(node1.Slot) != node1.Document.TreeRootOf(node2.Slot))
        {
            // Disconnected: the order is implementation specific but must be consistent, so it follows the document and the tree's root.
            long k1 = node1.IsNull ? attr1Key(attr1) : OrderKey(node1);
            long k2 = node2.IsNull ? attr1Key(attr2) : OrderKey(node2);
            return DocumentPosition.Disconnected | DocumentPosition.ImplementationSpecific | (k1 < k2 ? DocumentPosition.Preceding : DocumentPosition.Following);
        }

        MutableDocument doc = node1.Document!;
        int n1 = node1.Slot;
        int n2 = node2.Slot;
        if ((doc.IsAncestor(n1, n2) && attr1.IsNull) || (n1 == n2 && !attr2.IsNull))
        {
            return DocumentPosition.Contains | DocumentPosition.Preceding;
        }

        if ((doc.IsAncestor(n2, n1) && attr2.IsNull) || (n1 == n2 && !attr1.IsNull))
        {
            return DocumentPosition.ContainedBy | DocumentPosition.Following;
        }

        return doc.Precedes(n1, n2) ? DocumentPosition.Preceding : DocumentPosition.Following;

        static long attr1Key(MutableAttrNode a) => a.IsNull ? 0 : ((a.Document!._docId << 40) ^ (long)a.Key);

        static long OrderKey(MutableNode n) => (n.Document!._docId << 40) ^ n.Document.TreeRootOf(n.Slot);
    }

    internal DocumentPosition CompareNodes(int a, MutableNode other) => ComparePositions(default, Make(a), default, other);

    // ---- namespace lookup (DOM 4.4 "locate a namespace") ----

    // The closest element at or above s, following parents.
    private int ElementAtOrAbove(int s)
    {
        for (int x = s; x >= 0; x = _parent[x])
        {
            if (_kind[x] == (byte)NodeKind.Element)
            {
                return x;
            }
        }

        return -1;
    }

    private string? LocateNamespaceFromElement(int e, string? prefix)
    {
        if (prefix == "xml")
        {
            return XmlNames.Xml;
        }

        if (prefix == "xmlns")
        {
            return XmlNames.Xmlns;
        }

        for (int x = e, steps = 0; x >= 0 && steps <= _count; steps++)
        {
            string? uri = ElementUriOf(x);
            if (uri is not null && string.Equals(ElementPrefixOf(x), prefix, StringComparison.Ordinal))
            {
                return uri;
            }

            int st = _attrStart[x];
            for (int k = 0; k < _attrCount[x]; k++)
            {
                AttrRec r = AttrRecAt(st + k);
                if (r.Ns != AttributeNamespace.Xmlns && !(r.Ns == AttributeNamespace.Other && AttrUriOfRow(r, 0) == XmlNames.Xmlns))
                {
                    continue;
                }

                string? ap = AttrPrefixOfRow(r);
                string local = _names.NameOf(r.Name);
                if ((ap == "xmlns" && local == prefix) || (ap is null && local == "xmlns" && prefix is null))
                {
                    return r.Len == 0 ? null : new string(_pool, r.Off, r.Len);
                }
            }

            x = _parent[x] < 0 ? -1 : ElementAtOrAbove(_parent[x]);
        }

        return null;
    }

    internal string? LocateNamespace(int s, string? prefix)
    {
        switch ((NodeKind)_kind[s])
        {
            case NodeKind.Element:
                return LocateNamespaceFromElement(s, prefix);
            case NodeKind.Document:
                return DocumentElementSlot() is int de and >= 0 ? LocateNamespaceFromElement(de, prefix) : null;
            case NodeKind.DocumentType:
            case NodeKind.DocumentFragment:
            case NodeKind.ShadowRoot:
                return null;
            default:
                int pe = _parent[s] < 0 ? -1 : ElementAtOrAbove(_parent[s]);
                return pe < 0 ? null : LocateNamespaceFromElement(pe, prefix);
        }
    }

    internal static string? LocateNamespaceOfAttr(MutableAttrNode a, string? prefix)
    {
        MutableNode owner = a.OwnerElement;
        return owner.IsNull ? null : owner.Document!.LocateNamespaceFromElement(owner.Slot, prefix);
    }

    private int DocumentElementSlot()
    {
        for (int c = _first[0]; c >= 0; c = _next[c])
        {
            if (_kind[c] == (byte)NodeKind.Element)
            {
                return c;
            }
        }

        return -1;
    }

    private string? LocatePrefixFromElement(int e, string uri)
    {
        for (int x = e, steps = 0; x >= 0 && steps <= _count; steps++)
        {
            if (string.Equals(ElementUriOf(x), uri, StringComparison.Ordinal) && ElementPrefixOf(x) is { } p)
            {
                return p;
            }

            int st = _attrStart[x];
            for (int k = 0; k < _attrCount[x]; k++)
            {
                AttrRec r = AttrRecAt(st + k);
                if (AttrPrefixOfRow(r) == "xmlns" && _pool.AsSpan(r.Off, r.Len).SequenceEqual(uri))
                {
                    return _names.NameOf(r.Name);
                }
            }

            x = _parent[x] < 0 ? -1 : ElementAtOrAbove(_parent[x]);
        }

        return null;
    }

    internal string? LocatePrefix(int s, string uri)
    {
        switch ((NodeKind)_kind[s])
        {
            case NodeKind.Element:
                return LocatePrefixFromElement(s, uri);
            case NodeKind.Document:
                return DocumentElementSlot() is int de and >= 0 ? LocatePrefixFromElement(de, uri) : null;
            case NodeKind.DocumentType:
            case NodeKind.DocumentFragment:
            case NodeKind.ShadowRoot:
                return null;
            default:
                int pe = _parent[s] < 0 ? -1 : ElementAtOrAbove(_parent[s]);
                return pe < 0 ? null : LocatePrefixFromElement(pe, uri);
        }
    }

    internal static string? LocatePrefixOfAttr(MutableAttrNode a, string uri)
    {
        MutableNode owner = a.OwnerElement;
        return owner.IsNull ? null : owner.Document!.LocatePrefixFromElement(owner.Slot, uri);
    }
}
