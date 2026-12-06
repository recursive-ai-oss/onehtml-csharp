using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>The labeled control of a <c>label</c> element (HTML 4.10.4), used to give a label's control the label's hover and active state.</summary>
internal static class LabelControl
{
    /// <summary>
    /// The labeled control of the nearest <c>label</c> at or above <paramref name="node"/>, or the null node. With a
    /// <c>for</c> attribute it is the first element in tree order with that id, if labelable; otherwise it is the first
    /// labelable descendant of the label.
    /// </summary>
    public static Node Of(Node node)
    {
        if (node.IsNull || !node.IsElement)
        {
            return default;
        }

        Document doc = node.Document!;
        Arena a = doc.Arena;
        int label = -1;
        for (int i = node.Index; i >= 0 && a.Kind[i] == (byte)NodeKind.Element; i = a.Parent[i])
        {
            if (IsLabel(new Node(doc, i)))
            {
                label = i;
                break;
            }
        }

        if (label < 0)
        {
            return default;
        }

        return ControlOf(new Node(doc, label));
    }

    /// <summary>The labeled control of a label element (see <see cref="Node.Control"/>).</summary>
    public static Node ControlOf(Node label)
    {
        if (label.IsNull || !IsLabel(label))
        {
            return default;
        }

        if (label.TryGetAttributeValue("for", out ReadOnlySpan<char> forId))
        {
            Node t = label.ReferencedElementOf(forId);
            return IsLabelable(t) ? t : default;
        }

        foreach (Node d in label.DescendantElements)
        {
            if (!d.ShadowRoot.IsNull && d.ShadowRoot.ReferenceTarget is not null)
            {
                // A host with a reference target stands for the element it resolves to, which counts only when it is labelable.
                Node t = d.ResolveReferenceTarget();
                if (IsLabelable(t))
                {
                    return t;
                }

                continue;
            }

            if (IsLabelable(d))
            {
                return d;
            }
        }

        return default;
    }

    /// <summary>The labels of a control (see <see cref="Node.Labels"/>).</summary>
    public static IReadOnlyList<Node> LabelsOf(Node control)
    {
        if (control.IsNull || !IsLabelable(control))
        {
            return [];
        }

        // The scopes a label can be in: the control's own and those of the hosts above it. The outermost one bounds the walk.
        var scopes = new HashSet<int>();
        Node scope = control.GetRootNode();
        Node outermost = scope;
        while (true)
        {
            scopes.Add(scope.Index);
            outermost = scope;
            if (!scope.IsShadowRoot)
            {
                break;
            }

            scope = scope.Host.GetRootNode();
        }

        var result = new List<Node>();
        var stack = new Stack<Node>();
        stack.Push(outermost);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement && IsLabel(n) && scopes.Contains(n.GetRootNode().Index) && ControlOf(n) == control)
            {
                result.Add(n);
            }

            // Shadow-including preorder: a host's root comes before its light children.
            for (Node c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }

            Node root = n.IsElement ? n.ShadowRoot : default;
            if (!root.IsNull)
            {
                for (Node c = root.LastChild; !c.IsNull; c = c.PreviousSibling)
                {
                    stack.Push(c);
                }
            }
        }

        return result;
    }

    private static bool IsLabel(Node n) => n.Namespace == ElementNamespace.Html && n.LocalName == "label";

    private static bool IsLabelable(Node n)
    {
        if (!n.IsElement || n.Namespace != ElementNamespace.Html)
        {
            return false;
        }

        return n.LocalName switch
        {
            "button" or "meter" or "output" or "progress" or "select" or "textarea" => true,
            "input" => !(n.TryGetAttributeValue("type", out ReadOnlySpan<char> type) && type.Equals("hidden", StringComparison.OrdinalIgnoreCase)),
            // HTML 4.10.2: form-associated custom elements are labelable.
            _ => n.Document!.IsFormAssociatedCustomElement(n),
        };
    }
}
