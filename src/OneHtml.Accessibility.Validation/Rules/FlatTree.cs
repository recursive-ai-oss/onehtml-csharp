using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Accessibility.Validation;

/// <summary>
/// Navigation of the flat tree (CSS Scoping 2.2) for the rules. A rule judges the structure a user meets, so it reads the tree
/// a browser renders: a host's children are its shadow root's children, a slot's are its assigned nodes or its fallback content.
/// Without shadow roots every step is the DOM step.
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

    /// <summary>
    /// The children of <paramref name="n"/> in the flat tree with every slot replaced by what it holds (its assigned nodes, or its
    /// fallback content), so the content model of a container is judged on what is rendered inside it.
    /// </summary>
    public static IEnumerable<Node> ContentChildren(Node n)
    {
        var stack = new Stack<Node>();
        for (Node c = n.FlatLastChild; !c.IsNull; c = c.FlatPreviousSibling)
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            Node c = stack.Pop();
            if (c.IsElement && c.IsSlot && c.Namespace == ElementNamespace.Html)
            {
                for (Node k = c.FlatLastChild; !k.IsNull; k = k.FlatPreviousSibling)
                {
                    stack.Push(k);
                }

                continue;
            }

            yield return c;
        }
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

    /// <summary>The next node in flat tree preorder after <paramref name="cur"/> that is inside <paramref name="scope"/>, or the null node.</summary>
    public static Node Next(Node cur, Node scope)
    {
        Node c = cur.FlatFirstChild;
        if (!c.IsNull)
        {
            return c;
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

    /// <summary>The element children in the flat tree.</summary>
    public static IEnumerable<Node> ChildElements(Node n)
    {
        for (Node c = n.FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
        {
            if (c.IsElement)
            {
                yield return c;
            }
        }
    }

    /// <summary>The element descendants in flat tree preorder.</summary>
    public static IEnumerable<Node> DescendantElements(Node n)
    {
        for (Node d = Next(n, n); !d.IsNull; d = Next(d, n))
        {
            if (d.IsElement)
            {
                yield return d;
            }
        }
    }

    /// <summary>The elements of the document and of every shadow tree in it, in shadow-including tree order (DOM 2.1.3).</summary>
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
