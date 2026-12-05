using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>
/// Marks a test as the C# translation of a Shadow DOM web-platform test file (a path relative to <c>testdata/wpt/shadow</c>). The ledger
/// test checks every file of the translated areas is either named here or excluded, with a reason, in <see cref="WptShadowExclusions"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class WptShadowAttribute(string path) : Attribute
{
    public string Path { get; } = path;
}

/// <summary>
/// The helpers of <c>shadow-dom/resources/shadow-dom.js</c> the translated tests use: <c>createTestTree</c> builds the markup, turns every
/// <c>template data-mode</c> into a shadow root made with <c>attachShadow</c> (its content imported into the root), and returns the elements by id.
/// </summary>
internal sealed class WptTree
{
    private WptTree(MutableDocument doc, MutableNode body)
    {
        Doc = doc;
        Body = body;
    }

    public MutableDocument Doc { get; }

    public MutableNode Body { get; }

    public Dictionary<string, MutableNode> Ids { get; } = [];

    public MutableNode this[string id] => Ids.TryGetValue(id, out MutableNode n) ? n : throw new KeyNotFoundException(id);

    public static WptTree Create(string html, bool removeWhitespace = true)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>");
        MutableNode body = d.DocumentElement.LastChild;
        var tree = new WptTree(d, body);
        MutableNode frag = d.ParseFragment(html, body);
        MutableNode top = frag.FirstChild;
        while (!top.IsNull && top.Kind != NodeKind.Element)
        {
            top = top.NextSibling;
        }

        body.AppendChild(frag);
        tree.Walk(top);
        if (removeWhitespace)
        {
            RemoveWhiteSpaceOnlyTextNodes(top);
        }

        return tree;
    }

    private void Walk(MutableNode root)
    {
        if (root.Kind == NodeKind.Element && root.GetAttribute("id") is { Length: > 0 } rid)
        {
            Ids[rid] = root;
        }

        var templates = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        for (MutableNode c = root.LastChild; !c.IsNull; c = c.PreviousSibling)
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element)
            {
                if (n.GetAttribute("id") is { Length: > 0 } id)
                {
                    Ids[id] = n;
                }

                if (n.LocalName == "template")
                {
                    templates.Add(n);
                }
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        foreach (MutableNode template in templates)
        {
            MutableNode parent = template.Parent;
            parent.RemoveChild(template);
            string mode = template.GetAttribute("data-mode")!;
            var init = new ShadowRootInit(mode == "closed" ? ShadowRootMode.Closed : ShadowRootMode.Open)
            {
                SlotAssignment = template.GetAttribute("data-slot-assignment") == "manual" ? SlotAssignmentMode.Manual : SlotAssignmentMode.Named,
            };
            MutableNode shadow = parent.AttachShadow(init);
            if (template.GetAttribute("id") is { Length: > 0 } tid)
            {
                Ids[tid] = shadow;
            }

            shadow.AppendChild(Doc.CloneNode(template.TemplateContent, deep: true));
            Walk(shadow);
        }
    }

    public static void RemoveWhiteSpaceOnlyTextNodes(MutableNode node)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            for (MutableNode c = n.FirstChild; !c.IsNull;)
            {
                MutableNode next = c.NextSibling;
                if (c.Kind == NodeKind.Text && string.IsNullOrWhiteSpace(c.Data))
                {
                    n.RemoveChild(c);
                }
                else if (c.Kind == NodeKind.Element || c.Kind == NodeKind.DocumentFragment)
                {
                    stack.Push(c);
                }

                c = next;
            }

            if (n.IsShadowHost)
            {
                stack.Push(n.ShadowRoot);
            }
        }
    }

    /// <summary>The script view of <c>assignedNodes()</c>/<c>assignedElements()</c>.</summary>
    public static IReadOnlyList<MutableNode> Assigned(MutableNode slot, bool flatten = false) => slot.GetAssignedNodes(flatten);

    public static void Eq(IEnumerable<MutableNode> actual, params MutableNode[] expected) => Assert.Equal(expected, actual.ToArray());

    /// <summary>The script <c>assignedSlot</c> getter: null for a slot in a closed root.</summary>
    public static MutableNode AssignedSlot(MutableNode n) => n.GetAssignedSlot(true);

    public MutableNode Text(string data) => Doc.CreateTextNode(data);

    public MutableNode El(string tag, params (string Name, string Value)[] attrs)
    {
        MutableNode e = Doc.CreateElement(tag);
        foreach ((string name, string value) in attrs)
        {
            e.SetAttribute(name, value);
        }

        return e;
    }
}
