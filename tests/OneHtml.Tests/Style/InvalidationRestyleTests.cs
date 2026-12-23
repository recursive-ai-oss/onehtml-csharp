using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Random selectors (sibling and descendant combinators, <c>:has()</c>, <c>:nth-*</c>, nested <c>:is()</c> and <c>:not()</c>) against random
/// class, id, attribute, text and tree edits: after every commit the restyled view must equal a fresh one for every element and its
/// <c>::before</c>. Each rule sets its own non-inherited custom property, so one selector matched wrongly shows.
/// </summary>
public class InvalidationRestyleTests
{
    private static readonly string[] Classes = ["a", "b", "c", "d"];
    private static readonly string[] Combinators = [" ", " > ", " + ", " ~ "];

    private static readonly string[] Simple =
    [
        ".a", ".b", ".c", ".d", "#x", "#y", "[data-k]", "[data-k=\"1\"]", "[class~=a]", "[class*=b]", "[id^=x]", "li", "div", "p",
        ":nth-child(2)", ":nth-child(odd of .a)", ":nth-last-child(2 of .b, #x)", ":last-child", ":first-of-type", ":empty", ":disabled", ":checked",
        ":lang(fr)", "a:link",
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Random_edits_restyle_to_what_a_fresh_document_gets(int block)
    {
        for (int seed = block * 40; seed < (block + 1) * 40; seed++)
        {
            Run(seed);
        }
    }

    private static void Run(int seed)
    {
        var r = new Random(seed);
        var css = new StringBuilder();
        var selectors = new List<string>();
        for (int i = 0; i < 24; i++)
        {
            string selector = Complex(r, 0);
            bool before = r.Next(6) == 0;
            selectors.Add(selector + (before ? "::before" : ""));
            string n = i.ToString(CultureInfo.InvariantCulture);
            css.Append("@property --r").Append(n).Append("{syntax:\"*\";inherits:false}");
            css.Append(selectors[^1]).Append("{--r").Append(n).Append(":1").Append(before ? ";content:\"x\"" : "").Append('}');
        }

        var body = new StringBuilder();
        for (int i = 0; i < 8; i++)
        {
            Markup(r, body, 0);
        }

        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><html><head><style>" + css + "</style></head><body>" + body + "</body></html>");
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        styles.ComputeAll();
        var log = new List<string>();
        for (int step = 0; step < 30; step++)
        {
            int edits = r.Next(5) == 0 ? 3 : 1;
            var what = new List<string>();
            for (int i = 0; i < edits; i++)
            {
                what.Add(Edit(r, doc));
            }

            DocumentCommit commit = doc.Commit();
            if (commit.IsEmpty)
            {
                continue;
            }

            var previous = new Dictionary<MutableNode, ComputedStyle?>();
            foreach (MutableNode n in Elements(doc))
            {
                if (commit.PreviousSnapshot!.Contains(n))
                {
                    previous[n] = styles.GetPseudoStyle(commit.PreviousSnapshot.ToNode(n), PseudoElementKind.Before);
                }
            }

            RestyleResult result = styles.Restyle(commit);
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
            var listed = new HashSet<int>(result.PseudoElementsMayDiffer ?? []);
            foreach (MutableNode n in Elements(doc))
            {
                Node e = commit.Snapshot.ToNode(n);
                string? diff = result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e));
                ComputedStyle? mine = result.Styles.GetPseudoStyle(e, PseudoElementKind.Before);
                ComputedStyle? theirs = fresh.GetPseudoStyle(e, PseudoElementKind.Before);
                bool missed = previous.TryGetValue(n, out ComputedStyle? was) && !Same(was, theirs) && !listed.Contains(e.Index);
                if (diff is not null || !Same(mine, theirs) || missed)
                {
                    Assert.Fail($"seed {seed} step {step} [{string.Join("; ", what)}] <{e.LocalName} class='{e.GetAttribute("class")}'> #{e.Index}: "
                        + (diff is not null ? Rule(diff, selectors) : missed ? "::before not listed" : "::before differs"));
                }
            }

            styles = result.Styles;
        }
    }

    private static string Rule(string property, List<string> selectors) =>
        property.StartsWith("--r", StringComparison.Ordinal) && int.TryParse(property.AsSpan(3), out int i) ? property + " = " + selectors[i] : property;

    private static bool Same(ComputedStyle? a, ComputedStyle? b) => a is null || b is null ? a is null && b is null : a.FirstComputedDifference(b) is null;

    private static string Compound(Random r, int depth)
    {
        string first = Simple[r.Next(Simple.Length)];
        var b = new StringBuilder(first);
        if (r.Next(3) == 0)
        {
            b.Append('.').Append(Classes[r.Next(Classes.Length)]);
        }

        if (depth < 2 && r.Next(5) == 0)
        {
            b.Append(r.Next(4) switch
            {
                0 => ":not(" + Complex(r, depth + 1) + ")",
                1 => ":is(" + Complex(r, depth + 1) + ", .d)",
                2 => ":where(" + Complex(r, depth + 1) + ")",
                _ => ":nth-child(1 of " + Complex(r, depth + 1) + ")",
            });
        }

        return b.ToString();
    }

    private static string Complex(Random r, int depth, bool inHas = false)
    {
        var b = new StringBuilder();
        int compounds = 1 + r.Next(depth == 0 ? 3 : 2);
        for (int i = 0; i < compounds; i++)
        {
            if (i > 0)
            {
                b.Append(Combinators[r.Next(4)]);
            }

            b.Append(Compound(r, inHas ? 2 : depth));
            if (!inHas && depth < 2 && r.Next(5) == 0)
            {
                string lead = new[] { "", "> ", "+ ", "~ " }[r.Next(4)];
                b.Append(":has(").Append(lead).Append(Complex(r, 1, true)).Append(')');
            }
        }

        return b.ToString();
    }

    private static void Markup(Random r, StringBuilder into, int depth)
    {
        string tag = depth < 2 ? new[] { "div", "ul", "div", "p" }[r.Next(4)] : new[] { "li", "span", "a", "input" }[r.Next(4)];
        if (tag == "p")
        {
            tag = "div";
        }

        into.Append('<').Append(tag);
        if (r.Next(2) == 0)
        {
            into.Append(" class=\"").Append(Classes[r.Next(4)]).Append(r.Next(3) == 0 ? " " + Classes[r.Next(4)] : "").Append('"');
        }

        if (r.Next(12) == 0)
        {
            into.Append(" id=").Append(r.Next(2) == 0 ? "x" : "y");
        }

        if (tag == "a")
        {
            into.Append(" href=/");
        }

        if (tag == "input")
        {
            into.Append(" type=checkbox>");
            return;
        }

        into.Append('>');
        if (depth < 3)
        {
            for (int i = r.Next(4); i > 0; i--)
            {
                Markup(r, into, depth + 1);
            }
        }

        if (r.Next(3) == 0)
        {
            into.Append('t');
        }

        into.Append("</").Append(tag).Append('>');
    }

    private static List<MutableNode> Elements(MutableDocument doc)
    {
        var into = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(doc.DocumentElement.LastChild);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            into.Add(n);
            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                if (c.Kind == NodeKind.Element)
                {
                    stack.Push(c);
                }
            }
        }

        return into;
    }

    private static string Edit(Random r, MutableDocument doc)
    {
        List<MutableNode> all = Elements(doc);
        MutableNode n = all[r.Next(all.Count)];
        switch (r.Next(12))
        {
            case 0 or 1 or 2 or 3:
                string c = Classes[r.Next(4)];
                n.ClassList.Toggle(c);
                return "class " + c + " on " + n.LocalName;
            case 4:
                return Attribute(n, "id", r.Next(2) == 0 ? "x" : "y", r);
            case 5:
                return Attribute(n, "data-k", r.Next(2) == 0 ? "1" : "2", r);
            case 6:
                string name = new[] { "disabled", "checked", "lang", "href", "title" }[r.Next(5)];
                return Attribute(n, name, name == "lang" ? "fr" : "v", r);
            case 7:
                for (MutableNode t = n.FirstChild; !t.IsNull; t = t.NextSibling)
                {
                    if (t.Kind == NodeKind.Text)
                    {
                        t.SetData(t.Data.Length == 0 ? "t" : "");
                        return "text data in " + n.LocalName;
                    }
                }

                n.AppendChild(doc.CreateTextNode(r.Next(2) == 0 ? "t" : ""));
                return "text in " + n.LocalName;
            case 8:
                if (n != all[0])
                {
                    n.Remove();
                    return "remove " + n.LocalName;
                }

                return "nothing";
            case 9:
                MutableNode added = doc.CreateElement(r.Next(2) == 0 ? "div" : "li");
                added.SetAttribute("class", Classes[r.Next(4)]);
                MutableNode before = r.Next(2) == 0 ? n.FirstChild : default;
                if (before.IsNull)
                {
                    n.AppendChild(added);
                }
                else
                {
                    n.InsertBefore(added, before);
                }

                return "insert into " + n.LocalName;
            default:
                MutableNode target = all[r.Next(all.Count)];
                for (MutableNode p = target; !p.IsNull; p = p.Parent)
                {
                    if (p == n)
                    {
                        return "nothing";
                    }
                }

                if (n == all[0])
                {
                    return "nothing";
                }

                target.AppendChild(n);
                return "move " + n.LocalName + " into " + target.LocalName;
        }
    }

    private static string Attribute(MutableNode n, string name, string value, Random r)
    {
        if (n.HasAttribute(name) && r.Next(2) == 0)
        {
            n.RemoveAttribute(name);
            return "remove " + name + " from " + n.LocalName;
        }

        n.SetAttribute(name, value);
        return "set " + name + "=" + value + " on " + n.LocalName;
    }
}
