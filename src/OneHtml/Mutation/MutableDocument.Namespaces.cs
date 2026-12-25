using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// Namespaces beyond HTML, SVG and MathML, element prefixes, and attribute identity.
//
// The node columns keep the three namespaces the parser makes in one byte. An element in any other namespace (or none) has ElementNamespace.Other
// there and an index into a per-document URI table in a column that exists only once such an element is made, so a document that
// never uses createElementNS pays nothing. Attributes work the same way: a row has AttributeNamespace.Other and an extension entry.
// The extension entry is also what gives an attribute a stable identity: an Attr handle names an entry, and the entry follows the
// row through compaction and reordering.
public sealed partial class MutableDocument
{
    private struct AttrExtRec
    {
        public int Gen;
        public bool Live;

        // An Attr handle was handed out for the entry. A removed attribute keeps its entry (detached, with its value); one nobody saw is freed.
        public bool Exposed;

        // The element slot while the attribute is in an element, otherwise -1.
        public int Owner;

        // An index into the URI table, used when the namespace is AttributeNamespace.Other.
        public int Uri;

        // The prefix as a name atom plus one; 0 for none. Only read for AttributeNamespace.Other; the standard prefixes of the other namespaces are derived.
        public int Prefix;

        // The state of a detached attribute.
        public int Name;
        public AttributeNamespace Ns;
        public string? Value;
    }

    private bool _xml;
    private string _contentType = "text/html";
    private readonly List<string?> _uris = [null];
    private readonly Dictionary<string, int> _uriIndex = new(StringComparer.Ordinal);
    private int[]? _uriOf;
    private int[]? _pfxOf;
    private AttrExtRec[] _aext = new AttrExtRec[4];
    private int _aextTop = 1;
    private readonly Stack<int> _aextFree = new();
    private int _aextLive;
    private Dictionary<int, (string Public, string System)>? _doctypeIds;

    // Characters held by detached attribute nodes, which keep their value as a string outside the pool; they count against MaxValueStoreChars.
    private long _detachedChars;

    /// <summary>
    /// True for a document made by <see cref="ImplementationCreateDocument"/>: names are case sensitive, <c>createElement</c> makes elements with
    /// no namespace (or the HTML namespace for the XHTML content type), and CDATA sections are allowed (DOM 4.5 "XMLDocument").
    /// </summary>
    public bool IsXmlDocument => _xml;

    /// <summary>The document's content type: <c>text/html</c> by default, <c>application/xml</c>, <c>application/xhtml+xml</c> or <c>image/svg+xml</c> for the documents <see cref="ImplementationCreateDocument"/> makes.</summary>
    public string ContentType => _contentType;

    // ---- the URI table ----

    internal int UriIndex(string? uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            return 0;
        }

        if (_uriIndex.TryGetValue(uri, out int i))
        {
            return i;
        }

        if (_uris.Count >= _opt.MaxNames)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxNames (" + _opt.MaxNames + ") would be exceeded.");
        }

        _uris.Add(uri);
        _uriIndex[uri] = _uris.Count - 1;
        return _uris.Count - 1;
    }

    private void EnsureNodeExt()
    {
        if (_uriOf is null)
        {
            _uriOf = new int[_kind.Length];
            _pfxOf = new int[_kind.Length];
        }
    }

    // Gives a new element its namespace and prefix.
    internal void SetElementNamespace(int slot, string? uri, string? prefix)
    {
        ElementNamespace en = XmlNames.ElementNamespaceOf(uri);
        _ns[slot] = (byte)en;
        if (en == ElementNamespace.Other || prefix is not null)
        {
            EnsureNodeExt();
        }

        if (en == ElementNamespace.Other)
        {
            _uriOf![slot] = UriIndex(uri);
        }

        if (prefix is not null)
        {
            _pfxOf![slot] = InternName(prefix.AsSpan()) + 1;
        }
    }

    internal string? ElementUriOf(int s) => (ElementNamespace)_ns[s] switch
    {
        ElementNamespace.Html => XmlNames.Html,
        ElementNamespace.MathMl => XmlNames.MathMl,
        ElementNamespace.Svg => XmlNames.Svg,
        _ => _uriOf is null ? null : _uris[_uriOf[s]],
    };

    internal string? ElementPrefixOf(int s) => _kind[s] != (byte)NodeKind.Element || _pfxOf is null || _pfxOf[s] == 0 ? null : _names.NameOf(_pfxOf[s] - 1);

    internal string ElementQualifiedName(int s)
    {
        string local = _names.NameOf(_name[s]);
        return ElementPrefixOf(s) is { } p ? p + ":" + local : local;
    }

    // A parsed snapshot never has these, but the snapshot of another mutable document may.
    private void LoadNamespacesFrom(Document source)
    {
        Arena a = source.Arena;
        if (a.Uris is null)
        {
            return;
        }

        string?[] uris = a.Uris;
        var map = new int[uris.Length];
        for (int i = 0; i < uris.Length; i++)
        {
            map[i] = UriIndex(uris[i]);
        }

        EnsureNodeExt();
        for (int i = 0; i < a.Count; i++)
        {
            if (a.Kind[i] != (byte)NodeKind.Element)
            {
                continue;
            }

            if (a.Ns[i] == (byte)ElementNamespace.Other)
            {
                _uriOf![i] = map[a.NodeUri![i]];
            }

            if (a.NodePrefix is not null)
            {
                _pfxOf![i] = a.NodePrefix[i];
            }

            for (int k = 0; k < a.AttrCount[i]; k++)
            {
                int ai = a.AttrStart[i] + k;
                if ((a.AFlags[ai] & AF.Ext) != 0)
                {
                    int row = _attrStart[i] + k;
                    SetAttrRowNamespace(row, AttributeNamespace.Other, map[a.AttrUri![ai]], a.AttrPrefix![ai]);
                }
            }
        }
    }

    // ---- attribute extension entries ----

    private int NewExt(int owner, int uriIdx, int prefixPlus1, bool exposed)
    {
        if (_aextLive >= _opt.MaxTotalAttributes)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxTotalAttributes (" + _opt.MaxTotalAttributes + ") would be exceeded.");
        }

        int idx;
        if (_aextFree.Count > 0)
        {
            idx = _aextFree.Pop();
        }
        else
        {
            idx = _aextTop;
            if (idx == _aext.Length)
            {
                Array.Resize(ref _aext, (int)Math.Min((long)_aext.Length * 2, Array.MaxLength));
            }

            _aextTop = idx + 1;
            _aext[idx].Gen = 1;
        }

        _aextLive++;
        ref AttrExtRec x = ref _aext[idx];
        x.Live = true;
        x.Exposed = exposed;
        x.Owner = owner;
        x.Uri = uriIdx;
        x.Prefix = prefixPlus1;
        x.Name = 0;
        x.Ns = AttributeNamespace.None;
        x.Value = null;
        return idx;
    }

    private void FreeExt(int idx)
    {
        ref AttrExtRec x = ref _aext[idx];
        if (!x.Live)
        {
            return;
        }

        x.Live = false;
        x.Gen++;
        SetDetachedValue(ref x, null);
        _aextLive--;
        _aextFree.Push(idx);
    }

    // The attribute leaves its element (removed, replaced, or the element was released). An attribute somebody holds a handle to survives as a
    // detached one that remembers its name and value; any other entry is freed.
    private void ExtDetach(int idx, AttrRec row, string value)
    {
        ref AttrExtRec x = ref _aext[idx];
        if (!x.Exposed)
        {
            FreeExt(idx);
            return;
        }

        x.Owner = -1;
        x.Name = row.Name;
        x.Ns = row.Ns;
        x.Uri = row.Uri;
        x.Prefix = row.Pfx;
        SetDetachedValue(ref x, value);
    }

    // Keeps the detached characters counted, and refuses a value that would take the document past its limit.
    private void SetDetachedValue(ref AttrExtRec x, string? value)
    {
        long delta = (value?.Length ?? 0) - (x.Value?.Length ?? 0);
        if (delta > 0 && _liveChars + _detachedChars + delta > _opt.MaxValueStoreChars)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxValueStoreChars (" + _opt.MaxValueStoreChars + ") would be exceeded.");
        }

        _detachedChars += delta;
        x.Value = value;
    }

    private int EnsureRowExt(int e, int row)
    {
        EnsureAttrExtColumns();
        if (_aExt![row] == 0)
        {
            _aExt[row] = NewExt(e, 0, 0, true);
        }
        else
        {
            _aext[_aExt[row]].Exposed = true;
        }

        return _aExt[row];
    }

    private string? AttrUriOfRow(AttrRec r, int uriHint) => r.Ns switch
    {
        AttributeNamespace.None => null,
        AttributeNamespace.XLink => XmlNames.XLink,
        AttributeNamespace.Xml => XmlNames.Xml,
        AttributeNamespace.Xmlns => XmlNames.Xmlns,
        _ => _uris[r.Uri != 0 ? r.Uri : uriHint],
    };

    private string? AttrPrefixOfRow(AttrRec r) => r.Ns switch
    {
        AttributeNamespace.None => null,
        AttributeNamespace.XLink => "xlink",
        AttributeNamespace.Xml => "xml",
        AttributeNamespace.Xmlns => _names.NameOf(r.Name) == "xmlns" ? null : "xmlns",
        _ => r.Pfx != 0 ? _names.NameOf(r.Pfx - 1) : null,
    };

    private string QualifiedAttrName(AttrRec r) => AttrPrefixOfRow(r) is { } p ? p + ":" + _names.NameOf(r.Name) : _names.NameOf(r.Name);

    // DOM "get an attribute by namespace and local name": the namespace is a URI (null for none).
    internal int FindAttrNs(int e, string? uri, string local)
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            return -1;
        }

        int atom = _names.Find(local.AsSpan());
        if (atom < 0)
        {
            return -1;
        }

        int st = _attrStart[e];
        for (int k = 0; k < _attrCount[e]; k++)
        {
            AttrRec r = AttrRecAt(st + k);
            if (r.Name == atom && string.Equals(AttrUriOfRow(r, 0), uri, StringComparison.Ordinal))
            {
                return st + k;
            }
        }

        return -1;
    }

    // The enum an attribute with this namespace URI and prefix has; the standard prefixes of the three parser namespaces keep their enum, any
    // other combination is AttributeNamespace.Other with the URI and prefix in the extension entry.
    internal static AttributeNamespace ClassifyAttribute(string? uri, string? prefix, string local)
    {
        if (uri is null)
        {
            return AttributeNamespace.None;
        }

        if (uri == XmlNames.XLink && prefix == "xlink")
        {
            return AttributeNamespace.XLink;
        }

        if (uri == XmlNames.Xml && prefix == "xml")
        {
            return AttributeNamespace.Xml;
        }

        if (uri == XmlNames.Xmlns && (prefix == "xmlns" || (prefix is null && local == "xmlns")))
        {
            return AttributeNamespace.Xmlns;
        }

        return AttributeNamespace.Other;
    }

    // ---- element factories ----

    /// <summary>
    /// DOM <c>createElement</c> (DOM 4.5): in an HTML document the name is lower-cased with ASCII case folding and the element is in the HTML
    /// namespace; in an XML document the name is kept and the element is in the HTML namespace when the content type is
    /// <c>application/xhtml+xml</c> and in no namespace otherwise. A custom element definition is looked up for an HTML element.
    /// </summary>
    /// <param name="localName">The element name.</param>
    /// <param name="isValue">The <c>is</c> value, or null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> for a malformed name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElementDom(string localName, string? isValue = null)
    {
        ArgumentNullException.ThrowIfNull(localName);
        CheckElementName(localName);
        string n = _xml ? localName : AsciiLower(localName);
        if (_xml && _contentType != "application/xhtml+xml")
        {
            int s = CreateElementAtom(ElementNamespace.Other, InternName(n));
            EnsureNodeExt();
            return Make(s);
        }

        return CreateElement(n, ElementNamespace.Html, isValue);
    }

    /// <summary>
    /// DOM <c>createElementNS</c>: validates and extracts the namespace, prefix and local name (DOM 4.5), and makes an element in any namespace. The
    /// HTML, SVG and MathML namespaces give the same elements the parser makes. A custom element definition is looked up for an HTML element.
    /// </summary>
    /// <param name="namespaceUri">The namespace URI; null or empty for none.</param>
    /// <param name="qualifiedName">A qualified name, <c>local</c> or <c>prefix:local</c>.</param>
    /// <param name="isValue">The <c>is</c> value, or null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="qualifiedName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> when the name is not a valid qualified name; <see cref="DomExceptionKind.NamespaceError"/> when the prefix and namespace do not go together; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElementNS(string? namespaceUri, string qualifiedName, string? isValue = null)
    {
        ArgumentNullException.ThrowIfNull(qualifiedName);
        (string? uri, string? prefix, string local) = XmlNames.ValidateAndExtract(namespaceUri, qualifiedName, XmlNames.Context.Element);
        ElementNamespace en = XmlNames.ElementNamespaceOf(uri);
        int s;
        if (en == ElementNamespace.Html && (CeActive || isValue is not null))
        {
            bool own = CeBegin(false);
            try
            {
                s = CeCreate(local, en, isValue, true, DocSel);
            }
            finally
            {
                CeEnd(own);
            }
        }
        else
        {
            s = CreateElementAtom(en, InternName(local));
        }

        if (en == ElementNamespace.Other || prefix is not null)
        {
            SetElementNamespace(s, uri, prefix);
        }

        return Make(s);
    }

    // ---- public reads for MutableNode ----

    internal string? NamespaceUriOf(int s) => _kind[s] == (byte)NodeKind.Element ? ElementUriOf(s) : null;

    internal bool IsHtmlElementInHtmlDocument(int s) => _ns[s] == (byte)ElementNamespace.Html && !_xml;

    // ---- attribute API on elements (DOM 4.9) ----

    internal string? GetAttributeNs(int e, string? uri, string local)
    {
        int i = FindAttrNs(e, string.IsNullOrEmpty(uri) ? null : uri, local);
        return i < 0 ? null : new string(_pool, AttrRecAt(i).Off, AttrRecAt(i).Len);
    }

    internal void SetAttributeNs(int e, string? uri, string qualifiedName, string value)
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element has attributes.");
        }

        (string? u, string? prefix, string local) = XmlNames.ValidateAndExtract(uri, qualifiedName, XmlNames.Context.Attribute);
        CheckValue(value.Length);
        AttributeNamespace ns = ClassifyAttribute(u, prefix, local);
        int atom = InternName(local);
        int i = FindAttrNs(e, u, local);
        if (i >= 0)
        {
            // DOM "set an attribute value": the existing attribute keeps its prefix.
            SetAttrValueCore(e, i, AttrRecAt(i).Ns, AttrRecAt(i).Name, value, 0, 0, 0);
            return;
        }

        int uriIdx = ns == AttributeNamespace.Other ? UriIndex(u) : 0;
        int pfx = ns == AttributeNamespace.Other && prefix is not null ? InternName(prefix.AsSpan()) + 1 : 0;
        SetAttrValueCore(e, -1, ns, atom, value, uriIdx, pfx, 0);
    }

    internal bool RemoveAttributeNs(int e, string? uri, string local)
    {
        int i = FindAttrNs(e, string.IsNullOrEmpty(uri) ? null : uri, local);
        return i >= 0 && RemoveAttrRow(e, i);
    }

    internal bool ToggleAttribute(int e, string name, bool? force)
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element has attributes.");
        }

        CheckName(name);
        int i = FindAttrByName(e, name);
        if (i < 0)
        {
            if (force is null or true)
            {
                SetAttrValue(e, AttributeNamespace.None, name, string.Empty);
                return true;
            }

            return false;
        }

        if (force is null or false)
        {
            RemoveAttrRow(e, i);
            return false;
        }

        return true;
    }

    // ---- Attr nodes ----

    internal int AttrCheck(MutableAttrNode a)
    {
        if (a.IsNull)
        {
            throw new ArgumentException("The attribute node is the null node.", nameof(a));
        }

        if (!ReferenceEquals(a.Document, this))
        {
            throw new DomException(DomExceptionKind.WrongDocument, "The attribute belongs to another MutableDocument.");
        }

        if (!AttrAlive(a.Index, a.Generation))
        {
            throw new DomException(DomExceptionKind.StaleNode, "The attribute node was released.");
        }

        return a.Index;
    }

    internal bool AttrAlive(int idx, int gen) => idx > 0 && idx < _aextTop && _aext[idx].Live && _aext[idx].Gen == gen;

    internal MutableAttrNode MakeAttr(int idx) => new(this, idx, _aext[idx].Gen);

    // The row of an attached attribute, or -1.
    private int AttrRowOf(int idx)
    {
        int e = _aext[idx].Owner;
        if (e < 0)
        {
            return -1;
        }

        int st = _attrStart[e];
        for (int k = 0; k < _attrCount[e]; k++)
        {
            if (_aExt is not null && _aExt[st + k] == idx)
            {
                return st + k;
            }
        }

        return -1;
    }

    internal MutableNode AttrOwner(int idx) => _aext[idx].Owner >= 0 ? Make(_aext[idx].Owner) : default;

    internal string AttrLocalName(int idx)
    {
        int row = AttrRowOf(idx);
        return _names.NameOf(row >= 0 ? AttrRecAt(row).Name : _aext[idx].Name);
    }

    internal AttributeNamespace AttrNsOf(int idx)
    {
        int row = AttrRowOf(idx);
        return row >= 0 ? AttrRecAt(row).Ns : _aext[idx].Ns;
    }

    private AttrRec DetachedRec(int idx) => new() { Ns = _aext[idx].Ns, Name = _aext[idx].Name, Ext = idx, Uri = _aext[idx].Uri, Pfx = _aext[idx].Prefix };

    internal string? AttrNamespaceUri(int idx)
    {
        int row = AttrRowOf(idx);
        AttrRec r = row >= 0 ? AttrRecAt(row) : DetachedRec(idx);
        return AttrUriOfRow(r, 0);
    }

    internal string? AttrPrefixOfNode(int idx)
    {
        int row = AttrRowOf(idx);
        AttrRec r = row >= 0 ? AttrRecAt(row) : DetachedRec(idx);
        return AttrPrefixOfRow(r);
    }

    internal string AttrQualifiedNameOf(int idx) => AttrPrefixOfNode(idx) is { } p ? p + ":" + AttrLocalName(idx) : AttrLocalName(idx);

    internal string AttrValueOfNode(int idx)
    {
        int row = AttrRowOf(idx);
        return row >= 0 ? new string(_pool, AttrRecAt(row).Off, AttrRecAt(row).Len) : _aext[idx].Value ?? string.Empty;
    }

    internal void SetAttrNodeValue(int idx, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckValue(value.Length);
        int row = AttrRowOf(idx);
        if (row < 0)
        {
            SetDetachedValue(ref _aext[idx], value);
            return;
        }

        int e = _aext[idx].Owner;
        SetAttrValueCore(e, row, AttrRecAt(row).Ns, AttrRecAt(row).Name, value, 0, 0, 0);
    }

    internal MutableAttrNode GetAttributeNodeByName(int e, string name)
    {
        int i = FindAttrByName(e, name);
        return i < 0 ? default : MakeAttr(EnsureRowExt(e, i));
    }

    internal MutableAttrNode GetAttributeNodeNs(int e, string? uri, string local)
    {
        int i = FindAttrNs(e, string.IsNullOrEmpty(uri) ? null : uri, local);
        return i < 0 ? default : MakeAttr(EnsureRowExt(e, i));
    }

    internal MutableAttrNode AttributeAt(int e, int index)
    {
        if (index < 0 || index >= AttrCountOf(e))
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return MakeAttr(EnsureRowExt(e, _attrStart[e] + index));
    }

    /// <summary>
    /// DOM <c>createAttribute</c>: a detached attribute node with an empty value and no namespace. In an HTML document the name is lower-cased with
    /// ASCII case folding. Free it with <see cref="ReleaseAttribute"/> when it is not going to be attached.
    /// </summary>
    /// <param name="localName">A name matching the XML <c>Name</c> production.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> for a malformed name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableAttrNode CreateAttribute(string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        if (!XmlNames.IsValidAttributeLocalName(localName))
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The string is not a valid attribute local name.");
        }

        string n = _xml ? localName : AsciiLower(localName);
        int idx = NewExt(-1, 0, 0, true);
        _aext[idx].Name = InternName(n);
        _aext[idx].Ns = AttributeNamespace.None;
        _aext[idx].Value = string.Empty;
        return MakeAttr(idx);
    }

    /// <summary>DOM <c>createAttributeNS</c>: a detached attribute node in a namespace, with an empty value.</summary>
    /// <param name="namespaceUri">The namespace URI; null or empty for none.</param>
    /// <param name="qualifiedName">A qualified name, <c>local</c> or <c>prefix:local</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="qualifiedName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/>, <see cref="DomExceptionKind.NamespaceError"/> as for <see cref="CreateElementNS"/>.</exception>
    public MutableAttrNode CreateAttributeNS(string? namespaceUri, string qualifiedName)
    {
        ArgumentNullException.ThrowIfNull(qualifiedName);
        (string? uri, string? prefix, string local) = XmlNames.ValidateAndExtract(namespaceUri, qualifiedName, XmlNames.Context.Attribute);
        AttributeNamespace ns = ClassifyAttribute(uri, prefix, local);
        int idx = NewExt(-1, ns == AttributeNamespace.Other ? UriIndex(uri) : 0, ns == AttributeNamespace.Other && prefix is not null ? InternName(prefix.AsSpan()) + 1 : 0, true);
        _aext[idx].Name = InternName(local);
        _aext[idx].Ns = ns;
        _aext[idx].Value = string.Empty;
        return MakeAttr(idx);
    }

    /// <summary>Frees a detached attribute node; its handle (and any copy of it) becomes stale. An attribute still in an element cannot be released.</summary>
    /// <param name="attribute">A detached attribute node.</param>
    /// <exception cref="DomException">The node belongs to another document, was released, or is in an element.</exception>
    public void ReleaseAttribute(MutableAttrNode attribute)
    {
        int idx = AttrCheck(attribute);
        if (_aext[idx].Owner >= 0)
        {
            throw new DomException(DomExceptionKind.InUseAttributeError, "The attribute is in an element.");
        }

        FreeExt(idx);
    }

    internal MutableAttrNode SetAttributeNode(int e, MutableAttrNode attr)
    {
        if (_kind[e] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element has attributes.");
        }

        if (attr.IsNull)
        {
            throw new ArgumentException("The attribute node is the null node.", nameof(attr));
        }

        int idx;
        if (ReferenceEquals(attr.Document, this))
        {
            idx = AttrCheck(attr);
            if (_aext[idx].Owner >= 0 && _aext[idx].Owner != e)
            {
                throw new DomException(DomExceptionKind.InUseAttributeError, "The attribute is already in another element.");
            }
        }
        else
        {
            // DOM 4.9 "set an attribute": an attribute of another document is adopted first; one in an element there is in use.
            if (attr.OwnerElement.IsNull is false)
            {
                throw new DomException(DomExceptionKind.InUseAttributeError, "The attribute is already in an element.");
            }

            idx = TransferAttrFrom(attr);
        }

        AttrExtRec x = _aext[idx];
        string local;
        AttributeNamespace ns;
        int atom;
        if (x.Owner == e)
        {
            return attr;
        }

        atom = x.Name;
        ns = x.Ns;
        local = _names.NameOf(atom);
        string? uri = ns == AttributeNamespace.Other ? _uris[x.Uri] : AttrUriOfRow(new AttrRec { Ns = ns }, 0);
        int existing = FindAttrNs(e, uri, local);
        MutableAttrNode old = default;
        if (existing >= 0)
        {
            old = MakeAttr(EnsureRowExt(e, existing));
        }

        string value = x.Value ?? string.Empty;
        // The value moves into the pool, so the detached copy stops counting first (and counts again if the move is refused).
        SetDetachedValue(ref _aext[idx], null);
        try
        {
            SetAttrValueCore(e, existing, ns, atom, value, x.Uri, x.Prefix, idx);
        }
        catch
        {
            _aext[idx].Value = value;
            _detachedChars += value.Length;
            throw;
        }

        return old;
    }

    internal MutableAttrNode RemoveAttributeNode(int e, MutableAttrNode attr)
    {
        int idx = AttrCheck(attr);
        int row = AttrRowOf(idx);
        if (_aext[idx].Owner != e || row < 0)
        {
            throw new DomException(DomExceptionKind.NotFoundError, "The attribute is not in this element.");
        }

        RemoveAttrRow(e, row);
        return attr;
    }

    // Brings a detached attribute of another document into this one (adopt): same name, namespace, prefix and value, a new handle.
    private int TransferAttrFrom(MutableAttrNode a)
    {
        MutableDocument src = a.Document!;
        int si = src.AttrCheck(a);
        string local = src.AttrLocalName(si);
        AttributeNamespace ns = src.AttrNsOf(si);
        string? uri = src.AttrNamespaceUri(si);
        string? prefix = src.AttrPrefixOfNode(si);
        string value = src.AttrValueOfNode(si);
        int idx = NewExt(-1, ns == AttributeNamespace.Other ? UriIndex(uri) : 0, ns == AttributeNamespace.Other && prefix is not null ? InternName(prefix.AsSpan()) + 1 : 0, true);
        _aext[idx].Name = InternName(local);
        _aext[idx].Ns = ns;
        SetDetachedValue(ref _aext[idx], value);
        MutableAttrNode moved = MakeAttr(idx);
        src.FreeExt(si);
        NotifyAttrAdopted(a, moved, src);
        return idx;
    }

    private void NotifyAttrAdopted(MutableAttrNode oldNode, MutableAttrNode newNode, MutableDocument oldDocument)
    {
        HookReg[]? regs = _hooks;
        if (regs is null)
        {
            return;
        }

        foreach (HookReg r in regs)
        {
            if (r.LocalName is null && (r.Steps & MutationSteps.Adopting) != 0)
            {
                r.Hooks.AttributeAdopted(oldNode, newNode, oldDocument);
            }
        }
    }

    // ---- attribute enumeration with namespaces ----

    internal MutableAttr AttrRecOf(int s, int index)
    {
        AttrRec r = AttrRecAt(_attrStart[s] + index);
        return new MutableAttr(r.Ns, _names.NameOf(r.Name), new string(_pool, r.Off, r.Len))
        {
            NamespaceUri = AttrUriOfRow(r, 0),
            Prefix = AttrPrefixOfRow(r),
        };
    }

    // Frees the extension entries of rows that leave with a released element, keeping those somebody holds a handle to.
    private void ReleaseElementAttrs(int s)
    {
        int st = _attrStart[s];
        for (int k = 0; k < _attrCount[s]; k++)
        {
            AttrRec r = AttrRecAt(st + k);
            if (r.Ext != 0)
            {
                ExtDetach(r.Ext, r, new string(_pool, r.Off, r.Len));
            }
        }
    }
}
