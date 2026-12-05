using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The style-level tests of WPT css/css-conditional/container-queries, run through computed styles. The pages are read from testdata/wpt/container (pinned
/// in SHA256SUMS), their scripts are not run; each test family is translated by the reader below, and the containers' sizes come from a small stand-in for layout
/// that resolves the pixel and percentage widths and heights the pages give their containers. Every case of a family that does not pass is listed in
/// <see cref="Documented"/> with its reason; testdata/wpt/container/expectations.tsv says for every file of the directory why it is or is not run here.
/// </summary>
public partial class WptContainerQueryTests(ITestOutputHelper output)
{
    private static string Dir { get; } = Path.Combine(TestPaths.TestData, "wpt", "container", "css", "css-conditional", "container-queries");

    // Cases that differ from the pages' expectations, with the reason. None are documented now: every case of the pages this class reads passes.
    private static string? Documented(string file, string name) => null;

    private static (string, Func<bool>) Case(string name, Func<bool> check) => (name, check);

    private static string Page(string name) => File.ReadAllText(Path.Combine(Dir, name));

    private static string Markup(string html) => Regex.Replace(html, @"<script\b[^>]*>.*?</script>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);

    // ---- the stand-in for layout ----

    /// <summary>Content-box sizes of the elements that are size or inline-size containers, from their specified widths and heights.</summary>
    internal static ContainerSizes Layout(Document d)
    {
        DocumentStyles styles = DocumentStyles.Create(d);
        var width = new Dictionary<int, double>();
        var height = new Dictionary<int, double>();
        var list = new List<KeyValuePair<Node, ContainerSize>>();
        foreach (Node e in d.Root.DescendantElements)
        {
            string type = styles.GetStyle(e).GetPropertyValue("container-type");
            if (type.Contains("size", StringComparison.Ordinal))
            {
                list.Add(new KeyValuePair<Node, ContainerSize>(e, new ContainerSize(ContentWidth(styles, e, width), ContentHeight(styles, e, width, height))));
            }
        }

        return ContainerSizes.Create(list);
    }

    private static double Px(string text) =>
        text.EndsWith("px", StringComparison.Ordinal) && double.TryParse(text[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

    private static double Edges(ComputedStyle s, bool horizontal)
    {
        string[] names = horizontal
            ? ["padding-left", "padding-right", "border-left-width", "border-right-width"]
            : ["padding-top", "padding-bottom", "border-top-width", "border-bottom-width"];
        double sum = 0;
        foreach (string n in names)
        {
            sum += Px(s.GetComputedValue(n));
        }

        return sum;
    }

    private static double ContentWidth(DocumentStyles styles, Node e, Dictionary<int, double> cache)
    {
        if (cache.TryGetValue(e.Index, out double known))
        {
            return known;
        }

        ComputedStyle s = styles.GetStyle(e);
        Node p = e.ParentElement;
        double parent = p.IsNull ? 1280 : ContentWidth(styles, p, cache);
        string w = s.GetComputedValue("width").Trim();
        double used = w.EndsWith("px", StringComparison.Ordinal) ? Px(w)
            : w.EndsWith('%') ? parent * double.Parse(w[..^1], CultureInfo.InvariantCulture) / 100
            : parent;
        bool specified = w != "auto";
        double content = specified && s.GetComputedValue("box-sizing") == "border-box" ? Math.Max(0, used - Edges(s, true)) : specified ? used : Math.Max(0, used - Edges(s, true));
        cache[e.Index] = content;
        return content;
    }

    private static double ContentHeight(DocumentStyles styles, Node e, Dictionary<int, double> widths, Dictionary<int, double> cache)
    {
        if (cache.TryGetValue(e.Index, out double known))
        {
            return known;
        }

        ComputedStyle s = styles.GetStyle(e);
        Node p = e.ParentElement;
        string h = s.GetComputedValue("height").Trim();
        double content = 0;
        if (h.EndsWith("px", StringComparison.Ordinal))
        {
            content = Px(h);
        }
        else if (h.EndsWith('%') && !p.IsNull)
        {
            content = ContentHeight(styles, p, widths, cache) * double.Parse(h[..^1], CultureInfo.InvariantCulture) / 100;
        }

        if (h != "auto" && s.GetComputedValue("box-sizing") == "border-box")
        {
            content = Math.Max(0, content - Edges(s, false));
        }

        cache[e.Index] = content;
        return content;
    }

    /// <summary>The value of a property of the element with this id, in a page with a style element added, under the container sizes the page's own styles imply.</summary>
    private static string ValueIn(string markup, string extraStyle, string id, string property)
    {
        int end = markup.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        string html = end >= 0 ? markup.Insert(end, extraStyle) : markup + extraStyle;
        Document d = Document.Parse(html);
        return ValueOf(d, d.GetElementById(id), property);
    }

    private static string ValueOf(Document d, Node element, string property)
    {
        DocumentStyles s = DocumentStyles.Create(d, StyleContext.Default.WithContainerSizes(Layout(d)));
        return s.GetStyle(element).GetComputedValue(property);
    }

    private void Run(string file, IEnumerable<(string Name, Func<bool> Check)> cases, int minimum)
    {
        int ran = 0, passed = 0, documented = 0;
        var unexpected = new List<string>();
        foreach ((string name, Func<bool> check) in cases)
        {
            ran++;
            bool ok = check();
            string key = file + "|" + name;
            if (ok)
            {
                passed++;
            }
            else if (Documented(file, name) is not null)
            {
                documented++;
            }
            else
            {
                unexpected.Add("fails: " + key);
            }
        }

        output.WriteLine($"{file}: {ran} cases, {passed} pass, {documented} documented");
        Assert.True(ran >= minimum, file + " ran " + ran + " cases");
        Assert.True(unexpected.Count == 0, string.Join("\n", unexpected));
    }

    // ---- query-evaluation.html and query-evaluation-style.html: test_query('<query>', expected) ----

    [GeneratedRegex(@"test_query_with_custom_properties\(\s*'((?:[^'\\]|\\.)*)'\s*,\s*\[(.*?)\]\s*,\s*(true|false)\s*\)", RegexOptions.Singleline)]
    private static partial Regex CustomPropertyCall();

    [GeneratedRegex(@"test_query\(\s*(?:'((?:[^'\\]|\\.)*)'|""((?:[^""\\]|\\.)*)"")\s*,\s*(true|false)\s*\)")]
    private static partial Regex TestQueryCall();

    [Theory]
    [InlineData("query-evaluation.html", 38)]
    [InlineData("query-evaluation-style.html", 90)]
    public void Higher_level_query_evaluation(string file, int minimum)
    {
        string html = Page(file);
        string markup = Markup(html);
        var cases = new List<(string, Func<bool>)>();
        foreach (Match m in TestQueryCall().Matches(html))
        {
            string query = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            string expected = m.Groups[3].Value;
            cases.Add(Case(query, () => ValueIn(markup, "<style>@container " + query + " { #inner { --applied:true; } }</style>", "inner", "--applied") == expected));
        }

        // test_query_with_custom_properties(query, [[name, value], ...], expected): the pairs are set on #container before the query is tested.
        foreach (Match m in CustomPropertyCall().Matches(html))
        {
            string query = m.Groups[1].Value;
            string expected = m.Groups[3].Value;
            var style = new System.Text.StringBuilder();
            foreach (Match pair in Regex.Matches(m.Groups[2].Value, @"\[\s*'([^']*)'\s*,\s*'([^']*)'\s*\]"))
            {
                style.Append(pair.Groups[1].Value).Append(':').Append(pair.Groups[2].Value).Append(';');
            }

            string withProps = markup.Replace("<div id=container ", "<div id=container style=\"" + style + "\" ", StringComparison.Ordinal);
            cases.Add(Case(query + " with " + style, () => ValueIn(withProps, "<style>@container " + query + " { #inner { --applied:true; } }</style>", "inner", "--applied") == expected));
        }

        Run(file, cases, minimum);
    }

    // ---- container-selection.html: test_applied / test_rejected (prelude, selector) ----

    [GeneratedRegex(@"test_(applied|rejected)\(\s*'((?:[^'\\]|\\.)*)'\s*,\s*'((?:[^'\\]|\\.)*)'\s*\)")]
    private static partial Regex SelectionCall();

    [Fact]
    public void Container_selection_by_name_and_implicit_selection()
    {
        string html = Page("container-selection.html");
        string markup = Markup(html);
        var cases = new List<(string, Func<bool>)>();
        foreach (Match m in SelectionCall().Matches(html))
        {
            bool applied = m.Groups[1].Value == "applied";
            string prelude = m.Groups[2].Value, selector = m.Groups[3].Value;
            cases.Add(Case(prelude + " for " + selector, () =>
            {
                Document d = Document.Parse(markup + "<style>@container " + prelude + " { span { --match:true; } }</style>");
                Node target = d.Root.QuerySelector(selector);
                return ValueOf(d, target, "--match") == (applied ? "true" : string.Empty);
            }));
        }

        Run("container-selection.html", cases, 20);
    }

    // ---- size-feature-evaluation.html: the loops of the page, over a horizontal and a vertical container ----

    [Fact]
    public void Size_features_evaluate_against_the_content_box_of_a_horizontal_and_a_vertical_container()
    {
        string html = Page("size-feature-evaluation.html");
        string markup = Markup(html);
        var cases = new List<(string, Func<bool>)>();
        void Evaluate(string cls, string query, bool expected) =>
            cases.Add(Case(query + " (." + cls + ")", () =>
            {
                string withClass = markup.Replace("<div id=container>", "<div id=container class=" + cls + ">", StringComparison.Ordinal);
                return ValueIn(withClass, "<style>@container " + query + " { #target { --applied:true; } }</style>", "target", "--applied") == (expected ? "true" : string.Empty);
            }));

        foreach (string cls in new[] { "horizontal", "vertical" })
        {
            string w = cls == "horizontal" ? "inline" : "block";
            string h = cls == "horizontal" ? "block" : "inline";
            Evaluate(cls, "(width < 100px)", false);
            Evaluate(cls, "(width >= 100px)", true);
            Evaluate(cls, "(min-width: 100px)", true);
            Evaluate(cls, "(min-width: 101px)", false);
            Evaluate(cls, "(max-width: 100px)", true);
            Evaluate(cls, "(max-width: 99px)", false);
            Evaluate(cls, "(height < 200px)", false);
            Evaluate(cls, "(height >= 200px)", true);
            Evaluate(cls, "(min-height: 200px)", true);
            Evaluate(cls, "(min-height: 201px)", false);
            Evaluate(cls, "(max-height: 200px)", true);
            Evaluate(cls, "(max-height: 199px)", false);
            Evaluate(cls, $"({w}-size < 100px)", false);
            Evaluate(cls, $"({w}-size >= 100px)", true);
            Evaluate(cls, $"(min-{w}-size: 100px)", true);
            Evaluate(cls, $"(min-{w}-size: 101px)", false);
            Evaluate(cls, $"(max-{w}-size: 100px)", true);
            Evaluate(cls, $"(max-{w}-size: 99px)", false);
            Evaluate(cls, $"({h}-size < 200px)", false);
            Evaluate(cls, $"({h}-size >= 200px)", true);
            Evaluate(cls, $"(min-{h}-size: 200px)", true);
            Evaluate(cls, $"(min-{h}-size: 201px)", false);
            Evaluate(cls, $"(max-{h}-size: 200px)", true);
            Evaluate(cls, $"(max-{h}-size: 199px)", false);
            Evaluate(cls, "(orientation: landscape)", false);
            Evaluate(cls, "(orientation: portrait)", true);
            Evaluate(cls, "(aspect-ratio: 1/2)", true);
            Evaluate(cls, "(aspect-ratio: 2/1)", false);
        }

        Run("size-feature-evaluation.html", cases, 56);
    }

    // ---- container-nested.html: the tests that only read computed values ----

    [GeneratedRegex(@"test\(\s*\(\)\s*=>\s*\{(.*?)\}\s*,\s*'([^']*)'\s*\)\s*;", RegexOptions.Singleline)]
    private static partial Regex TestBlock();

    [GeneratedRegex(@"assert_equals\(\s*getComputedStyle\(\s*(\w+)\s*\)\.getPropertyValue\('([^']+)'\)\s*,\s*'([^']*)'\s*\)")]
    private static partial Regex ComputedAssert();

    [Fact]
    public void Nested_container_rules_select_their_containers_independently()
    {
        string html = Page("container-nested.html");
        Document d = Document.Parse(Markup(html));
        DocumentStyles s = DocumentStyles.Create(d, StyleContext.Default.WithContainerSizes(Layout(d)));
        var cases = new List<(string, Func<bool>)>();
        foreach (Match block in TestBlock().Matches(html))
        {
            if (block.Groups[1].Value.Contains(".style.", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match a in ComputedAssert().Matches(block.Groups[1].Value))
            {
                cases.Add(Case(block.Groups[2].Value + " " + a.Groups[2].Value, () => s.GetStyle(d.GetElementById(a.Groups[1].Value)).GetComputedValue(a.Groups[2].Value) == a.Groups[3].Value));
            }
        }

        Run("container-nested.html", cases, 6);
    }
}
