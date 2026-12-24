using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// A host can have an element's style attribute ignored, for Content Security Policy's style-src-attr (CSP 3, "should element's inline type behavior be
// blocked"). The mark is one flag bit of the node, so unmarked pages pay nothing and snapshots carry it in their flag column.
public sealed partial class MutableDocument
{
    // The elements whose mark was set or cleared in this transaction, in the order they first changed.
    private HashSet<int>? _styleIgnoredTxn;
    private List<int>? _styleIgnoredTxnOrder;

    /// <summary>
    /// Marks an element so that the cascade ignores its <c>style</c> attribute, or clears the mark. A host uses it to carry out a decision such as
    /// Content Security Policy's <c>style-src-attr</c>; this library reads no policy. The attribute itself is untouched: it reads, matches selectors
    /// (<c>[style]</c>) and serializes as before. Presentational hints and style sheets apply as before.
    /// <para>
    /// The change is part of the current transaction: <see cref="Commit"/> it, and snapshots and restyles of them see it
    /// (<see cref="DocumentChanges.StyleAttributeIgnoredChanged"/>). Setting the value the element already has does nothing. No mutation record is made.
    /// </para>
    /// <para>
    /// The mark stays with the element until it is cleared: when the attribute changes or is removed and set again, when the element is moved or
    /// removed and put back, and when it is adopted into another document. Copies start without it (cloning, <c>importNode</c>, the copies in
    /// <c>selectedcontent</c>), and so does a document parsed or made anew from this one's markup or snapshots.
    /// </para>
    /// </summary>
    /// <param name="element">An element of this document.</param>
    /// <param name="ignored">True to ignore the style attribute.</param>
    /// <exception cref="ArgumentException">The node is the null node or not an element.</exception>
    /// <exception cref="DomException">The node belongs to another document or was released.</exception>
    public void SetStyleAttributeIgnored(MutableNode element, bool ignored)
    {
        int s = Check(element);
        if (_kind[s] != (byte)NodeKind.Element)
        {
            throw new ArgumentException("The node is not an element.", nameof(element));
        }

        if (((_flags[s] & F.StyleAttributeIgnored) != 0) == ignored)
        {
            return;
        }

        _flags[s] ^= F.StyleAttributeIgnored;
        if ((_styleIgnoredTxn ??= []).Add(s))
        {
            (_styleIgnoredTxnOrder ??= []).Add(s);
        }

        _dirty = true;
        _treeVersion++;
    }

    /// <summary>True when the element's <c>style</c> attribute is ignored (<see cref="SetStyleAttributeIgnored"/>); false for other nodes.</summary>
    /// <param name="element">A node of this document.</param>
    /// <exception cref="ArgumentException">The node is the null node.</exception>
    /// <exception cref="DomException">The node belongs to another document or was released.</exception>
    public bool IsStyleAttributeIgnored(MutableNode element)
    {
        int s = Check(element);
        return (_flags[s] & F.StyleAttributeIgnored) != 0;
    }

    private List<MutableNode> TakeStyleIgnoredTxn()
    {
        var list = new List<MutableNode>();
        foreach (int s in _styleIgnoredTxnOrder!)
        {
            if ((_flags[s] & FLive) != 0)
            {
                list.Add(Make(s));
            }
        }

        _styleIgnoredTxn!.Clear();
        _styleIgnoredTxnOrder.Clear();
        return list;
    }
}
