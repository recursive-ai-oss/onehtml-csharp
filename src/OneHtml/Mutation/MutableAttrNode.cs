using System;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// An attribute node (DOM <c>Attr</c>): a handle that stays the same attribute while its value changes, while it moves between
/// elements, and after it is removed (then it is detached and keeps its name and value). Get one with
/// <see cref="MutableNode.GetAttributeNode"/>, <see cref="MutableNode.GetAttributeNodeNS"/>, <see cref="MutableNode.AttributeNodeAt"/>,
/// <see cref="MutableDocument.CreateAttribute"/> or <see cref="MutableDocument.CreateAttributeNS"/>. Reads are live and belong to the writer thread.
/// </summary>
/// <remarks>
/// An attribute row gets an identity only when a handle is asked for it, so an element whose attributes are never taken as nodes pays nothing. A
/// handle for an attribute somebody removed stays valid until <see cref="MutableDocument.ReleaseAttribute"/> frees it.
/// </remarks>
public readonly struct MutableAttrNode : IEquatable<MutableAttrNode>
{
    private readonly MutableDocument? _doc;
    // The index is declared after the other int on purpose; see MutableNode.
    private readonly int _gen;
    private readonly int _idx;

    internal MutableAttrNode(MutableDocument doc, int idx, int gen)
    {
        _doc = doc;
        _idx = idx;
        _gen = gen;
    }

    internal int Index => _idx;

    internal int Generation => _gen;

    /// <summary>The document, or <see langword="null"/> for the null node.</summary>
    public MutableDocument? Document => _doc;

    /// <summary>True for the default value.</summary>
    public bool IsNull => _doc is null;

    /// <summary>A value unique to this attribute node in its document for its lifetime; 0 for the null node. Safe as a dictionary key from any thread.</summary>
    public ulong Key => _doc is null ? 0 : MutableDocument.Pack(_idx, _gen);

    /// <summary>True when the node was released (or is the null node).</summary>
    public bool IsStale => _doc is null || !_doc.AttrAlive(_idx, _gen);

    private int I => _doc is null ? throw new ArgumentException("The attribute node is the null node.") : _doc.AttrCheck(this);

    /// <summary>The local name: without the prefix.</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public string LocalName => _doc!.AttrLocalName(I);

    /// <summary>The qualified name, <c>prefix:localName</c> or the local name (<c>Attr.name</c>).</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public string Name => _doc!.AttrQualifiedNameOf(I);

    /// <summary>The namespace URI, or <see langword="null"/> for none.</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public string? NamespaceUri => _doc!.AttrNamespaceUri(I);

    /// <summary>The namespace prefix, or <see langword="null"/>.</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public string? Prefix => _doc!.AttrPrefixOfNode(I);

    /// <summary>The element the attribute is in, or the null node for a detached attribute (<c>Attr.ownerElement</c>).</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public MutableNode OwnerElement => _doc!.AttrOwner(I);

    /// <summary>The value (<c>Attr.value</c>). Setting it on an attribute in an element changes the element's attribute, with the same records, hooks and limits as <see cref="MutableNode.SetAttribute(string, string)"/>.</summary>
    /// <exception cref="DomException">The node was released, or a limit would be exceeded.</exception>
    public string Value
    {
        get => _doc!.AttrValueOfNode(I);
        set => _doc!.SetAttrNodeValue(I, value);
    }

    /// <summary>DOM <c>cloneNode</c>: a detached attribute node of the same document with the same name, namespace, prefix and value.</summary>
    /// <exception cref="DomException">The node was released, or a limit would be exceeded.</exception>
    public MutableAttrNode CloneNode() => _doc!.ImportNode(this);

    /// <summary>DOM <c>lookupNamespaceURI</c>: the namespace bound to <paramref name="prefix"/> in the scope of the owner element, or <see langword="null"/> (also for a detached attribute).</summary>
    /// <param name="prefix">A prefix, or null for the default namespace.</param>
    public string? LookupNamespaceUri(string? prefix) => MutableDocument.LocateNamespaceOfAttr(this, string.IsNullOrEmpty(prefix) ? null : prefix);

    /// <summary>DOM <c>lookupPrefix</c> in the scope of the owner element.</summary>
    /// <param name="namespaceUri">A namespace URI.</param>
    public string? LookupPrefix(string? namespaceUri) => string.IsNullOrEmpty(namespaceUri) ? null : MutableDocument.LocatePrefixOfAttr(this, namespaceUri);

    /// <summary>DOM <c>isDefaultNamespace</c> in the scope of the owner element.</summary>
    /// <param name="namespaceUri">A namespace URI, or null.</param>
    public bool IsDefaultNamespace(string? namespaceUri) => string.Equals(MutableDocument.LocateNamespaceOfAttr(this, null), string.IsNullOrEmpty(namespaceUri) ? null : namespaceUri, StringComparison.Ordinal);

    /// <summary>DOM <c>isEqualNode</c>: the same namespace, local name and value (the prefix is not compared).</summary>
    /// <param name="other">An attribute node.</param>
    public bool IsEqualNode(MutableAttrNode other) => !other.IsNull && MutableDocument.AttrsEqual(this, other);

    /// <summary>DOM <c>compareDocumentPosition</c> of this attribute to <paramref name="other"/>; see <see cref="MutableNode.CompareDocumentPosition(MutableNode)"/>.</summary>
    /// <param name="other">A node.</param>
    /// <returns>The <see cref="DocumentPosition"/> bits, as DOM 4.4 defines them for attributes.</returns>
    public DocumentPosition CompareDocumentPosition(MutableNode other) => MutableDocument.ComparePositions(this, default, default, other);

    /// <summary>DOM <c>compareDocumentPosition</c> of this attribute to another attribute.</summary>
    /// <param name="other">An attribute node.</param>
    /// <returns>The <see cref="DocumentPosition"/> bits.</returns>
    public DocumentPosition CompareDocumentPosition(MutableAttrNode other) => MutableDocument.ComparePositions(this, default, other, default);

    /// <inheritdoc/>
    public bool Equals(MutableAttrNode other) => ReferenceEquals(_doc, other._doc) && _idx == other._idx && _gen == other._gen;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is MutableAttrNode n && Equals(n);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_idx, _gen);

    /// <summary>Equality.</summary>
    public static bool operator ==(MutableAttrNode left, MutableAttrNode right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(MutableAttrNode left, MutableAttrNode right) => !left.Equals(right);

    /// <inheritdoc/>
    public override string ToString() => _doc is null ? "(null)" : "@" + _idx + "/" + _gen;
}
