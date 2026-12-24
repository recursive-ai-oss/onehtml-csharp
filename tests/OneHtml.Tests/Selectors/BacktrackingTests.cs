using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>
/// Chains of combinators. The matcher gives up on retries that cannot succeed, looks up the first matching sibling of a long
/// list once, and marks the anchors of a <c>:has()</c> in one pass; it must still give the answers a search of every way gives.
/// </summary>
public sealed class BacktrackingTests
{
    private static readonly string[] Tags = ["a", "b", "i"];
    private static readonly char[] Combinators = [' ', '>', '+', '~'];

    private sealed record Chain(char Leading, Part[] Parts, char[] Combs)
    {
        public override string ToString()
        {
            var text = new StringBuilder(Leading == ' ' ? "" : Leading + " ");
            for (int i = 0; i < Parts.Length; i++)
            {
                if (i > 0)
                {
                    text.Append(' ').Append(Combs[i - 1]).Append(' ');
                }

                text.Append(Parts[i]);
            }

            return text.ToString();
        }
    }

    private sealed record Part(string Tag, string Pseudo, Chain? Argument)
    {
        public override string ToString() => Pseudo.Length == 0 ? Tag : Pseudo == "nth" ? $"{Tag}:nth-child(2 of {Argument})" : $"{Tag}:{Pseudo}({Argument})";
    }

    [Theory]
    [InlineData(5, 4, 250)] // deep and narrow
    [InlineData(2, 90, 40)] // lists long enough for the sibling lookup
    public void RandomSelectorsMatchAsAFullSearchDoes(int depth, int width, int trees)
    {
        var random = new Random(177);
        long matched = 0;
        for (int tree = 0; tree < trees; tree++)
        {
            var html = new StringBuilder("<!DOCTYPE html>");

            // A rare name, so that some chains find their left end only far back.
            AddChildren(random, html, 0, depth, width);
            Document doc = Document.Parse(html.ToString());
            List<Node> elements = doc.Root.DescendantElements.ToList();
            var selectors = Enumerable.Range(0, 30).Select(_ => RandomChain(random, random.Next(1, 6), ' ', 1)).ToList();

            // Custom properties inherit, so every element first says no for itself.
            var sheet = new StringBuilder("<style>*{").Append(string.Concat(Enumerable.Range(0, selectors.Count).Select(n => $"--m{n}:0;"))).Append('}');
            for (int n = 0; n < selectors.Count; n++)
            {
                sheet.Append(selectors[n]).Append("{--m").Append(n).Append(":1}");
            }

            Document styled = Document.Parse(html + sheet.Append("</style>").ToString());
            DocumentStyles styles = DocumentStyles.Create(styled);
            List<Node> styledElements = styled.Root.DescendantElements.ToList();

            for (int n = 0; n < selectors.Count; n++)
            {
                string text = selectors[n].ToString();
                List<int> expected = elements.Where(e => Search(e, selectors[n], selectors[n].Parts.Length - 1)).Select(e => e.Index).ToList();
                Assert.True(expected.SequenceEqual(doc.Root.QuerySelectorAll(text).Select(e => e.Index)), $"{text} on {html}");
                matched += expected.Count;

                foreach (Node e in styledElements.Where((_, at) => at % 7 == n % 7))
                {
                    bool wanted = Search(e, selectors[n], selectors[n].Parts.Length - 1);
                    Assert.True(wanted == e.Matches(text), $"Matches {text} at {e.Index} on {html}");
                    Assert.True(wanted == (styles.GetStyle(e).GetPropertyValue("--m" + n) == "1"), $"style {text} at {e.Index} on {html}");
                }
            }
        }

        Assert.True(matched > 2000, "The selectors hardly ever match: " + matched);
    }

    // Every one of these took longer than anyone would wait while failed retries were made again.
    [Theory]
    [InlineData("x div div div div div div div div")]
    [InlineData("x y z w div div div div div div div div")]
    public void ALongDescendantChainOnADeepTreeFails(string selector)
    {
        Document doc = Document.Parse(string.Concat(Enumerable.Repeat("<div>", 2000)));
        Assert.Empty(doc.Root.QuerySelectorAll(selector));
        Assert.Empty(doc.Root.QuerySelectorAll("x > " + string.Concat(Enumerable.Repeat("div div > ", 20)) + "div"));
    }

    // Quadratic in the length of the list before: each of these visited hundreds of millions of pairs of elements.
    [Theory]
    [InlineData("x + a ~ a ~ a")]
    [InlineData("a ~ a ~ b")]
    [InlineData("b ~ b ~ a")]
    [InlineData(":has(~ .y ~ .z)")]
    [InlineData("a:not(x ~ a)")]
    public void SiblingSelectorsOnALongListAreQuick(string selector)
    {
        const int Count = 40_000;
        Document doc = Document.Parse(
            "<!DOCTYPE html><style>" + selector + "{color:red}</style>" + string.Concat(Enumerable.Repeat("<a></a>", Count)) + string.Concat(Enumerable.Repeat("<b></b>", Count)));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        DocumentStyles styles = DocumentStyles.Create(doc);
        foreach (Node e in doc.Root.DescendantElements)
        {
            styles.GetStyle(e);
        }

        doc.Root.QuerySelectorAll(selector);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"{selector}: {clock.Elapsed}");
    }

    private static void AddChildren(Random random, StringBuilder html, int depth, int maxDepth, int width)
    {
        int children = depth == 0 ? random.Next(1, width + 1) : random.Next(0, depth == 1 && width > 4 ? 3 : Math.Min(width, 5));
        for (int i = 0; i < children; i++)
        {
            string tag = width > 4 ? random.Next(60) == 0 ? "i" : Tags[random.Next(2)] : Tags[random.Next(Tags.Length)];
            html.Append('<').Append(tag).Append('>');
            if (depth < maxDepth)
            {
                AddChildren(random, html, depth + 1, maxDepth, width);
            }

            html.Append("</").Append(tag).Append('>');
        }
    }

    private static Chain RandomChain(Random random, int length, char leading, int nesting)
    {
        var parts = new Part[length];
        var combs = new char[length - 1];
        for (int i = 0; i < length; i++)
        {
            string pseudo = nesting > 0 && random.Next(8) == 0 ? new[] { "is", "not", "has", "nth" }[random.Next(4)] : "";
            Chain? argument = pseudo.Length == 0 ? null
                : RandomChain(random, random.Next(1, 4), pseudo == "has" ? Combinators[random.Next(4)] : ' ', nesting - 1);
            parts[i] = new Part(Tags[random.Next(Tags.Length)], pseudo, argument);
            if (i > 0)
            {
                combs[i - 1] = Combinators[random.Next(Combinators.Length)];
            }
        }

        return new Chain(leading, parts, combs);
    }

    // The definitions, tried every way.
    private static bool Search(Node element, Chain chain, int i)
    {
        if (!Matches(element, chain.Parts[i]))
        {
            return false;
        }

        return i == 0 || Before(element, chain.Combs[i - 1]).Any(other => Search(other, chain, i - 1));
    }

    private static bool Matches(Node element, Part part)
    {
        if (element.LocalName != part.Tag)
        {
            return false;
        }

        Chain? argument = part.Argument;
        return part.Pseudo switch
        {
            "" => true,
            "is" => Search(element, argument!, argument!.Parts.Length - 1),
            "not" => !Search(element, argument!, argument!.Parts.Length - 1),
            "has" => Forward(element, argument!, 0),
            _ => Search(element, argument!, argument!.Parts.Length - 1)
                && Before(element, '~').Count(s => Search(s, argument!, argument!.Parts.Length - 1)) == 1,
        };
    }

    private static bool Forward(Node from, Chain chain, int step) =>
        After(from, step == 0 ? chain.Leading : chain.Combs[step - 1]).Any(other => Matches(other, chain.Parts[step]) && (step == chain.Parts.Length - 1 || Forward(other, chain, step + 1)));

    private static IEnumerable<Node> Before(Node element, char combinator)
    {
        for (Node n = combinator is ' ' or '>' ? element.ParentElement : element.PreviousElementSibling; !n.IsNull; n = combinator == ' ' ? n.ParentElement : n.PreviousElementSibling)
        {
            yield return n;
            if (combinator is '>' or '+')
            {
                yield break;
            }
        }
    }

    private static IEnumerable<Node> After(Node element, char combinator) => combinator switch
    {
        ' ' => element.DescendantElements,
        '>' => element.ChildNodes.Where(n => n.IsElement),
        '+' => element.NextElementSibling is { IsNull: false } next ? [next] : [],
        _ => Following(element),
    };

    private static IEnumerable<Node> Following(Node element)
    {
        for (Node n = element.NextElementSibling; !n.IsNull; n = n.NextElementSibling)
        {
            yield return n;
        }
    }
}
