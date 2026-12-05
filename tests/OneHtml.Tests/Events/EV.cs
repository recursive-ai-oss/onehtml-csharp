using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Shared helpers for the event tests.</summary>
internal static class EV
{
    public static MutableDocument Doc(string body) => Mutation.MutableDocumentTests.Doc(body);

    // Finds an element by id anywhere, including inside shadow trees, through the committed snapshot.
    public static MutableNode In(MutableDocument d, string id)
    {
        WorkingSnapshot s = d.Snapshot();
        var stack = new Stack<Node>();
        stack.Push(s.Document.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement && n.GetAttribute("id") == id)
            {
                return s.ToMutable(n);
            }

            for (Node c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                stack.Push(c);
            }

            if (n.IsElement && !n.ShadowRoot.IsNull)
            {
                stack.Push(n.ShadowRoot);
            }
        }

        throw new InvalidOperationException("no element with id " + id);
    }

    public static MutableNode RootOf(MutableDocument d, string hostId)
    {
        WorkingSnapshot s = d.Snapshot();
        return s.ToMutable(s.ToNode(In(d, hostId)).ShadowRoot);
    }

    /// <summary>A name for a target in logs: the id, "#document", "#shadow-root" or "window".</summary>
    public static string Name(EventTargetRef t)
    {
        if (t.IsNull)
        {
            return "null";
        }

        if (t.IsHost)
        {
            return "window";
        }

        MutableNode n = t.Node;
        return n.Kind switch
        {
            NodeKind.Document => "#document",
            NodeKind.ShadowRoot => "#shadow-root",
            NodeKind.Element => n.GetAttribute("id") ?? n.LocalName,
            _ => "#" + n.Kind.ToString().ToLowerInvariant(),
        };
    }

    public static EventCallback Log(List<string> log, string tag) => e => log.Add(tag + "@" + Name(e.CurrentTarget) + ":" + e.EventPhase);

    public static void Is(List<string> actual, params string[] expected) => Assert.Equal(expected, actual);
}
