using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>
/// The cascade rejects descendant selectors by the names on an element's ancestors. <c>Matches</c> does not, so both must agree for
/// every element and rule, whatever the tree and the selectors.
/// </summary>
public class AncestorFilterTests
{
    // A cascade asks about the elements in tree order: each then has its parent done, and only the blocks of bits are allocated.
    [Fact]
    public void Asking_in_tree_order_allocates_the_blocks_and_no_list_per_element()
    {
        const int elements = 6400;
        Document doc = Document.Parse("<body>" + string.Concat(Enumerable.Repeat("<div class=a></div>", elements)));
        uint[] required = AncestorFilter.RequiredOf(SelectorList.Parse(".z div").Items[0]);
        long bytes = AllocationProbe.Smallest(() =>
        {
            var filter = new AncestorFilter(doc);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (Node e = doc.DocumentElement.LastChild.FirstChild; !e.IsNull; e = e.NextSibling)
            {
                filter.MayMatch(e.Index, required);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.InRange(bytes, 1, elements * 48);
    }

    private static readonly string[] Tags = ["div", "span", "p", "section", "ul", "li"];
    private static readonly string[] Classes = ["a", "b", "C", "dd", "e-e", "f"];
    private static readonly string[] Ids = ["x", "Y", "z"];
    private static readonly string[] Combinators = [" ", " ", " > ", " + ", " ~ "];

    private static string Pick(Random r, string[] from) => from[r.Next(from.Length)];

    private static void Tree(Random r, StringBuilder b, int depth, string rules)
    {
        string tag = depth > 6 ? "span" : r.Next(12) == 0 ? "svg" : "div";
        b.Append('<').Append(tag);
        if (r.Next(3) > 0)
        {
            b.Append(" class=\"").Append(Pick(r, Classes)).Append(r.Next(2) == 0 ? " " + Pick(r, Classes) : "").Append('"');
        }

        if (r.Next(5) == 0)
        {
            b.Append(" id=").Append(Pick(r, Ids));
        }

        b.Append('>');
        if (tag == "div" && rules.Length > 0 && r.Next(6) == 0)
        {
            b.Append("<template shadowrootmode=open><style>").Append(rules).Append("</style>");
            Tree(r, b, depth + 2, rules);
            b.Append("</template>");
        }

        for (int i = depth > 7 ? 0 : r.Next(4); i > 0; i--)
        {
            Tree(r, b, depth + 1, rules);
        }

        b.Append("</").Append(tag).Append('>');
    }

    private static string Compound(Random r)
    {
        string s = r.Next(3) switch { 0 => r.Next(2) == 0 ? "div" : "SPAN", 1 => "." + Pick(r, Classes), _ => r.Next(3) == 0 ? "#" + Pick(r, Ids) : "." + Pick(r, Classes) };
        if (r.Next(5) == 0)
        {
            s += "." + Pick(r, Classes);
        }

        return r.Next(8) == 0 ? ":is(" + s + ", p)" : r.Next(10) == 0 ? s + ":not(.f)" : s;
    }

    private static string Selector(Random r)
    {
        var b = new StringBuilder(Compound(r));
        for (int i = r.Next(4); i > 0; i--)
        {
            b.Append(Pick(r, Combinators)).Append(Compound(r));
        }

        return b.ToString();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CascadeAgreesWithMatches(bool quirks, bool shadow)
    {
        var random = new Random(quirks ? 2 : shadow ? 3 : 1);
        for (int round = 0; round < 60; round++)
        {
            string[] selectors = [.. Enumerable.Range(0, 40).Select(_ => Selector(random))];
            var rules = new StringBuilder();
            for (int i = 0; i < selectors.Length; i++)
            {
                string n = i.ToString(CultureInfo.InvariantCulture);
                rules.Append(selectors[i]).Append("{--m").Append(n).Append("-:1}");
                rules.Append(selectors[i]).Append("::before{content:'';--b").Append(n).Append("-:1}");
            }

            var body = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                Tree(random, body, 0, shadow ? rules.ToString() : string.Empty);
            }

            Document document = Document.Parse((quirks ? string.Empty : "<!DOCTYPE html>") + "<style>" + rules + "</style><body>" + body);
            DocumentStyles styles = DocumentStyles.Create(document);
            foreach (Node element in Elements(document.DocumentElement))
            {
                ComputedStyle style = styles.GetStyle(element);
                ComputedStyle? before = styles.GetPseudoStyle(element, PseudoElementKind.Before);
                for (int i = 0; i < selectors.Length; i++)
                {
                    string n = i.ToString(CultureInfo.InvariantCulture);
                    bool expected = element.Matches(selectors[i]);

                    // Custom properties inherit, so only the parent's lacking one shows whether this element's rule applied.
                    bool inherited = style.Parent?.CustomProperties.ContainsKey("--m" + n + "-") == true;
                    bool has = style.CustomProperties.ContainsKey("--m" + n + "-");
                    Assert.True(has == (expected || inherited), $"round {round}: {selectors[i]} on {element.LocalName} class={element.GetAttribute("class")}");
                    Assert.True((before?.CustomProperties.ContainsKey("--b" + n + "-") == true) == expected, $"round {round}: {selectors[i]}::before");
                }
            }
        }
    }

    private static IEnumerable<Node> Elements(Node root)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (node.LocalName is "head" or "style")
            {
                continue;
            }

            yield return node;
            foreach (Node child in node.Children)
            {
                stack.Push(child);
            }

            if (node.ShadowRoot is { } shadow)
            {
                foreach (Node child in shadow.Children)
                {
                    stack.Push(child);
                }
            }
        }
    }

    [Fact]
    public void DeepBacktrackingWithoutAScratchStaysCorrect()
    {
        // Far past the step count that turns on the failure memo, several times on one thread.
        var html = new StringBuilder("<!DOCTYPE html><style>.a .b .c i{color:red} .z .b .c i{color:blue}</style><div class=a>");
        for (int i = 0; i < 100; i++)
        {
            html.Append("<div class='b c'>");
        }

        html.Append("<i>x</i><i>y</i>");
        Document document = Document.Parse(html.ToString());
        DocumentStyles styles = DocumentStyles.Create(document);
        foreach (Node i in document.DocumentElement.QuerySelectorAll("i"))
        {
            Assert.Equal("rgb(255, 0, 0)", styles.GetStyle(i).GetComputedValue("color"));
        }
    }
}
