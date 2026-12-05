using System;
using System.Collections;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// A node of a <see cref="MutableDocument"/>: the document, a slot and a generation. It keeps referring to the same node across commits
/// until the node is released. Reads are live (they see pending edits) and belong to the writer thread; <see cref="Key"/>, equality
/// and <see cref="IsNull"/> need no synchronization.
/// </summary>
public readonly struct MutableNode : IEquatable<MutableNode>
{
    private readonly MutableDocument? _doc;
    // The index is declared after the other int on purpose: with the index in the low half of a struct passed by value, a
    // 64-bit ARM code generator has been seen to address with the whole register, so the index is kept out of the low half.
    private readonly int _gen;
    private readonly int _slot;

    internal MutableNode(MutableDocument doc, int slot, int gen)
    {
        _doc = doc;
        _slot = slot;
        _gen = gen;
    }

    /// <summary>The document, or <see langword="null"/> for the null node.</summary>
    public MutableDocument? Document => _doc;

    /// <summary>True for the default value.</summary>
    public bool IsNull => _doc is null;

    /// <summary>A value unique to this node in its document for its lifetime (slot and generation); 0 for the null node. Safe as a dictionary key from any thread.</summary>
    public ulong Key => _doc is null ? 0 : MutableDocument.Pack(_slot, _gen);

    /// <summary>The node's slot, <c>0 &lt;= Slot &lt; </c><see cref="MutableDocument.SlotCapacity"/>. An array may be indexed by it; compare <see cref="Key"/> to notice a reused slot. -1 for the null node.</summary>
    public int Slot => _doc is null ? -1 : _slot;

    internal int Generation => _gen;

    /// <summary>True when the node was released (or is the null node).</summary>
    public bool IsStale => _doc is null || !_doc.Alive(Key);

    private int S => _doc is null ? throw new ArgumentException("The node is the null node.") : _doc.Check(this);

    private MutableDocument D => _doc!;

    /// <summary>The kind of node.</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public NodeKind Kind => (NodeKind)D.KindOf(S);

    /// <summary>The element's namespace; HTML for other kinds.</summary>
    public ElementNamespace Namespace => (ElementNamespace)D.NsOf(S);

    /// <summary>The element's local name, a doctype's name or a processing instruction's target; empty otherwise.</summary>
    public string LocalName => D.LocalNameOf(S);

    /// <summary>The parent, or the null node.</summary>
    public MutableNode Parent => D.Make(D.ParentOf(S));

    /// <summary>The first child, or the null node.</summary>
    public MutableNode FirstChild => D.Make(D.FirstOf(S));

    /// <summary>The last child, or the null node.</summary>
    public MutableNode LastChild => D.Make(D.LastOf(S));

    /// <summary>The next sibling, or the null node.</summary>
    public MutableNode NextSibling => D.Make(D.NextOf(S));

    /// <summary>The previous sibling, or the null node.</summary>
    public MutableNode PreviousSibling => D.Make(D.PrevOf(S));

    /// <summary>True when the node can be reached from the document root through parents.</summary>
    public bool IsConnected => D.IsConnectedSlot(S);

    /// <summary>The content fragment of a <c>template</c> element, or the null node.</summary>
    public MutableNode TemplateContent => D.Make(D.AuxOf(S));

    /// <summary>The children in order; allocates nothing.</summary>
    public ChildEnumerable Children => new(this);

    /// <summary>The value of the attribute with no namespace and this name (ASCII case-insensitive on HTML elements), or <see langword="null"/>.</summary>
    /// <param name="name">The attribute name.</param>
    public string? GetAttribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return D.AttrValue(S, name);
    }

    /// <summary>True when the attribute with no namespace and this name exists.</summary>
    /// <param name="name">The attribute name.</param>
    public bool HasAttribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return D.FindAttrByName(S, name) >= 0;
    }

    /// <summary>The attributes in order.</summary>
    public MutableAttributes Attributes => new(D, S);

    /// <summary>The characters of a text node, comment or processing instruction; empty for other kinds.</summary>
    public string Data => D.IsCharacterData(S) ? D.DataOf(S) : string.Empty;

    /// <summary>The DOM <c>textContent</c>: the data of character data, otherwise the data of all descendant text nodes concatenated (not into <c>template</c> content).</summary>
    public string TextContent => D.TextContentOf(S);

    // ---- structure ----

    /// <summary>Appends <paramref name="child"/> (moving it if it has a parent; a fragment inserts its children).</summary>
    /// <param name="child">The node to insert.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException">The insertion is not allowed (hierarchy, wrong document, stale node, depth).</exception>
    public MutableNode AppendChild(MutableNode child)
    {
        int p = S;
        D.InsertNode(p, D.Check(child), -1);
        return child;
    }

    /// <summary>Inserts <paramref name="child"/> as the first child.</summary>
    /// <param name="child">The node to insert.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException">As for <see cref="AppendChild"/>.</exception>
    public MutableNode PrependChild(MutableNode child)
    {
        int p = S;
        D.InsertNode(p, D.Check(child), D.FirstOf(p));
        return child;
    }

    /// <summary>Inserts <paramref name="child"/> before <paramref name="reference"/> (DOM <c>insertBefore</c>).</summary>
    /// <param name="child">The node to insert.</param>
    /// <param name="reference">A child of this node, or the null node to append.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException">As for <see cref="AppendChild"/>, and <see cref="DomExceptionKind.NotFound"/> when <paramref name="reference"/> is not a child.</exception>
    public MutableNode InsertBefore(MutableNode child, MutableNode reference)
    {
        int p = S;
        D.InsertNode(p, D.Check(child), reference.IsNull ? -1 : D.CheckChild(reference));
        return child;
    }

    /// <summary>Replaces a child with a node (DOM <c>replaceChild</c>).</summary>
    /// <param name="newChild">The node to insert.</param>
    /// <param name="oldChild">The child to replace.</param>
    /// <returns><paramref name="oldChild"/>, now detached.</returns>
    /// <exception cref="DomException">As for <see cref="InsertBefore"/>.</exception>
    public MutableNode ReplaceChild(MutableNode newChild, MutableNode oldChild)
    {
        int p = S;
        D.ReplaceNode(p, D.Check(newChild), D.CheckChild(oldChild));
        return oldChild;
    }

    /// <summary>Removes a child; it stays valid and detached until released.</summary>
    /// <param name="child">A child of this node.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotFound"/> when it is not a child.</exception>
    public MutableNode RemoveChild(MutableNode child)
    {
        int p = S;
        D.RemoveNode(p, D.CheckChild(child));
        return child;
    }

    /// <summary>Removes the node from its parent (DOM <c>ChildNode.remove()</c>); does nothing when it has none.</summary>
    /// <exception cref="DomException">The node was released.</exception>
    public void Remove()
    {
        int s = S;
        int p = D.ParentOf(s);
        if (p >= 0)
        {
            D.RemoveNode(p, s);
        }
    }

    /// <summary>Replaces all children with <paramref name="nodes"/> (DOM <c>replaceChildren</c>); nothing changes when one is not allowed.</summary>
    /// <param name="nodes">The new children; fragments insert their children.</param>
    /// <exception cref="DomException">As for <see cref="AppendChild"/>; a document's children cannot be replaced this way.</exception>
    public void ReplaceChildren(ReadOnlySpan<MutableNode> nodes)
    {
        int p = S;
        var slots = new int[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            slots[i] = D.Check(nodes[i]);
        }

        D.ReplaceAllChildren(p, slots);
    }

    /// <summary>Sets the DOM <c>textContent</c>: the data of character data, or all children replaced by one text node (none for the empty string).</summary>
    /// <param name="text">The text.</param>
    /// <exception cref="DomException">A limit would be exceeded.</exception>
    public void SetTextContent(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        D.SetText(S, text);
    }

    /// <summary>Replaces the children with the nodes the HTML fragment parser makes from <paramref name="html"/> in this element's context (a template's content for a template).</summary>
    /// <param name="html">The markup; scripts stay inert text.</param>
    /// <exception cref="DomException">The node is not an element, or a limit would be exceeded.</exception>
    /// <exception cref="HtmlLimitExceededException">The markup exceeds the fragment limits.</exception>
    public void SetInnerHtml(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        D.SetInnerHtml(S, html);
    }

    /// <summary>Parses markup in the right context and inserts the nodes at <paramref name="position"/> (DOM Parsing <c>insertAdjacentHTML</c>).</summary>
    /// <param name="position">Where to insert.</param>
    /// <param name="html">The markup.</param>
    /// <exception cref="DomException">The node is not an element, or has no element parent for <see cref="InsertPosition.BeforeBegin"/>/<see cref="InsertPosition.AfterEnd"/>.</exception>
    public void InsertAdjacentHtml(InsertPosition position, string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        D.InsertAdjacentHtml(S, position, html);
    }

    // ---- attributes ----

    /// <summary>Sets an attribute with no namespace. On an HTML element the name is lower-cased (ASCII); an existing attribute keeps its position, a new one goes last; an equal value changes nothing.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> or <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public void SetAttribute(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        D.SetAttrValue(S, AttributeNamespace.None, name, value);
    }

    /// <summary>Sets an attribute in a namespace (<c>xlink:href</c> on an SVG element is namespace XLink, local name <c>href</c>).</summary>
    /// <param name="ns">The attribute namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> or <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public void SetAttribute(AttributeNamespace ns, string localName, string value)
    {
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(value);
        D.SetAttrValue(S, ns, localName, value);
    }

    /// <summary>Removes the attribute with no namespace and this name.</summary>
    /// <param name="name">The attribute name.</param>
    /// <returns>True when it existed.</returns>
    public bool RemoveAttribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return D.RemoveAttrByName(S, name);
    }

    /// <summary>DOM <c>toggleAttribute</c>: adds the attribute with an empty value when absent, removes it when present, or forces one outcome.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="force">True to make it present, false to make it absent, <see langword="null"/> to flip.</param>
    /// <returns>True when the attribute is present afterwards.</returns>
    public bool ToggleAttribute(string name, bool? force = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        int s = S;
        bool has = D.FindAttrByName(s, name) >= 0;
        bool want = force ?? !has;
        if (want && !has)
        {
            D.SetAttrValue(s, AttributeNamespace.None, name, string.Empty);
        }
        else if (!want && has)
        {
            D.RemoveAttrByName(s, name);
        }

        return want;
    }

    // ---- inline style ----

    /// <summary>Sets one declaration in the <c>style</c> attribute through the editor's declaration helpers; the other declarations keep their text.</summary>
    /// <param name="property">The property name.</param>
    /// <param name="value">The value.</param>
    /// <param name="important">Whether the declaration is <c>!important</c>.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> when the declaration cannot be written.</exception>
    public void SetStyleProperty(string property, string value, bool important = false) => D.SetStyleProp(S, property, value, important);

    /// <summary>Removes one declaration from the <c>style</c> attribute; does nothing when it is not declared.</summary>
    /// <param name="property">The property name.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for a malformed property name.</exception>
    public void RemoveStyleProperty(string property) => D.RemoveStyleProp(S, property);

    // ---- class list ----

    /// <summary>Adds a class token (DOMTokenList <c>add</c>).</summary>
    /// <param name="token">A token without whitespace.</param>
    /// <returns>True when the token was added.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty token or one with whitespace.</exception>
    public bool AddClass(string token) => D.ClassEdit(S, token, 0, null);

    /// <summary>Removes a class token (DOMTokenList <c>remove</c>).</summary>
    /// <param name="token">A token without whitespace.</param>
    /// <returns>True when the token was removed.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty token or one with whitespace.</exception>
    public bool RemoveClass(string token) => D.ClassEdit(S, token, 1, null);

    /// <summary>Toggles a class token (DOMTokenList <c>toggle</c>).</summary>
    /// <param name="token">A token without whitespace.</param>
    /// <param name="force">True to make it present, false to make it absent, <see langword="null"/> to flip.</param>
    /// <returns>True when the token is present afterwards.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty token or one with whitespace.</exception>
    public bool ToggleClass(string token, bool? force = null) => D.ClassEdit(S, token, 2, force);

    /// <summary>True when the class attribute holds the token.</summary>
    /// <param name="token">A token without whitespace.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty token or one with whitespace.</exception>
    public bool HasClass(string token) => D.ClassEdit(S, token, 3, null);

    // ---- character data ----

    /// <summary>Sets the data of a text node, comment or processing instruction; an equal value leaves the data as it is (a mutation observer still gets its record, as the DOM Standard's "replace data" queues one).</summary>
    /// <param name="data">The new characters.</param>
    /// <exception cref="DomException">The node has no character data, or a limit would be exceeded.</exception>
    public void SetData(string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        D.SetData(S, data);
    }

    /// <summary>DOM <c>appendData</c>: adds characters at the end of the data.</summary>
    /// <param name="data">The characters to add.</param>
    /// <exception cref="DomException">The node has no character data, or a limit would be exceeded.</exception>
    public void AppendData(string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        D.ReplaceData(S, int.MaxValue, 0, data);
    }

    /// <summary>DOM <c>insertData</c>: inserts characters at a UTF-16 offset.</summary>
    /// <param name="offset">The offset, from 0 to the length of the data.</param>
    /// <param name="data">The characters to insert.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.IndexSizeError"/> when the offset is past the end; also as for <see cref="AppendData"/>.</exception>
    public void InsertData(int offset, string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        D.ReplaceData(S, offset, 0, data);
    }

    /// <summary>DOM <c>deleteData</c>: removes up to <paramref name="count"/> characters from a UTF-16 offset.</summary>
    /// <param name="offset">The offset, from 0 to the length of the data.</param>
    /// <param name="count">How many characters to remove; more than there are removes to the end.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.IndexSizeError"/> when the offset is past the end; also as for <see cref="AppendData"/>.</exception>
    public void DeleteData(int offset, int count) => D.ReplaceData(S, offset, count, string.Empty);

    /// <summary>DOM <c>replaceData</c>: replaces up to <paramref name="count"/> characters from a UTF-16 offset with <paramref name="data"/>.</summary>
    /// <param name="offset">The offset, from 0 to the length of the data.</param>
    /// <param name="count">How many characters to replace; more than there are replaces to the end.</param>
    /// <param name="data">The replacement.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.IndexSizeError"/> when the offset is past the end; also as for <see cref="AppendData"/>.</exception>
    public void ReplaceData(int offset, int count, string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        D.ReplaceData(S, offset, count, data);
    }

    /// <summary>DOM <c>normalize</c>: removes empty text nodes below this node and merges runs of adjacent text nodes into the first of each run (not inside <c>template</c> content).</summary>
    /// <exception cref="DomException">A limit would be exceeded.</exception>
    public void Normalize() => D.Normalize(S);

    /// <inheritdoc/>
    public bool Equals(MutableNode other) => ReferenceEquals(_doc, other._doc) && _slot == other._slot && _gen == other._gen;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is MutableNode n && Equals(n);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_slot, _gen);

    /// <summary>Equality.</summary>
    public static bool operator ==(MutableNode left, MutableNode right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(MutableNode left, MutableNode right) => !left.Equals(right);

    /// <inheritdoc/>
    public override string ToString() => _doc is null ? "(null)" : "#" + _slot + "/" + _gen;

    /// <summary>The children of a node, for <see langword="foreach"/>.</summary>
    public readonly struct ChildEnumerable : IEnumerable<MutableNode>
    {
        private readonly MutableNode _parent;

        internal ChildEnumerable(MutableNode parent) => _parent = parent;

        /// <summary>The enumerator.</summary>
        public Enumerator GetEnumerator() => new(_parent);

        IEnumerator<MutableNode> IEnumerable<MutableNode>.GetEnumerator() => GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Walks the child list; edits during the walk are the caller's to reason about.</summary>
        public struct Enumerator : IEnumerator<MutableNode>
        {
            private readonly MutableNode _parent;
            private MutableNode _current;
            private bool _started;

            internal Enumerator(MutableNode parent)
            {
                _parent = parent;
                _current = default;
                _started = false;
            }

            /// <summary>The current child.</summary>
            public readonly MutableNode Current => _current;

            readonly object IEnumerator.Current => _current;

            /// <summary>Moves to the next child.</summary>
            public bool MoveNext()
            {
                _current = _started ? _current.NextSibling : _parent.FirstChild;
                _started = true;
                return !_current.IsNull;
            }

            /// <summary>Not supported.</summary>
            public readonly void Reset() => throw new NotSupportedException();

            /// <summary>Does nothing.</summary>
            public readonly void Dispose()
            {
            }
        }
    }
}

/// <summary>One attribute of a <see cref="MutableNode"/> at the time it was read.</summary>
/// <param name="Namespace">The attribute namespace.</param>
/// <param name="LocalName">The local name.</param>
/// <param name="Value">The value.</param>
public readonly record struct MutableAttr(AttributeNamespace Namespace, string LocalName, string Value);

/// <summary>The attributes of an element, in order.</summary>
public readonly struct MutableAttributes : IEnumerable<MutableAttr>
{
    private readonly MutableDocument _doc;
    private readonly int _slot;

    internal MutableAttributes(MutableDocument doc, int slot)
    {
        _doc = doc;
        _slot = slot;
    }

    /// <summary>The number of attributes.</summary>
    public int Count => _doc.AttrCountOf(_slot);

    /// <summary>The attribute at an index.</summary>
    /// <param name="index">0 up to <see cref="Count"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is out of range.</exception>
    public MutableAttr this[int index] => _doc.AttrAt(_slot, index);

    /// <summary>The enumerator.</summary>
    public IEnumerator<MutableAttr> GetEnumerator()
    {
        int n = Count;
        for (int i = 0; i < n; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
