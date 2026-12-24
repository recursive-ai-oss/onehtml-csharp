using System;
using RecursiveAI.OneHtml.Css;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// A node of a <see cref="MutableDocument"/>: the document, a slot and a generation. It keeps referring to the same node across commits
/// until the node is released. Reads are live (they see pending edits) and belong to the writer thread; <see cref="Key"/>, equality
/// and <see cref="IsNull"/> need no synchronization.
/// </summary>
public readonly partial struct MutableNode : IEquatable<MutableNode>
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

    // The slot of a node known not to be the null node.
    internal int RawSlot => _slot;

    /// <summary>True when the node was released (or is the null node).</summary>
    public bool IsStale => _doc is null || !_doc.Alive(Key);

    // Every read goes through this, so the usual case is small enough to be inlined into the reading member; what refuses a node is
    // kept out of it.
    private int S => _doc is not null && _doc.IsLiveSlot(_slot, _gen) ? _slot : Refuse();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Refuse() => _doc is null ? throw new ArgumentException("The node is the null node.") : _doc.Check(this);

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

    /// <summary>The length of <see cref="Data"/> in UTF-16 code units, without making the string.</summary>
    public int DataLength => D.IsCharacterData(S) ? D.DataSpanOf(S).Length : 0;

    /// <summary>
    /// True for character data (a text node, a CDATA section, a comment or a processing instruction) whose <see cref="Data"/> is empty or holds only
    /// ASCII whitespace (Infra: TAB, LF, FF, CR and SPACE; not U+00A0 or other Unicode spaces). False for every other kind of node. Makes no string.
    /// </summary>
    public bool IsDataWhitespace => D.IsCharacterData(S) && !D.DataSpanOf(S).ContainsAnyExcept(Node.AsciiWhitespace);

    /// <summary>The DOM <c>textContent</c>: the data of character data, otherwise the data of all descendant text nodes concatenated (not into <c>template</c> content).</summary>
    public string TextContent => D.TextContentOf(S);

    /// <summary>
    /// For an HTML or SVG <c>script</c> element that <see cref="Parsing.IncrementalParser"/> inserted from the page source:
    /// the line and column, both starting at 1, of the first character after its start tag, which is where an HTML script's
    /// text starts. A host adds them to the positions it gets inside the script's text to report errors in the page.
    /// </summary>
    /// <value>
    /// <see langword="null"/> for every other node: an element that is not a script, a script whose start tag
    /// <c>document.write</c> wrote (all of them in a document opened by <c>document.open</c>), one made, cloned or imported
    /// by a script, one parsed as a fragment (<c>innerHTML</c>) and one in a document made from a parsed
    /// <see cref="Document"/>.
    /// </value>
    /// <remarks>
    /// The position is that of the start tag in the source and does not change: not when the element is moved or
    /// adopted (<c>AdoptNode</c> returns a new handle that has it), and not when its text is changed, so it describes the
    /// text the parser gave the element.
    /// </remarks>
    public SourcePosition? ScriptTextPosition => D.ScriptTextPositionOf(S);

    /// <summary>
    /// The node's custom element registry (<c>Element.customElementRegistry</c>, <c>ShadowRoot.customElementRegistry</c>, <c>Document.customElementRegistry</c>):
    /// the document's global registry unless one was given or the registry is null. Null for a node that has none (text, comments, fragments).
    /// </summary>
    public CustomElementRegistry? CustomElementRegistry => D.GetCustomElementRegistry(this);

    /// <summary><c>getElementById</c> of a tree scope: the first element in tree order below this node (a document, fragment, shadow root or element) whose id is exactly <paramref name="id"/>, or the null node. Never looks into a shadow root or template content. For a document, fragment or shadow root the answer comes from a table kept current as nodes are inserted, removed and re-identified (built on the first call for that tree), so it costs the same however large the tree is; for an element it walks the subtree.</summary>
    /// <param name="id">An id; the empty string never matches.</param>
    public MutableNode GetElementById(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (id.Length == 0)
        {
            return default;
        }

        // The root of a tree scope is answered from the id table the document keeps current; an element walks its own subtree.
        int self = S;
        if (D.KindOf(self) is (byte)NodeKind.Document or (byte)NodeKind.DocumentFragment or (byte)NodeKind.ShadowRoot)
        {
            return D.Make(D.FirstElementWithId(self, id));
        }

        for (MutableNode n = FirstChild; !n.IsNull;)
        {
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            if (!n.FirstChild.IsNull)
            {
                n = n.FirstChild;
                continue;
            }

            while (!n.IsNull && n.NextSibling.IsNull)
            {
                n = n.Parent;
                if (n.IsNull || n == this)
                {
                    return default;
                }
            }

            n = n.NextSibling;
        }

        return default;
    }

    // ---- shadow DOM ----

    /// <summary>On a shadow host, its shadow root in either mode; otherwise the null node.</summary>
    public MutableNode ShadowRoot => D.Make(D.RootOfHost(S));

    /// <summary>True for an element that has a shadow root.</summary>
    public bool IsShadowHost => D.RootOfHost(S) >= 0;

    /// <summary>True for a shadow root.</summary>
    public bool IsShadowRoot => D.KindOf(S) == (byte)NodeKind.ShadowRoot;

    /// <summary>True for an HTML <c>slot</c> element, wherever it is.</summary>
    public bool IsSlot => D.IsSlotElement(S);

    /// <summary>For a shadow root, its host; the null node otherwise.</summary>
    public MutableNode Host => D.Make(D.HostOfRoot(S));

    /// <summary>For a shadow root, its mode; <c>Open</c> otherwise.</summary>
    public ShadowRootMode ShadowRootMode => D.RootFlag(S, Dom.ShadowBits.Closed) ? ShadowRootMode.Closed : ShadowRootMode.Open;

    /// <summary>For a shadow root, its delegates focus flag.</summary>
    public bool DelegatesFocus => D.RootFlag(S, Dom.ShadowBits.DelegatesFocus);

    /// <summary>For a shadow root, its slot assignment mode.</summary>
    public SlotAssignmentMode SlotAssignment => D.RootFlag(S, Dom.ShadowBits.Manual) ? SlotAssignmentMode.Manual : SlotAssignmentMode.Named;

    /// <summary>
    /// For a shadow root, its reference target (<c>ShadowRoot.referenceTarget</c>): the id of the element of the root that a reference to the
    /// host by id stands for (see <see cref="RecursiveAI.OneHtml.Node.ResolveReferenceTarget"/>). <see langword="null"/> means none and the empty string
    /// makes the reference unresolved. Setting it on a node that is not a shadow root throws.
    /// </summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.HierarchyRequest"/> when the node is not a shadow root.</exception>
    public string? ReferenceTarget
    {
        get => D.RefTargetOf(S);
        set => D.ChangeRefTarget(S, value);
    }

    /// <summary>Sets <see cref="ReferenceTarget"/>; for call chains such as <c>host.ShadowRoot.SetReferenceTarget("id")</c>, where the property setter cannot be used on a returned value.</summary>
    /// <param name="value">The id, the empty string, or <see langword="null"/> for none.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.HierarchyRequest"/> when the node is not a shadow root.</exception>
    public void SetReferenceTarget(string? value) => D.ChangeRefTarget(S, value);

    /// <summary>For a shadow root, its clonable flag.</summary>
    public bool Clonable => D.RootFlag(S, Dom.ShadowBits.Clonable);

    /// <summary>For a shadow root, its serializable flag.</summary>
    public bool Serializable => D.RootFlag(S, Dom.ShadowBits.Serializable);

    /// <summary>For a shadow root, whether it came from a <c>template shadowrootmode</c> and has not been through <see cref="AttachShadow"/> since.</summary>
    public bool IsDeclarativeShadowRoot => D.RootFlag(S, Dom.ShadowBits.Declarative);

    /// <summary>The shadow root whose tree this node is in, or the null node.</summary>
    public MutableNode ContainingShadowRoot
    {
        get
        {
            int r = D.TreeRootOf(S);
            return D.KindOf(r) == (byte)NodeKind.ShadowRoot ? D.Make(r) : default;
        }
    }

    /// <summary>DOM <c>getRootNode({ composed })</c>: the root of the tree; with <paramref name="composed"/>, shadow roots are followed to their hosts.</summary>
    /// <param name="composed">Whether to cross shadow boundaries.</param>
    public MutableNode GetRootNode(bool composed = false)
    {
        int r = D.TreeRootOf(S);
        int guard = 0;
        while (composed && D.KindOf(r) == (byte)NodeKind.ShadowRoot && D.HostOfRoot(r) >= 0 && guard++ < 1_000_000)
        {
            r = D.TreeRootOf(D.HostOfRoot(r));
        }

        return D.Make(r);
    }

    /// <summary>
    /// <c>Element.attachShadow</c> (DOM 4.9 "attach a shadow root"). On a host whose root was made by a <c>template shadowrootmode</c> and has the same mode,
    /// the existing root is emptied, no longer counts as declarative, and is returned.
    /// </summary>
    /// <param name="init">The mode and flags of the root.</param>
    /// <returns>The shadow root.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not an HTML element with a valid shadow host name, its custom element definition disables shadow roots (<see cref="MutableDocument.CustomElementDisablesShadow"/>), or it already has a root that is not a declarative one of the same mode.</exception>
    public MutableNode AttachShadow(ShadowRootInit init)
    {
        ArgumentNullException.ThrowIfNull(init);
        return D.AttachShadowRoot(S, init, declarative: false);
    }

    /// <summary>
    /// For a shadow root, the raw <c>shadowrootadoptedstylesheets</c> value it was made with (see <see cref="Node.AdoptedStyleSheetSpecifiers"/>), or
    /// <see langword="null"/>. It is what serialization writes; changing <see cref="AdoptedStyleSheets"/> does not change it.
    /// </summary>
    public string? AdoptedStyleSheetSpecifiers => Kind == NodeKind.ShadowRoot ? D.AdoptedSpecsOf(S) : null;

    /// <summary>
    /// The constructed style sheets this document node or shadow root has adopted (<c>adoptedStyleSheets</c>), applied after its own sheets in this order.
    /// Empty by default. They are not part of a commit's change set: make styles from <see cref="MutableDocument.CreateStyleSourceOptions"/> after changing them.
    /// </summary>
    /// <exception cref="InvalidOperationException">Set on a node that is neither the document nor a shadow root.</exception>
    /// <exception cref="ArgumentNullException">Set to null, or a null sheet in the list.</exception>
    public IReadOnlyList<ConstructedStyleSheet> AdoptedStyleSheets
    {
        get => D.AdoptedOf(S);
        set
        {
            if (Kind is not (NodeKind.Document or NodeKind.ShadowRoot))
            {
                throw new InvalidOperationException("Only a document or a shadow root adopts style sheets.");
            }

            D.SetAdopted(S, value);
        }
    }

    /// <summary>
    /// A style sheet the host set directly on this <c>style</c> or <c>link</c> element, or null (the default). On a <c>style</c> element it replaces the sheet
    /// parsed from the element's text, which stays as it is (CSSOM <c>insertRule</c>, <c>deleteRule</c> and <c>replaceSync</c> on its sheet: the host
    /// keeps the rules and sets the new text here). On a <c>link</c> element it is the sheet that arrived for it, used without the style source options'
    /// resolver. Setting it is reported in the next commit's <see cref="DocumentChanges.AdoptedStyleSheetsChanged"/>, and a restyle then re-matches only
    /// what the old and new rules reach. Make styles for a new snapshot from <see cref="MutableDocument.CreateStyleSourceOptions"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Set on a node that is not an element.</exception>
    public ElementSheet? OwnSheet
    {
        get => D.OwnSheetOf(S);
        set
        {
            if (Kind != NodeKind.Element)
            {
                throw new InvalidOperationException("Only an element can hold a style sheet.");
            }

            D.SetOwnSheet(S, value);
        }
    }

    /// <summary>For an element or text node that is a child of a shadow host, the slot it is assigned to (live); the null node otherwise.</summary>
    public MutableNode AssignedSlot => D.Make(D.AssignedSlotOf(S));

    /// <summary>The <c>assignedSlot</c> getter of script: <see cref="AssignedSlot"/>, but the null node for a slot in a closed shadow root.</summary>
    /// <param name="openOnly">True for the script view.</param>
    public MutableNode GetAssignedSlot(bool openOnly)
    {
        MutableNode slot = AssignedSlot;
        return openOnly && !slot.IsNull && slot.ContainingShadowRoot.ShadowRootMode == ShadowRootMode.Closed ? default : slot;
    }

    /// <summary><c>HTMLSlotElement.assignedNodes</c>: the nodes assigned to this slot; with <paramref name="flatten"/>, nested slots are replaced by what they hold and an empty slot yields its fallback content.</summary>
    /// <param name="flatten">Whether to flatten.</param>
    public IReadOnlyList<MutableNode> GetAssignedNodes(bool flatten = false) => D.AssignedNodesOf(S, flatten);

    /// <summary><c>HTMLSlotElement.assignedElements</c>: <see cref="GetAssignedNodes"/> without text nodes.</summary>
    /// <param name="flatten">Whether to flatten.</param>
    public IReadOnlyList<MutableNode> GetAssignedElements(bool flatten = false)
    {
        var list = new List<MutableNode>();
        foreach (MutableNode n in D.AssignedNodesOf(S, flatten))
        {
            if (n.Kind == NodeKind.Element)
            {
                list.Add(n);
            }
        }

        return list;
    }

    /// <summary>
    /// <c>HTMLSlotElement.assign</c> (DOM 4.2.2): sets the nodes manually assigned to this slot, in order. Only elements and text nodes count; the rest are
    /// ignored. A node takes effect when its parent is the host of a shadow root in manual mode and this slot is in that root.
    /// </summary>
    /// <param name="nodes">The nodes.</param>
    /// <exception cref="DomException">This is not a slot, or a node was released.</exception>
    public void Assign(params MutableNode[] nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        D.AssignManually(S, nodes);
    }

    // ---- structure ----

    /// <summary>Appends <paramref name="child"/> (moving it if it has a parent; a fragment inserts its children).</summary>
    /// <param name="child">The node to insert.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException">The insertion is not allowed (hierarchy, wrong document, stale node, depth).</exception>
    public MutableNode AppendChild(MutableNode child)
    {
        int p = S;
        bool ceOwn = D.CeBegin(false);
        try
        {
            int c = D.ChildForInsert(child, p, -1, -1, out Action? commit);
            commit?.Invoke();
            D.InsertNode(p, c, -1);
            return D.FinishForeignInsert(child, c, commit is not null);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Inserts <paramref name="child"/> as the first child.</summary>
    /// <param name="child">The node to insert.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException">As for <see cref="AppendChild"/>.</exception>
    public MutableNode PrependChild(MutableNode child)
    {
        int p = S;
        bool ceOwn = D.CeBegin(false);
        try
        {
            int c = D.ChildForInsert(child, p, D.FirstOf(p), -1, out Action? commit);
            commit?.Invoke();
            D.InsertNode(p, c, D.FirstOf(p));
            return D.FinishForeignInsert(child, c, commit is not null);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Inserts <paramref name="child"/> before <paramref name="reference"/> (DOM <c>insertBefore</c>).</summary>
    /// <param name="child">The node to insert.</param>
    /// <param name="reference">A child of this node, or the null node to append.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException">As for <see cref="AppendChild"/>, and <see cref="DomExceptionKind.NotFound"/> when <paramref name="reference"/> is not a child.</exception>
    public MutableNode InsertBefore(MutableNode child, MutableNode reference)
    {
        int p = S;
        bool ceOwn = D.CeBegin(false);
        try
        {
            int r = reference.IsNull ? -1 : D.CheckChild(reference);
            int c = D.ChildForInsert(child, p, r, -1, out Action? commit);
            commit?.Invoke();
            D.InsertNode(p, c, r);
            return D.FinishForeignInsert(child, c, commit is not null);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>
    /// Moves a node of this document to be a child of this node, before <paramref name="child"/>, without removing it first (DOM
    /// <c>moveBefore</c>, the "move" algorithm). The node stays connected, so focus, form control state, the states a host set on it (open
    /// popover, modal dialog) and its identity are kept; live ranges and node iterators are adjusted as for a removal and an insertion,
    /// mutation observers get one record for each place, custom elements get <c>connectedMoveCallback</c> (or disconnected and connected),
    /// and the commit lists the node in <see cref="DocumentChanges.Moved"/>. Removing, insertion and children changed steps do not run;
    /// <see cref="MutationHooks.MovingSteps"/> does.
    /// </summary>
    /// <param name="node">The element, text, comment or processing instruction to move; it must have the same shadow-including root as this node, connected or not.</param>
    /// <param name="child">A child of this node, or the null node to append. When it is <paramref name="node"/> itself, the node keeps its place.</param>
    /// <returns><paramref name="node"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="node"/> is the null node.</exception>
    /// <exception cref="DomException">
    /// <see cref="DomExceptionKind.HierarchyRequestError"/> when the two roots differ, the node is this node or an ancestor of it, is not an
    /// element or character data, or would break the child rules of a document, or this node cannot have children;
    /// <see cref="DomExceptionKind.NotFoundError"/> when <paramref name="child"/> is not a child of this node. Nothing changes when it throws.
    /// </exception>
    public MutableNode MoveBefore(MutableNode node, MutableNode child)
    {
        int p = S;
        bool ceOwn = D.CeBegin(false);
        try
        {
            int n = !node.IsNull && !ReferenceEquals(node.Document, D) ? -1 : D.Check(node);
            int c = child.IsNull ? -1 : !ReferenceEquals(child.Document, D) ? -2 : D.Check(child);
            D.MoveNode(p, n, c);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }

        return node;
    }

    /// <summary>Replaces a child with a node (DOM <c>replaceChild</c>).</summary>
    /// <param name="newChild">The node to insert.</param>
    /// <param name="oldChild">The child to replace.</param>
    /// <returns><paramref name="oldChild"/>, now detached.</returns>
    /// <exception cref="DomException">As for <see cref="InsertBefore"/>.</exception>
    public MutableNode ReplaceChild(MutableNode newChild, MutableNode oldChild)
    {
        int p = S;
        bool ceOwn = D.CeBegin(false);
        try
        {
            int oc = D.CheckChild(oldChild);
            int nc = D.ChildForInsert(newChild, p, D.NextOf(oc), oc, out Action? commit);
            commit?.Invoke();
            D.ReplaceNode(p, nc, oc);
            D.FinishForeignInsert(newChild, nc, commit is not null);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
        return oldChild;
    }

    /// <summary>Removes a child; it stays valid and detached until released.</summary>
    /// <param name="child">A child of this node.</param>
    /// <returns><paramref name="child"/>.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotFound"/> when it is not a child.</exception>
    public MutableNode RemoveChild(MutableNode child)
    {
        int p = S;
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.RemoveNode(p, D.CheckChild(child));
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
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
            bool ceOwn = D.CeBegin(false);
            try
            {
                D.RemoveNode(p, s);
            }
            finally
            {
                D.CeEnd(ceOwn);
            }
        }
    }

    /// <summary>Replaces all children with <paramref name="nodes"/> (DOM <c>replaceChildren</c>); nothing changes when one is not allowed.</summary>
    /// <param name="nodes">The new children; fragments insert their children.</param>
    /// <exception cref="DomException">As for <see cref="AppendChild"/>; a document's children cannot be replaced this way.</exception>
    public void ReplaceChildren(ReadOnlySpan<MutableNode> nodes)
    {
        int p = S;
        var slots = new int[nodes.Length];
        bool foreign = false;
        for (int i = 0; i < nodes.Length; i++)
        {
            foreign |= !nodes[i].IsNull && !ReferenceEquals(nodes[i].Document, _doc);
            if (!foreign)
            {
                slots[i] = D.Check(nodes[i]);
            }
        }

        bool ceOwn = D.CeBegin(false);
        try
        {
            if (foreign)
            {
                D.ReplaceChildrenAdopting(p, nodes);
                return;
            }

            D.ReplaceAllChildren(p, slots);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Sets the DOM <c>textContent</c>: the data of character data, or all children replaced by one text node (none for the empty string).</summary>
    /// <param name="text">The text.</param>
    /// <exception cref="DomException">A limit would be exceeded.</exception>
    public void SetTextContent(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.SetText(S, text);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Replaces the children with the nodes the HTML fragment parser makes from <paramref name="html"/> in this element's context (a template's content for a template).</summary>
    /// <param name="html">The markup; scripts stay inert text.</param>
    /// <exception cref="DomException">The node is not an element, or a limit would be exceeded.</exception>
    /// <exception cref="HtmlLimitExceededException">The markup exceeds the fragment limits.</exception>
    public void SetInnerHtml(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.SetInnerHtml(S, html);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>
    /// <c>Element.setHTMLUnsafe</c> and <c>ShadowRoot.setHTMLUnsafe</c> (HTML 13.4): like <see cref="SetInnerHtml"/>, but the parser allows declarative
    /// shadow roots, so a <c>template shadowrootmode</c> below the top level of the markup becomes the shadow root of the element it sits in.
    /// </summary>
    /// <param name="html">The markup; scripts stay inert text.</param>
    /// <exception cref="DomException">The node is not an element or a shadow root, or a limit would be exceeded.</exception>
    /// <exception cref="HtmlLimitExceededException">The markup exceeds the fragment limits.</exception>
    public void SetHtmlUnsafe(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.SetInnerHtml(S, html, true);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>
    /// <c>getHTML</c> (HTML 13.3): the markup of the children, with shadow roots written as <c>template shadowrootmode</c> where the options say.
    /// <c>innerHTML</c> is the same call with the defaults.
    /// </summary>
    /// <param name="serializableShadowRoots">Whether to write roots whose serializable flag is set.</param>
    /// <param name="shadowRoots">Roots to write whatever their flag, or <see langword="null"/>.</param>
    /// <exception cref="DomException">The node was released.</exception>
    public string GetHtml(bool serializableShadowRoots = false, IReadOnlyCollection<MutableNode>? shadowRoots = null) => D.GetHtml(this, serializableShadowRoots, shadowRoots);

    /// <summary>Parses markup in the right context and inserts the nodes at <paramref name="position"/> (DOM Parsing <c>insertAdjacentHTML</c>).</summary>
    /// <param name="position">Where to insert.</param>
    /// <param name="html">The markup.</param>
    /// <exception cref="DomException">The node is not an element, or has no element parent for <see cref="InsertPosition.BeforeBegin"/>/<see cref="InsertPosition.AfterEnd"/>.</exception>
    public void InsertAdjacentHtml(InsertPosition position, string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.InsertAdjacentHtml(S, position, html);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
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
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.SetAttrValue(S, AttributeNamespace.None, name, value);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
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
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.SetAttrValue(S, ns, localName, value);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Removes the attribute with no namespace and this name.</summary>
    /// <param name="name">The attribute name.</param>
    /// <returns>True when it existed.</returns>
    public bool RemoveAttribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.RemoveAttrByName(S, name);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>DOM <c>toggleAttribute</c>: adds the attribute with an empty value when absent, removes it when present, or forces one outcome.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="force">True to make it present, false to make it absent, <see langword="null"/> to flip.</param>
    /// <returns>True when the attribute is present afterwards.</returns>
    public bool ToggleAttribute(string name, bool? force = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        int s = S;
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.ToggleAttribute(s, name, force);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    // ---- inline style ----

    /// <summary>Sets one declaration in the <c>style</c> attribute through the editor's declaration helpers; the other declarations keep their text.</summary>
    /// <param name="property">The property name.</param>
    /// <param name="value">The value.</param>
    /// <param name="important">Whether the declaration is <c>!important</c>.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> when the declaration cannot be written.</exception>
    public void SetStyleProperty(string property, string value, bool important = false)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.SetStyleProp(S, property, value, important);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Removes one declaration from the <c>style</c> attribute; does nothing when it is not declared.</summary>
    /// <param name="property">The property name.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for a malformed property name.</exception>
    public void RemoveStyleProperty(string property)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.RemoveStyleProp(S, property);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    // ---- class list ----

    /// <summary>Adds a class token (DOMTokenList <c>add</c>).</summary>
    /// <param name="token">A token without whitespace.</param>
    /// <returns>True when the token was added.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty token or one with whitespace.</exception>
    public bool AddClass(string token)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.ClassEdit(S, token, 0, null);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Removes a class token (DOMTokenList <c>remove</c>).</summary>
    /// <param name="token">A token without whitespace.</param>
    /// <returns>True when the token was removed.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty token or one with whitespace.</exception>
    public bool RemoveClass(string token)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.ClassEdit(S, token, 1, null);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>Toggles a class token (DOMTokenList <c>toggle</c>).</summary>
    /// <param name="token">A token without whitespace.</param>
    /// <param name="force">True to make it present, false to make it absent, <see langword="null"/> to flip.</param>
    /// <returns>True when the token is present afterwards.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty token or one with whitespace.</exception>
    public bool ToggleClass(string token, bool? force = null)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.ClassEdit(S, token, 2, force);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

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
    public void Normalize()
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.Normalize(S);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

    /// <summary>
    /// DOM <c>splitText</c>: moves the characters from <paramref name="offset"/> to the end into a new text node that follows this one in
    /// the same parent (or is detached when this node has no parent). Registered live ranges follow DOM Standard 4.11.
    /// </summary>
    /// <param name="offset">A UTF-16 offset, from 0 to the length of the data.</param>
    /// <returns>The new text node.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.HierarchyRequest"/> when this is not a text node; <see cref="DomExceptionKind.IndexSizeError"/> when the offset is past the end; limits as for an insertion.</exception>
    public MutableNode SplitText(int offset)
    {
        bool ceOwn = D.CeBegin(false);
        try
        {
            return D.SplitText(S, offset);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }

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
public readonly record struct MutableAttr(AttributeNamespace Namespace, string LocalName, string Value)
{
    /// <summary>The namespace URI, or <see langword="null"/> for an attribute in no namespace.</summary>
    public string? NamespaceUri { get; init; }

    /// <summary>The namespace prefix, or <see langword="null"/>.</summary>
    public string? Prefix { get; init; }
}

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
