using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>Small stand-ins for the script helpers the translated pages use (<c>querySelector</c> over simple selectors, a body to build in).</summary>
internal static class WptDom
{
    /// <summary>A document with an empty body, and the body.</summary>
    public static (MutableDocument Doc, MutableNode Body) NewDoc(string bodyHtml = "")
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>");
        MutableNode body = d.DocumentElement.LastChild;
        if (bodyHtml.Length > 0)
        {
            body.SetHtmlUnsafe(bodyHtml);
        }

        return (d, body);
    }

    /// <summary>A detached div filled by <c>setHTMLUnsafe</c>, as most declarative pages do.</summary>
    public static MutableNode UnsafeDiv(MutableDocument d, string html)
    {
        MutableNode div = d.CreateElement("div");
        div.SetHtmlUnsafe(html);
        return div;
    }

    /// <summary>First match of <c>tag</c>, <c>#id</c>, <c>.class</c>, <c>[attr]</c> or <c>[attr=value]</c> compounds among the descendants, in tree order; does not enter shadow roots (querySelector).</summary>
    public static MutableNode Q(MutableNode root, string selector)
    {
        foreach (MutableNode n in Descendants(root))
        {
            if (Matches(n, selector))
            {
                return n;
            }
        }

        return default;
    }

    /// <summary>All matches, as <c>querySelectorAll</c>.</summary>
    public static List<MutableNode> QAll(MutableNode root, string selector)
    {
        var list = new List<MutableNode>();
        foreach (MutableNode n in Descendants(root))
        {
            if (Matches(n, selector))
            {
                list.Add(n);
            }
        }

        return list;
    }

    /// <summary>Descendants in tree order (light tree; template contents and shadow roots are not entered).</summary>
    public static IEnumerable<MutableNode> Descendants(MutableNode root)
    {
        var stack = new Stack<MutableNode>();
        for (MutableNode c = root.LastChild; !c.IsNull; c = c.PreviousSibling)
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            yield return n;
            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }
    }

    public static bool Matches(MutableNode n, string selector)
    {
        if (n.Kind != NodeKind.Element)
        {
            return false;
        }

        int i = 0;
        while (i < selector.Length)
        {
            char c = selector[i];
            if (c == '#' || c == '.')
            {
                int e = End(selector, i + 1);
                string v = selector[(i + 1)..e];
                if (c == '#' ? n.GetAttribute("id") != v : !n.HasClass(v))
                {
                    return false;
                }

                i = e;
            }
            else if (c == '[')
            {
                int e = selector.IndexOf(']', i);
                string body = selector[(i + 1)..e];
                int eq = body.IndexOf('=', StringComparison.Ordinal);
                if (eq < 0 ? !n.HasAttribute(body) : n.GetAttribute(body[..eq]) != body[(eq + 1)..].Trim('"', '\''))
                {
                    return false;
                }

                i = e + 1;
            }
            else if (c == '*')
            {
                i++;
            }
            else
            {
                int e = End(selector, i);
                if (n.LocalName != selector[i..e])
                {
                    return false;
                }

                i = e;
            }
        }

        return true;
    }

    private static int End(string s, int from)
    {
        int i = from;
        while (i < s.Length && s[i] != '#' && s[i] != '.' && s[i] != '[')
        {
            i++;
        }

        return i;
    }

    public static int ChildElementCount(MutableNode n)
    {
        int count = 0;
        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                count++;
            }
        }

        return count;
    }

    public static MutableNode FirstElementChild(MutableNode n)
    {
        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                return c;
            }
        }

        return default;
    }

    public static MutableNode LastElementChild(MutableNode n)
    {
        for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                return c;
            }
        }

        return default;
    }

    /// <summary><c>innerHTML</c> of an element or shadow root (no shadow roots serialized).</summary>
    public static string InnerHtml(MutableNode n) => n.GetHtml();

    public static DomExceptionKind Throws(Action a) => Assert.Throws<DomException>(a).Kind;
}
