using System;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// The DOM's node-level reads and comparisons, namespaces and attribute nodes.
public readonly partial struct MutableNode
{
    // ---- node type, name and value ----

    /// <summary>The DOM <c>nodeType</c>: 1 element, 3 text, 4 CDATA section, 7 processing instruction, 8 comment, 9 document, 10 doctype, 11 document fragment (also a shadow root).</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public int NodeType => D.NodeTypeOf(S);

    /// <summary>The DOM <c>nodeName</c>: the tag name (upper case for an HTML element of an HTML document), <c>#text</c>, <c>#cdata-section</c>, a processing instruction's target, <c>#comment</c>, <c>#document</c>, a doctype's name or <c>#document-fragment</c>.</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public string NodeName => D.NodeNameOf(S);

    /// <summary>The element's tag name (<c>Element.tagName</c>): the qualified name, in upper case for an HTML-namespace element of an HTML document. Empty for other nodes.</summary>
    public string TagName => Kind == NodeKind.Element ? D.NodeNameOf(S) : string.Empty;

    /// <summary>The element's qualified name, <c>prefix:localName</c> or the local name; empty for other nodes.</summary>
    public string QualifiedName => Kind == NodeKind.Element ? D.ElementQualifiedName(S) : string.Empty;

    /// <summary>The element's namespace URI, or <see langword="null"/> for no namespace and for other nodes (<c>namespaceURI</c>).</summary>
    public string? NamespaceUri => D.NamespaceUriOf(S);

    /// <summary>The element's namespace prefix, or <see langword="null"/>.</summary>
    public string? Prefix => D.ElementPrefixOf(S);

    /// <summary>True for a CDATA section, which is a <see cref="NodeKind.Text"/> node made by <see cref="MutableDocument.CreateCDataSection"/>.</summary>
    public bool IsCDataSection => D.NodeTypeOf(S) == 4;

    /// <summary>A doctype's public identifier; empty for other nodes.</summary>
    public string PublicId => Kind == NodeKind.DocumentType ? D.DoctypeIdsOf(S).Public : string.Empty;

    /// <summary>A doctype's system identifier; empty for other nodes.</summary>
    public string SystemId => Kind == NodeKind.DocumentType ? D.DoctypeIdsOf(S).System : string.Empty;

    /// <summary>The DOM <c>nodeValue</c>: the data of text, CDATA, comments and processing instructions, otherwise <see langword="null"/>. Setting it changes character data and does nothing for other nodes.</summary>
    /// <exception cref="DomException">The node was released, or a limit would be exceeded.</exception>
    public string? NodeValue
    {
        get => D.IsCharacterData(S) ? D.DataOf(S) : null;
        set
        {
            int s = S;
            if (D.IsCharacterData(s))
            {
                D.SetData(s, value ?? string.Empty);
            }
        }
    }

    /// <summary>The DOM <c>textContent</c> getter: <see langword="null"/> for a document and a doctype, otherwise as <see cref="TextContent"/>.</summary>
    public string? DomTextContent => Kind is NodeKind.Document or NodeKind.DocumentType ? null : TextContent;

    // ---- comparison ----

    /// <summary>DOM <c>isSameNode</c>: true when <paramref name="other"/> is this node.</summary>
    /// <param name="other">A node, possibly the null node.</param>
    public bool IsSameNode(MutableNode other) => Equals(other);

    /// <summary>
    /// DOM <c>isEqualNode</c>: the same type; for doctypes the same name and identifiers; for elements the same namespace, prefix, local name and attributes
    /// (compared by namespace, local name and value, in any order); for processing instructions the same target and data; for text, CDATA and comments the same data;
    /// and equal children in order. The nodes may be in different documents. Shadow roots and template content are not compared. Iterative, so a deep tree cannot overflow the stack.
    /// </summary>
    /// <param name="other">A node, or the null node (never equal).</param>
    public bool IsEqualNode(MutableNode other) => !other.IsNull && MutableDocument.NodesEqual(D, S, other.D, other.S);

    /// <summary>
    /// DOM <c>compareDocumentPosition</c>: where <paramref name="other"/> is relative to this node. Nodes of different documents or trees are
    /// <see cref="DocumentPosition.Disconnected"/> with <see cref="DocumentPosition.ImplementationSpecific"/> and a consistent
    /// <see cref="DocumentPosition.Preceding"/> or <see cref="DocumentPosition.Following"/> (a document's trees are ordered by document, then by root slot).
    /// </summary>
    /// <param name="other">A node.</param>
    /// <returns>The bit set; <see cref="DocumentPosition.None"/> when the nodes are the same.</returns>
    public DocumentPosition CompareDocumentPosition(MutableNode other)
    {
        if (other.IsNull)
        {
            throw new ArgumentException("The node is the null node.", nameof(other));
        }

        _ = S;
        _ = other.S;
        return MutableDocument.ComparePositions(default, this, default, other);
    }

    /// <summary>DOM <c>compareDocumentPosition</c> with an attribute node as the argument.</summary>
    /// <param name="other">An attribute node.</param>
    /// <returns>The bit set.</returns>
    public DocumentPosition CompareDocumentPosition(MutableAttrNode other)
    {
        _ = S;
        return MutableDocument.ComparePositions(default, this, other, default);
    }

    /// <summary>DOM <c>contains</c>: true when <paramref name="other"/> is this node or one of its descendants (in the same tree).</summary>
    /// <param name="other">A node, or the null node (never contained).</param>
    public bool Contains(MutableNode other)
    {
        if (other.IsNull || !ReferenceEquals(other.Document, _doc))
        {
            return false;
        }

        int s = S;
        int x = D.Check(other);
        for (int steps = 0; x >= 0 && steps <= D.SlotCapacity; steps++)
        {
            if (x == s)
            {
                return true;
            }

            x = D.ParentOf(x);
        }

        return false;
    }

    // ---- namespace lookup ----

    /// <summary>DOM <c>lookupNamespaceURI</c>: the namespace URI bound to <paramref name="prefix"/> (null or empty for the default namespace) in this node's scope, or <see langword="null"/>.</summary>
    /// <param name="prefix">A prefix, or null for the default namespace.</param>
    public string? LookupNamespaceUri(string? prefix) => D.LocateNamespace(S, string.IsNullOrEmpty(prefix) ? null : prefix);

    /// <summary>DOM <c>lookupPrefix</c>: a prefix bound to <paramref name="namespaceUri"/> in this node's scope, or <see langword="null"/>.</summary>
    /// <param name="namespaceUri">A namespace URI; null or empty gives null.</param>
    public string? LookupPrefix(string? namespaceUri) => string.IsNullOrEmpty(namespaceUri) ? null : D.LocatePrefix(S, namespaceUri);

    /// <summary>DOM <c>isDefaultNamespace</c>: true when the default namespace in this node's scope is <paramref name="namespaceUri"/> (null and empty mean no namespace).</summary>
    /// <param name="namespaceUri">A namespace URI, or null.</param>
    public bool IsDefaultNamespace(string? namespaceUri) => string.Equals(D.LocateNamespace(S, null), string.IsNullOrEmpty(namespaceUri) ? null : namespaceUri, StringComparison.Ordinal);

    // ---- namespaced attributes ----

    /// <summary>DOM <c>getAttributeNS</c>: the value of the attribute with this namespace and local name, or <see langword="null"/>.</summary>
    /// <param name="namespaceUri">The namespace URI; null or empty for none.</param>
    /// <param name="localName">The local name.</param>
    public string? GetAttributeNS(string? namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        return D.GetAttributeNs(S, namespaceUri, localName);
    }

    /// <summary>DOM <c>hasAttributeNS</c>.</summary>
    /// <param name="namespaceUri">The namespace URI; null or empty for none.</param>
    /// <param name="localName">The local name.</param>
    public bool HasAttributeNS(string? namespaceUri, string localName) => GetAttributeNS(namespaceUri, localName) is not null;

    /// <summary>
    /// DOM <c>setAttributeNS</c>: validates and extracts the namespace, prefix and local name, then sets the attribute with that namespace and local name
    /// (an existing one keeps its prefix and position) or appends it.
    /// </summary>
    /// <param name="namespaceUri">The namespace URI; null or empty for none.</param>
    /// <param name="qualifiedName">A qualified name, <c>local</c> or <c>prefix:local</c>.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> or <see cref="DomExceptionKind.NamespaceError"/> for a bad name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public void SetAttributeNS(string? namespaceUri, string qualifiedName, string value)
    {
        ArgumentNullException.ThrowIfNull(qualifiedName);
        ArgumentNullException.ThrowIfNull(value);
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.SetAttributeNs(S, namespaceUri, qualifiedName, value);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>DOM <c>removeAttributeNS</c>.</summary>
    /// <param name="namespaceUri">The namespace URI; null or empty for none.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>True when the attribute existed.</returns>
    public bool RemoveAttributeNS(string? namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.RemoveAttributeNs(S, namespaceUri, localName);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    // ---- attribute nodes ----

    /// <summary>The number of attributes.</summary>
    public int AttributeCount => D.AttrCountOf(S);

    /// <summary>DOM <c>getAttributeNode</c>: the attribute node with this qualified name (ASCII case folded on an HTML element of an HTML document), or the null node. The same attribute gives the same handle every time until it is removed.</summary>
    /// <param name="name">The qualified name.</param>
    public MutableAttrNode GetAttributeNode(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return D.GetAttributeNodeByName(S, name);
    }

    /// <summary>DOM <c>getAttributeNodeNS</c>.</summary>
    /// <param name="namespaceUri">The namespace URI; null or empty for none.</param>
    /// <param name="localName">The local name.</param>
    public MutableAttrNode GetAttributeNodeNS(string? namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        return D.GetAttributeNodeNs(S, namespaceUri, localName);
    }

    /// <summary>The attribute node at a position in the element's attribute list (<c>attributes.item(i)</c>).</summary>
    /// <param name="index">From 0 to <see cref="AttributeCount"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public MutableAttrNode AttributeNodeAt(int index) => D.AttributeAt(S, index);

    /// <summary>
    /// DOM <c>setAttributeNode</c> and <c>setAttributeNodeNS</c> (the same operation): puts the attribute node into this element, replacing the attribute with the same
    /// namespace and local name in place. An attribute node of another document is adopted (it must not be in an element there).
    /// </summary>
    /// <param name="attribute">An attribute node.</param>
    /// <returns>The attribute node that was replaced, or the null node. When <paramref name="attribute"/> is already in this element, it is returned and nothing changes. After adopting from another document the returned handle for the new attribute is <see cref="GetAttributeNodeNS"/>.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InUseAttributeError"/> when the attribute is in another element.</exception>
    public MutableAttrNode SetAttributeNode(MutableAttrNode attribute)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.SetAttributeNode(S, attribute);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>DOM <c>removeAttributeNode</c>: removes the attribute from this element; the node stays valid, detached, with its value.</summary>
    /// <param name="attribute">An attribute node of this element.</param>
    /// <returns><paramref name="attribute"/>.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotFoundError"/> when it is not in this element.</exception>
    public MutableAttrNode RemoveAttributeNode(MutableAttrNode attribute)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.RemoveAttributeNode(S, attribute);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    // ---- token lists ----

    /// <summary>The <c>class</c> attribute as a DOMTokenList (<c>classList</c>).</summary>
    public MutableTokenList ClassList => new(this, "class");

    /// <summary>The <c>part</c> attribute as a DOMTokenList (<c>part</c>, CSS Shadow Parts 4.1).</summary>
    public MutableTokenList Part => new(this, "part");

    // ---- cloning ----

    /// <summary>
    /// DOM <c>cloneNode</c>. For a document node the result is the root of a new <see cref="MutableDocument"/> (see <see cref="MutableDocument.CloneDocument"/>).
    /// Otherwise as <see cref="MutableDocument.CloneNode"/>.
    /// </summary>
    /// <param name="deep">Whether to copy the descendants.</param>
    public MutableNode CloneNode(bool deep = false) => Kind == NodeKind.Document ? D.CloneDocument(deep).Root : D.CloneNode(this, deep);
}
