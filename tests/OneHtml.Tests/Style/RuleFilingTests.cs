using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The rule indexes only decide which elements try a selector: matching what an index offers must find what trying every selector finds.
/// </summary>
public class RuleFilingTests
{
    // The selectors an index offers that match, against all of them that match. Returns how many candidates were offered.
    private static (long Offered, long Matches) Check(Document doc, string what)
    {
        DocumentStyles styles = DocumentStyles.Create(doc);
        RuleDatabase db = styles.Engine.Db;
        IEnumerable<StyleRule> rules = (db.Shared?.Rules ?? []).Concat(db.Rules);
        var elements = new List<RuleSel>();
        var pseudos = new Dictionary<string, List<RuleSel>>();
        foreach (StyleRule rule in rules)
        {
            for (int i = 0; i < rule.Selectors!.Count; i++)
            {
                var rs = new RuleSel(rule, i, rule.Selectors.GetSpecificity(i));
                if (!rule.Selectors.HasPseudoElement(i))
                {
                    elements.Add(rs);
                }
                else if (rule.Selectors.Items[i].Compounds[^1].Parts[^1] is { Kind: SimpleKind.PseudoElement, Name: "before" or "after" } last)
                {
                    (pseudos.TryGetValue(last.Name, out List<RuleSel>? list) ? list : pseudos[last.Name] = []).Add(rs);
                }
            }
        }

        long offered = 0, matches = 0;
        var candidates = new List<RuleSel>();
        var fromIndex = new List<RuleSel>();
        var fromAll = new List<RuleSel>();
        for (int n = 0; n < doc.NodeCount; n++)
        {
            Node e = doc.GetNode(n);
            if (!e.IsElement)
            {
                continue;
            }

            candidates.Clear();
            fromIndex.Clear();
            fromAll.Clear();
            db.Index.Collect(e, candidates);
            offered += candidates.Count;
            SelectorMatcher.FilterMatching(e, candidates, null, fromIndex);
            SelectorMatcher.FilterMatching(e, elements, null, fromAll);
            matches += fromAll.Count;
            Same(fromAll, fromIndex, $"{what}: #{n} <{e.LocalName} class='{e.GetAttribute("class")}'>");

            foreach ((string name, List<RuleSel> all) in pseudos)
            {
                candidates.Clear();
                fromIndex.Clear();
                fromAll.Clear();
                if (db.PseudoIndex.TryGetValue(name, out RuleIndex? index))
                {
                    index.Collect(e, candidates);
                }

                offered += candidates.Count;
                SelectorMatcher.FilterMatchingPseudo(e, candidates, null, fromIndex);
                SelectorMatcher.FilterMatchingPseudo(e, all, null, fromAll);
                matches += fromAll.Count;
                Same(fromAll, fromIndex, $"{what}: #{n} <{e.LocalName} class='{e.GetAttribute("class")}'>::{name}");
            }
        }

        return (offered, matches);
    }

    private static void Same(List<RuleSel> expected, List<RuleSel> actual, string what)
    {
        var want = expected.Select(r => (r.Rule, r.Sel)).ToHashSet();
        var got = actual.Select(r => (r.Rule, r.Sel)).ToHashSet();
        Assert.True(want.SetEquals(got), $"{what}: missing {string.Join(" | ", want.Except(got).Select(x => x.Rule.SelectorText))}; "
            + $"extra {string.Join(" | ", got.Except(want).Select(x => x.Rule.SelectorText))}");
    }

    [Fact]
    public void Every_testdata_page_matches_the_same_rules()
    {
        long matches = 0;
        foreach (string path in Directory.EnumerateFiles(TestPaths.TestData, "*.html", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            Document doc = Document.Parse(File.ReadAllBytes(path));
            if (!doc.Shadow.HasRoots)
            {
                matches += Check(doc, Path.GetRelativePath(TestPaths.TestData, path)).Matches;
            }
        }

        Assert.True(matches > 10_000);
    }

    private static readonly string[] Simples =
    [
        ".a", ".b", ".C", "#x", "#y", "div", "li", "a", "svg|rect", "foreignObject", "[data-k]", "[data-k=1]", "[HREF]", ":link", ":any-link", ":root", ":heading",
        ":first-child", ":hover", ":checked", "*", ":modal", ":not(.a)", ":empty",
    ];

    private static string Pick(Random r, string[] from) => from[r.Next(from.Length)];

    private static string CompoundOf(Random r, int depth)
    {
        var sb = new StringBuilder();
        for (int i = r.Next(3); i >= 0; i--)
        {
            string part = depth < 3 && r.Next(3) == 0
                ? (r.Next(2) == 0 ? ":is(" : ":where(") + string.Join(", ", Enumerable.Range(0, r.Next(1, 4)).Select(_ => Selector(r, depth + 1))) + ")"
                : Pick(r, Simples);
            // A type selector comes first in its compound.
            if (part[0] is not ('.' or '#' or '[' or ':'))
            {
                if (sb.Length == 0 || sb[0] is '.' or '#' or '[' or ':')
                {
                    sb.Insert(0, part);
                }
            }
            else
            {
                sb.Append(part);
            }
        }

        return sb.ToString();
    }

    private static string Selector(Random r, int depth) =>
        r.Next(4) == 0 ? CompoundOf(r, depth) + Pick(r, [" ", " > ", " + ", " ~ "]) + CompoundOf(r, depth) : CompoundOf(r, depth);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Random_selectors_match_the_same_rules(bool standards)
    {
        long offered = 0, tried = 0;
        for (int seed = 0; seed < 150; seed++)
        {
            var r = new Random(seed);
            var css = new StringBuilder("@namespace svg 'http://www.w3.org/2000/svg';");
            for (int i = 0; i < 30; i++)
            {
                css.Append(Selector(r, 0)).Append(Pick(r, ["", "", "::before", "::after", "::before:hover"])).Append("{color:red}");
                if (r.Next(10) == 0)
                {
                    css.Append(Selector(r, 0)).Append("{ & ").Append(CompoundOf(r, 1)).Append("{color:red} }");
                }
            }

            var body = new StringBuilder();
            for (int i = 0; i < 25; i++)
            {
                string tag = Pick(r, ["div", "ul", "li", "a", "h2", "input", "p", "svg", "rect", "foreignObject"]);
                body.Append('<').Append(tag);
                if (r.Next(3) != 0)
                {
                    body.Append(" class='").Append(Pick(r, ["a", "b", "c", "A", "a b", "c c"])).Append('\'');
                }

                if (r.Next(5) == 0)
                {
                    body.Append(' ').Append(Pick(r, ["id=x", "id=Y", "data-k=1", "Data-K", "href=#", "checked"]));
                }

                body.Append('>');
                if (r.Next(2) == 0)
                {
                    body.Append("</").Append(tag).Append('>');
                }
            }

            string html = (standards ? "<!DOCTYPE html>" : "") + "<html class=a><style>" + css + "</style><body>" + body;
            Document doc = Document.Parse(html);
            offered += Check(doc, $"seed {seed} {css}").Offered;
            tried += doc.NodeCount;
        }

        Assert.True(offered > tried);
    }
}
