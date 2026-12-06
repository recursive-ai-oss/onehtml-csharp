using System;

namespace RecursiveAI.OneHtml;

public sealed partial class Document
{
    /// <summary>
    /// The default ARIA semantics a custom element's class set through <c>ElementInternals</c> (<c>role</c> and <c>aria-*</c>, HTML 4.13.7), as of
    /// the mutable document this snapshot was taken from. They apply as if they were attributes on the element, but an attribute the page sets wins.
    /// </summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="name">The attribute name: <c>role</c> or <c>aria-label</c>, and so on, lower case.</param>
    /// <returns>The value, or null when the element has no such default (always null for a parsed document).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="element"/> belongs to another document.</exception>
    public string? GetElementInternalsAriaDefault(Node element, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (element.IsNull || !ReferenceEquals(element.Document, this))
        {
            throw new ArgumentException("The element belongs to another document.", nameof(element));
        }

        return CustomFacts?.AriaDefault(element.Index, name);
    }

    /// <summary>True when the element has any default set through <c>ElementInternals</c>; false for a parsed document.</summary>
    /// <param name="element">An element of this document.</param>
    /// <exception cref="ArgumentException"><paramref name="element"/> belongs to another document.</exception>
    public bool HasElementInternalsAria(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, this))
        {
            throw new ArgumentException("The element belongs to another document.", nameof(element));
        }

        return CustomFacts?.HasAria(element.Index) == true;
    }

    /// <summary>
    /// Whether the element is a form-associated custom element (HTML 4.13.7), which makes it a labelable element (HTML 4.10.2) that a <c>label</c> can name.
    /// A snapshot of a mutable document answers from the element's custom element definition (<c>formAssociated</c>); a parsed document answers from
    /// <see cref="ParseOptions.FormAssociatedCustomElement"/>, since it has no registry. Always false for an element whose name is not a valid custom
    /// element name, for non-HTML elements and for text or other nodes.
    /// </summary>
    /// <param name="element">A node of this document.</param>
    /// <exception cref="ArgumentException"><paramref name="element"/> belongs to another document.</exception>
    public bool IsFormAssociatedCustomElement(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, this))
        {
            throw new ArgumentException("The element belongs to another document.", nameof(element));
        }

        if (!element.IsElement || element.Namespace != ElementNamespace.Html || !Dom.TreeBuilder.IsValidCustomElementName(element.LocalName))
        {
            return false;
        }

        if (LiveOwner is { } live)
        {
            return live.CeIsFormAssociated(element.Index);
        }

        if (CustomFacts is { } facts)
        {
            return facts.IsFormAssociated(element.Index);
        }

        return FormAssociatedCustomElement is { } declared && declared(element.LocalName);
    }
}
