using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public sealed class MatchLimitTests
{
    // Every kind of work that is shared between elements: :has() marks, :nth-child(of) tables, the first matching sibling of a long list,
    // kept :is() answers, container queries, walks for :lang() and :dir().
    private const string Css = """
        p { color: red }
        div:has(p.k) { color: blue }
        section:has(div > p ~ em) { color: green }
        li:nth-child(2n+1 of .c) { color: teal }
        li.first ~ li { color: navy }
        :is(section :is(div :is(p, em), x y), ul :not(li.c em)) { font-weight: bold }
        .wide { container-type: inline-size; container-name: wide }
        @container wide (width > 1px) { p { color: black } }
        @container style(--on: 1) { em { color: gray } }
        :lang(fr) { color: olive }
        :dir(rtl) p { color: purple }
        p::before { content: "x" }
        li::marker { color: red }
        em { all: revert; color: revert-layer }
        section:hover p { color: lime }
        """;

    private static readonly string Body =
        "<div lang=fr dir=auto>" + string.Concat(Enumerable.Repeat("<section class=wide><div style='--on:1'><p class=k>a</p><p>b</p><em>c</em></div></section>", 12))
        + "<ul><li class=first>0</li>" + string.Concat(Enumerable.Range(1, 90).Select(i => i % 3 == 0 ? "<li class=c><em>e</em></li>" : "<li>n</li>")) + "</ul></div>";

    private static Document Page() => Document.Parse("<!doctype html><style>" + Css + "</style>" + Body);

    private static StyleSourceOptions Limit(long steps, MatchLimitBehavior behavior = MatchLimitBehavior.Throw) => new() { MaxMatchSteps = steps, MatchLimitBehavior = behavior };

    private static List<Node> Elements(Document document) => document.DocumentElement.QuerySelectorAll("*").Prepend(document.DocumentElement).ToList();

    private static string Read(DocumentStyles styles, Node e)
    {
        ComputedStyle s = styles.GetStyle(e);
        return s.GetPropertyValue("color") + " " + s.GetPropertyValue("font-weight") + " " + styles.GetPseudoStyle(e, PseudoElementKind.Before)?.GetPropertyValue("content")
            + " " + styles.GetPseudoStyle(e, PseudoElementKind.Marker)?.GetPropertyValue("color");
    }

    private static string ReadAll(DocumentStyles styles) => string.Join('\n', Elements(styles.Document).Select(e => Read(styles, e)));

    private static long Total(Document document)
    {
        DocumentStyles styles = DocumentStyles.Create(document, null, Limit(long.MaxValue));
        ReadAll(styles);
        return styles.MatchSteps;
    }

    [Theory]
    [InlineData(MatchLimitBehavior.Throw)]
    [InlineData(MatchLimitBehavior.StopRules)]
    public void Styles_under_the_limit_are_those_without_one(MatchLimitBehavior behavior)
    {
        Document document = Page();
        DocumentStyles limited = DocumentStyles.Create(document, null, Limit(long.MaxValue, behavior));

        Assert.Equal(ReadAll(DocumentStyles.Create(document)), ReadAll(limited));
        Assert.False(limited.MatchLimitExceeded);
        Assert.Empty(limited.Diagnostics);
        Assert.True(limited.MatchSteps > 1000);
    }

    [Fact]
    public void The_total_is_the_same_on_1_and_16_threads_in_any_order_and_with_no_caches()
    {
        Document document = Page();
        long total = Total(document);

        for (int run = 0; run < 8; run++)
        {
            DocumentStyles styles = DocumentStyles.Create(document, null, Limit(long.MaxValue));
            List<Node> elements = Elements(document);
            var random = new Random(run);
            Node[] order = [.. elements.OrderBy(_ => random.Next())];
            if (run % 2 == 0)
            {
                Parallel.ForEach(Enumerable.Range(0, 16), new ParallelOptions { MaxDegreeOfParallelism = 16 }, t =>
                {
                    for (int i = 0; i < order.Length; i++)
                    {
                        Read(styles, order[(i + t * 7) % order.Length]);
                    }
                });
            }
            else
            {
                foreach (Node e in order)
                {
                    Read(styles, e);
                }
            }

            Assert.Equal(total, styles.MatchSteps);
        }

        DocumentStyles uncached = DocumentStyles.Create(document, null, new StyleSourceOptions { MaxMatchSteps = long.MaxValue, ValueCacheCapacity = 0 });
        ReadAll(uncached);
        Assert.Equal(total, uncached.MatchSteps);
    }

    [Fact]
    public void The_total_passes_the_limit_and_one_step_less_does_not()
    {
        Document document = Page();
        long total = Total(document);

        DocumentStyles exact = DocumentStyles.Create(document, null, Limit(total));
        ReadAll(exact);
        Assert.False(exact.MatchLimitExceeded);

        DocumentStyles under = DocumentStyles.Create(document, null, Limit(total - 1));
        CssLimitExceededException thrown = Assert.Throws<CssLimitExceededException>(() => ReadAll(under));
        Assert.Equal(CssLimit.MatchSteps, thrown.Limit);
        Assert.Equal(total - 1, thrown.Maximum);
        Assert.True(under.MatchLimitExceeded);
        Assert.Contains(under.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);

        // What was computed stays readable; what was not throws again.
        under.GetStyle(document.DocumentElement);
        Assert.Throws<CssLimitExceededException>(() => ReadAll(under));
    }

    [Fact]
    public void StopRules_applies_the_user_agent_sheet_from_the_element_that_would_pass_the_limit()
    {
        Document document = Page();
        DocumentStyles styles = DocumentStyles.Create(document, null, Limit(Total(document) / 3, MatchLimitBehavior.StopRules));
        styles.ComputeAll();

        Assert.True(styles.MatchLimitExceeded);
        Assert.Contains(styles.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);
        Node last = document.DocumentElement.QuerySelectorAll("li").Last();
        Assert.Equal("list-item", styles.GetStyle(last).GetPropertyValue("display"));
        // Not the navy the author gives a list item after the first: what it inherits from an element styled before the limit.
        Assert.Equal("olive", styles.GetStyle(last).GetPropertyValue("color"));
        Assert.Equal("blue", styles.GetStyle(document.DocumentElement.QuerySelector("div")).GetPropertyValue("color"));
        ReadAll(styles);
        styles.GetHighlightStyle(last, "selection");

        // Other views and restyles begin again and stop again, without throwing.
        ReadAll(styles.WithContext(StyleContext.Default with { Hover = last }));
        ReadAll(styles.WithContext(StyleContext.Default with { Media = StyleContext.Default.Media with { Width = 320 } }));
        Document next = Document.Parse("<!doctype html><style>" + Css + "</style>" + Body + "<p>new</p>");
        RestyleResult restyle = styles.Restyle(next, new StyleChange());
        ReadAll(restyle.Styles);
        Assert.True(restyle.FullRecompute);

        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Assert.True(live.MatchLimitExceeded);
        live.ApplyState(ElementStateChange.Hover(document.DocumentElement.QuerySelector("section p")));
        foreach (Node e in Elements(document))
        {
            live.GetStyle(e);
            live.GetPseudoStyle(e, PseudoElementKind.Before);
        }

        ReadAll(live.ToSnapshot());
    }

    [Fact]
    public void Each_change_of_a_live_document_has_a_count_of_its_own()
    {
        Document document = Page();
        DocumentStyles styles = DocumentStyles.Create(document, null, Limit(Total(document) + 10, MatchLimitBehavior.StopRules));
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node section = document.DocumentElement.QuerySelector("section");

        for (int i = 0; i < 200; i++)
        {
            live.ApplyState(i % 2 == 0 ? ElementStateChange.Hover(section) : ElementStateChange.Hover(default));
        }

        Assert.False(live.MatchLimitExceeded);
        live.ApplyState(ElementStateChange.Hover(section));
        Assert.Equal("lime", live.GetStyle(document.DocumentElement.QuerySelector("section p")).GetPropertyValue("color"));
    }

    // Pages that take minutes at 1 MB without a limit, in small.
    [Theory]
    [InlineData("rules-many-divs")]
    [InlineData("desc-rules")]
    public void Costly_pages_stop(string name)
    {
        string html = name == "rules-many-divs"
            ? "<style>" + string.Concat(Enumerable.Range(0, 3000).Select(i => "div{--v" + i + ":1}")) + "</style>" + Repeat("<div></div>", 3000)
            : "<style>" + Repeat("div div div p{color:red}", 3000) + "</style>" + Repeat("<div>", 200) + Repeat("<p></p>", 3000);
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(html), null, Limit(1_000_000, MatchLimitBehavior.StopRules));

        styles.ComputeAll();

        Assert.True(styles.MatchLimitExceeded);
    }

    private static string Repeat(string text, int times) => new StringBuilder(text.Length * times).Insert(0, text, times).ToString();
}
