using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// Navigation of the flat tree (CSS Scoping 2.2) for the walks of this package. The accessibility tree is built over the
/// flat tree, as a browser builds it from the boxes it renders: a host's children are its shadow root's children, a slot's
/// are its assigned nodes (or its fallback content), and light children no slot took are not part of it. In a document
/// without shadow roots every step equals the DOM step.
/// </summary>
internal static class FlatTree
{
    /// <summary>
    /// The nearest flat tree ancestor that is an element and not a slot, else the null node. A slot is <c>display: contents</c> and has no
    /// box, so the structure a user meets (a list and its items, a table and its rows) runs through it.
    /// </summary>
    public static Node ParentElement(Node n)
    {
        Node p = n.FlatParent;
        while (!p.IsNull && p.IsElement && p.IsSlot && p.Namespace == ElementNamespace.Html)
        {
            p = p.FlatParent;
        }

        return !p.IsNull && p.IsElement ? p : default;
    }

    /// <summary>The previous flat sibling that is an element.</summary>
    public static Node PreviousElementSibling(Node n)
    {
        for (Node s = n.FlatPreviousSibling; !s.IsNull; s = s.FlatPreviousSibling)
        {
            if (s.IsElement)
            {
                return s;
            }
        }

        return default;
    }

    /// <summary>The next flat sibling that is an element.</summary>
    public static Node NextElementSibling(Node n)
    {
        for (Node s = n.FlatNextSibling; !s.IsNull; s = s.FlatNextSibling)
        {
            if (s.IsElement)
            {
                return s;
            }
        }

        return default;
    }

    /// <summary>
    /// The next node in flat tree preorder after <paramref name="cur"/>: its first flat child when <paramref name="descend"/>,
    /// else the next flat sibling of the node or of the nearest ancestor that has one, never leaving <paramref name="scope"/>.
    /// </summary>
    public static Node NextInOrder(Node cur, Node scope, bool descend)
    {
        if (descend)
        {
            Node c = cur.FlatFirstChild;
            if (!c.IsNull)
            {
                return c;
            }
        }

        for (Node x = cur; !x.IsNull && x.Index != scope.Index; x = x.FlatParent)
        {
            Node next = x.FlatNextSibling;
            if (!next.IsNull)
            {
                return next;
            }
        }

        return default;
    }

    /// <summary>
    /// Adds to <paramref name="into"/> the light children of <paramref name="el"/> that are not in the flat tree: the children of
    /// a shadow host that no slot took and the fallback content of a slot that has assigned nodes. They have no box, so they are
    /// not rendered, yet names can still be taken from them and ID references can point into them.
    /// </summary>
    public static void AddDetachedChildren(Node el, List<Node> into)
    {
        if (!el.IsShadowHost && !el.IsSlot)
        {
            return;
        }

        for (Node c = el.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.FlatParent.IsNull)
            {
                into.Add(c);
            }
        }
    }

    /// <summary>The elements of the document and of every shadow tree in it, in shadow-including tree order (DOM 2.1.3), without allocating per node.</summary>
    public static List<Node> ShadowIncludingElements(Document doc)
    {
        var list = new List<Node>();
        var stack = new Stack<Node>();
        for (Node c = doc.Root.LastChild; !c.IsNull; c = c.PreviousSibling)
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement)
            {
                list.Add(n);
            }

            for (Node c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }

            // The shadow root comes before the light children in shadow-including order.
            Node root = n.ShadowRoot;
            if (!root.IsNull)
            {
                for (Node c = root.LastChild; !c.IsNull; c = c.PreviousSibling)
                {
                    stack.Push(c);
                }
            }
        }

        return list;
    }
}
