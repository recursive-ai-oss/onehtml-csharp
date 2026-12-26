using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>
/// A large bucket of the rule index is split by what its selectors require of an ancestor. The cascade must answer as
/// <c>Matches</c> does, and try on an element only the selectors its ancestors allow.
/// </summary>
public class AncestorSplitTests
{
    // Every span has one row above it, so two of the 2,000 selectors can match it. The limit is far below a try of each on each.
    [Fact]
    public void RulesWithATypeSubjectAreTriedOnlyBelowTheNamesTheyRequire()
    {
        const int n = 2000;
        var html = new StringBuilder("<!DOCTYPE html><style>");
        for (int i = 0; i < n; i++)
        {
            string s = i.ToString(CultureInfo.InvariantCulture);
            html.Append(".s").Append(s).Append(" .k span, div.s").Append(s).Append(" > a[data-x] { margin-left: ").Append(i % 7).Append("px }");
        }

        html.Append("</style><body>");
        for (int i = 0; i < n; i++)
        {
            html.Append("<div class=s").Append(i.ToString(CultureInfo.InvariantCulture)).Append("><a class=k data-x=1><span>x</span></a></div>");
        }

        Document document = Document.Parse(html.ToString());
        DocumentStyles styles = DocumentStyles.Create(document, null, new StyleSourceOptions { MaxMatchSteps = 600_000, MatchLimitBehavior = MatchLimitBehavior.Throw });
        styles.ComputeAll();

        int row = 0;
        foreach (Node span in document.DocumentElement.QuerySelectorAll("span"))
        {
            Assert.Equal((row % 7).ToString(CultureInfo.InvariantCulture) + "px", styles.GetStyle(span).GetComputedValue("margin-left"));
            Assert.Equal((row++ % 7).ToString(CultureInfo.InvariantCulture) + "px", styles.GetStyle(span.Parent).GetComputedValue("margin-left"));
        }

        Assert.Equal(n, row);
    }

    private static readonly string[] Classes = ["a", "b", "C", "dd", "e-e", "f", "g", "h"];
    private static readonly string[] Ids = ["x", "Y", "z"];
    private static readonly string[] Combinators = [" ", " ", " > ", " + ", " ~ "];

    private static string Pick(Random r, string[] from) => from[r.Next(from.Length)];

    private static void Tree(Random r, StringBuilder b, int depth, string rules)
    {
        b.Append("<div");
        if (r.Next(3) > 0)
        {
            b.Append(" class=\"").Append(Pick(r, Classes)).Append(r.Next(2) == 0 ? " " + Pick(r, Classes) : "").Append('"');
        }

        if (r.Next(5) == 0)
        {
            b.Append(" id=").Append(Pick(r, Ids));
        }

        b.Append('>');
        if (rules.Length > 0 && r.Next(8) == 0)
        {
            b.Append("<template shadowrootmode=open><style>").Append(rules).Append("</style>");
            Tree(r, b, depth + 2, rules);
            b.Append("</template>");
        }

        for (int i = depth > 6 ? 0 : r.Next(4); i > 0; i--)
        {
            Tree(r, b, depth + 1, rules);
        }

        b.Append("</div>");
    }

    // The subject is a type, so that all selectors share one bucket; what they require above it varies, and some require nothing.
    private static string Selector(Random r)
    {
        var b = new StringBuilder();
        for (int i = r.Next(4); i > 0; i--)
        {
            string part = r.Next(8) switch { 0 => "#" + Pick(r, Ids), 1 => "div", 2 => ".a.b", 3 => ":is(." + Pick(r, Classes) + ", p)", _ => "." + Pick(r, Classes) };
            b.Append(part).Append(Pick(r, Combinators));
        }

        return b.Append("div").Append(r.Next(6) == 0 ? "." + Pick(r, Classes) : "").ToString();
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    public void CascadeAgreesWithMatches(bool quirks, bool shadow, bool live)
    {
        var random = new Random(quirks ? 2 : shadow ? 3 : 1);
        int matched = 0;
        for (int round = 0; round < 6; round++)
        {
            string[] selectors = [.. Enumerable.Range(0, 400).Select(_ => Selector(random))];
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
            LiveDocumentStyles? view = live ? LiveDocumentStyles.Create(styles) : null;
            foreach (Node element in Elements(document.DocumentElement))
            {
                ComputedStyle style = view is null ? styles.GetStyle(element) : view.GetStyle(element);
                ComputedStyle? before = view is null ? styles.GetPseudoStyle(element, PseudoElementKind.Before) : view.GetPseudoStyle(element, PseudoElementKind.Before);
                for (int i = 0; i < selectors.Length; i++)
                {
                    string n = i.ToString(CultureInfo.InvariantCulture);
                    bool expected = element.LocalName == "div" && element.Matches(selectors[i]);
                    matched += expected ? 1 : 0;

                    // Custom properties inherit, so only the parent's lacking one shows whether this element's rule applied.
                    bool inherited = style.Parent?.CustomProperties.ContainsKey("--m" + n + "-") == true;
                    bool has = style.CustomProperties.ContainsKey("--m" + n + "-");
                    Assert.True(has == (expected || inherited), $"round {round}: {selectors[i]} on {element.LocalName} class={element.GetAttribute("class")}");
                    Assert.True((before?.CustomProperties.ContainsKey("--b" + n + "-") == true) == expected, $"round {round}: {selectors[i]}::before");
                }
            }
        }

        Assert.True(matched > 1000, "the trees match too little to tell anything: " + matched.ToString(CultureInfo.InvariantCulture));
    }

    // An ancestor's id or class written on a chain longer than is read, and names repeated on every level.
    [Theory]
    [InlineData(100)]
    [InlineData(600)]
    public void ADeepChainMatchesWhatIsFarAbove(int depth)
    {
        var html = new StringBuilder("<!DOCTYPE html><style>");
        for (int i = 0; i < 200; i++)
        {
            html.Append(".c").Append(i.ToString(CultureInfo.InvariantCulture)).Append(" i{color:red}");
        }

        html.Append("</style><div class=c7>");
        for (int i = 0; i < depth; i++)
        {
            html.Append("<div class='c199 other'>");
        }

        html.Append("<i>x</i>");
        Document document = Document.Parse(html.ToString());
        DocumentStyles styles = DocumentStyles.Create(document);
        Node target = document.DocumentElement.QuerySelectorAll("i").Single();
        Assert.Equal("rgb(255, 0, 0)", styles.GetStyle(target).GetComputedValue("color"));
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
}
