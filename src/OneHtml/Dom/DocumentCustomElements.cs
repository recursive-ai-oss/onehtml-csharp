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
}
