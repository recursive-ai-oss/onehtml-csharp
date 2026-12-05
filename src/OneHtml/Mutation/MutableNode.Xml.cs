using System;

namespace RecursiveAI.OneHtml.Mutation;

// DOM Parsing and Serialization: XMLSerializer.
public readonly partial struct MutableNode
{
    /// <summary>
    /// <c>XMLSerializer.serializeToString</c> (DOM Parsing 5.2.1 "XML serialization"): the node and its descendants as XML. Namespace
    /// declarations are added where a node's namespace is not in scope, and prefixes are generated (<c>ns1</c>, <c>ns2</c>) where a prefix is needed and
    /// none is usable. A comment's text, a CDATA section's data and similar are written as they are unless <paramref name="requireWellFormed"/> is set.
    /// An attribute node serializes as the empty string; the node of this type is never an attribute.
    /// </summary>
    /// <param name="requireWellFormed">The require-well-formed flag: when set, anything that would not read back as well-formed XML (a colon in a local name, a comment with <c>--</c>, a character XML cannot hold, ...) throws. <c>XMLSerializer</c> leaves it unset; <c>innerHTML</c> and <c>outerHTML</c> of an XML document set it.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidStateError"/> when <paramref name="requireWellFormed"/> is set and the tree cannot be written as well-formed XML.</exception>
    public string SerializeToXml(bool requireWellFormed = false) => XmlTreeWriter.Serialize(this, requireWellFormed);

    /// <summary>
    /// The setter of <c>innerHTML</c> in an XML document (HTML 14.4): replaces the children with the nodes of <paramref name="xml"/> parsed as XML in the
    /// context of this element, with the namespace prefixes in scope on it. <see cref="SetInnerHtml"/> stays the HTML parser in every document.
    /// </summary>
    /// <param name="xml">XML content.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.SyntaxError"/> when the text is not well-formed (nothing changes); <see cref="DomExceptionKind.HierarchyRequest"/> for a node that is not an element or a shadow root; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public void SetInnerXml(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        D.SetInnerHtml(S, xml, false, true);
    }

    /// <summary>The XML serialization of the children of this node, as <c>innerHTML</c> gives in an XML document (HTML 14.3): a template's children are those of its content.</summary>
    /// <param name="requireWellFormed">As for <see cref="SerializeToXml"/>; set by default, as for <c>innerHTML</c>.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidStateError"/> as for <see cref="SerializeToXml"/>.</exception>
    public string SerializeChildrenToXml(bool requireWellFormed = true) => XmlTreeWriter.SerializeChildren(this, requireWellFormed);

    /// <summary>
    /// <c>insertAdjacentHTML</c> in an XML document (DOM Parsing 5.3 with the XML fragment parsing algorithm, HTML 14.4): parses <paramref name="xml"/> as XML
    /// in the context of the element the nodes will go into, with the namespace prefixes in scope there, and inserts the nodes at <paramref name="position"/>.
    /// <see cref="InsertAdjacentHtml"/> stays the HTML parser in every document.
    /// </summary>
    /// <param name="position">Where to insert.</param>
    /// <param name="xml">XML content.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.SyntaxError"/> when the text is not well-formed (nothing changes); <see cref="DomExceptionKind.HierarchyRequest"/> when the node is not an element or has no element to be the context.</exception>
    public void InsertAdjacentXml(InsertPosition position, string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        bool ceOwn = D.CeBegin(false);
        try
        {
            D.InsertAdjacentHtml(S, position, xml, true);
        }
        finally
        {
            D.CeEnd(ceOwn);
        }
    }
}
