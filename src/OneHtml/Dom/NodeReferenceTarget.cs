using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml;

public readonly partial struct Node
{
    /// <summary>
    /// For a shadow root, its reference target: the id of the element in the root that stands for the host when something refers to
    /// the host by id (the <c>shadowrootreferencetarget</c> attribute of a declarative root, or <c>ShadowRootInit.ReferenceTarget</c>
    /// and the setter of the mutable layer). <see langword="null"/> when the root has none, and for every node that is not a root;
    /// the empty string when the attribute was present and empty, which makes a reference to the host unresolved
    /// (<see cref="ResolveReferenceTarget"/> returns the null node).
    /// </summary>
    public string? ReferenceTarget => IsShadowRoot ? A.RefTargetOf(Index) : null;

    /// <summary>
    /// For a shadow root made by a declarative <c>template</c>, the raw value of its <c>shadowrootadoptedstylesheets</c> attribute: whitespace-separated
    /// specifiers of the style sheets the root adopts. <see langword="null"/> when the attribute was absent and for every node that is not such a
    /// root; the empty string when it was present and empty. The library never fetches: the document holding a mutable copy resolves the specifiers
    /// (<see cref="Mutation.MutableDocument.AdoptedSheetSpecifierResolver"/>). Serialization writes the value back as given (HTML declarative shadow root
    /// adopted style sheets proposal; Chrome 156 does not ship it).
    /// </summary>
    public string? AdoptedStyleSheetSpecifiers => IsShadowRoot ? A.AdoptedSpecsOf(Index) : null;

    /// <summary>
    /// Follows reference targets from this element to the element a reference to it stands for. An element that is not a shadow host,
    /// or whose root has no reference target, stands for itself. A host whose root has a reference target stands for the element of that
    /// root with that id, and so on through nested hosts. The null node is returned when the target is the empty string, names no element
    /// of the root, or is reached through a missing link, because the reference is then unresolved (not the host).
    /// </summary>
    /// <returns>The element, or the null node.</returns>
    public Node ResolveReferenceTarget()
    {
        Node cur = this;
        for (int steps = 0; steps < 100_000; steps++)
        {
            if (cur.IsNull || !cur.IsElement)
            {
                return cur;
            }

            Node root = cur.ShadowRoot;
            if (root.IsNull || root.ReferenceTarget is not { } target)
            {
                return cur;
            }

            if (target.Length == 0)
            {
                return default;
            }

            cur = root.GetElementById(target);
        }

        return default;
    }

    /// <summary>
    /// The element an ID reference held by this node resolves to: the first element in this node's tree scope with the id (as
    /// <see cref="GetElementById"/>), then <see cref="ResolveReferenceTarget"/>. The null node when there is none. This is the lookup for
    /// <c>aria-labelledby</c> and the other ID-reference attributes, <c>for</c> on a label, <c>form</c>, <c>list</c> and the invoker
    /// attributes; the DOM-level reflection of those attributes (<c>ariaLabelledByElements</c>, <c>popoverTargetElement</c>, ...) is the
    /// element <see cref="GetElementById"/> returns, the host itself.
    /// </summary>
    /// <param name="id">An id; the empty string never resolves.</param>
    public Node GetReferencedElement(string id)
    {
        System.ArgumentNullException.ThrowIfNull(id);
        return IsNull ? default : GetElementById(id).ResolveReferenceTarget();
    }

    // The lookup of GetReferencedElement for an id held as a span, so the hover and active states of a label allocate nothing.
    internal Node ReferencedElementOf(System.ReadOnlySpan<char> id)
    {
        if (IsNull || id.IsEmpty)
        {
            return default;
        }

        int i = Document!.Index.FirstWithId(RootIndex(Index), id);
        return i < 0 ? default : new Node(Document, i).ResolveReferenceTarget();
    }

    /// <summary>
    /// For an HTML <c>label</c>, its labeled control (HTML 4.10.4, <c>HTMLLabelElement.control</c>); the null node otherwise or when there
    /// is none. With a <c>for</c> attribute the label's reference (<see cref="GetReferencedElement"/>) must be labelable. Without one it is
    /// the first descendant in tree order that is labelable, or is a shadow host whose reference target resolves to a labelable element,
    /// and which is that element then. The walk does not enter shadow trees except through reference targets.
    /// </summary>
    public Node Control => LabelControl.ControlOf(this);

    /// <summary>
    /// For a labelable element (<c>button</c>, <c>input</c> that is not hidden, <c>meter</c>, <c>output</c>, <c>progress</c>,
    /// <c>select</c>, <c>textarea</c>), the <c>label</c> elements whose <see cref="Control"/> it is, in shadow-including tree order
    /// (HTMLElement <c>labels</c>). Labels are looked for in this element's tree scope and in the scopes of the hosts above it, since a
    /// reference target lets a label outside a shadow root label a control inside it. Empty for any other node.
    /// </summary>
    public IReadOnlyList<Node> Labels => LabelControl.LabelsOf(this);

    /// <summary>
    /// For a form-associated element (<c>button</c>, <c>fieldset</c>, <c>input</c>, <c>object</c>, <c>output</c>, <c>select</c>,
    /// <c>textarea</c>), its form owner (HTML 4.10.18.3, the <c>form</c> property): the form its <c>form</c> attribute names in the
    /// element's tree scope, a host standing for the form its reference target resolves to, or else the nearest <c>form</c> ancestor.
    /// The null node when there is none and for every other node.
    /// </summary>
    public Node FormOwner
    {
        get
        {
            if (!IsElement || Namespace != ElementNamespace.Html || LocalName is not ("button" or "fieldset" or "input" or "object" or "output" or "select" or "textarea"))
            {
                return default;
            }

            int owner = ElementState.FormOwner(this);
            return owner < 0 ? default : new Node(Document!, owner);
        }
    }
}
