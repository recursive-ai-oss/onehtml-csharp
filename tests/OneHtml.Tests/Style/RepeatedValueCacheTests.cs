using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Work that repeats from element to element (parsing a substituted value, computing a registered property or a whole set of custom properties) is remembered. The styles must be those of a
/// computation that remembers nothing, whatever the cache's size and however many threads read.
/// </summary>
public class RepeatedValueCacheTests
{
    private static readonly string[] Custom = ["--a", "--b", "--c", "--d", "--len", "--num", "--col", "--any"];

    private static readonly string[] Values =
    [
        "1px", "2em", "3rem", "0", "7", "red", "currentcolor", "light-dark(red, blue)", "10%", "calc(1em + 2px)", "1lh", "5vw", "a b c", "", "initial", "inherit",
        "unset", "var(--a)", "var(--b, 4px)", "var(--c, var(--d))", "var(--len)", "calc(var(--num) * 1px)", "var(--col)", "var(--missing)", "var(--any) var(--a)",
        "var(--a) !important", "env(safe-area-inset-top, 2px)", "attr(data-w px, 9px)", "attr(data-t)", "\"q\"", "rgb(1, 2, 3)", "(x [y] {z})", "dark", "2px", "2px",
    ];

    private static readonly string[] Properties =
        ["width", "height", "color", "margin", "margin-left", "padding", "font-size", "font-family", "line-height", "background", "border", "display", "content", "color-scheme"];

    private static readonly string[] Read =
    [
        "width", "height", "color", "margin-left", "margin-top", "padding-left", "font-size", "font-family", "line-height", "background-color", "border-top-width",
        "border-top-color", "display", "content", "--a", "--b", "--c", "--d", "--len", "--num", "--col", "--any",
    ];

    private static string Page(int seed)
    {
        var r = new Random(seed);
        string Pick(string[] from) => from[r.Next(from.Length)];
        var sb = new StringBuilder("<!doctype html><style>");
        sb.Append("@property --len { syntax: '<length>'; inherits: false; initial-value: 3px }")
          .Append("@property --num { syntax: '<number>'; inherits: true; initial-value: 2 }")
          .Append("@property --col { syntax: '<color>'; inherits: true; initial-value: green }")
          .Append("*, ::before { --a: 1px; --len: 1em }");
        for (int rule = 0; rule < 10; rule++)
        {
            sb.Append(".k").Append(rule).Append('{');
            for (int d = r.Next(1, 6); d > 0; d--)
            {
                sb.Append(r.Next(2) == 0 ? Pick(Custom) : Pick(Properties)).Append(':').Append(Pick(Values)).Append(';');
            }

            sb.Append('}');
        }

        sb.Append("</style><body>");
        int open = 0;
        for (int e = 0; e < 60; e++)
        {
            // Few class combinations, and a style of its own for many elements: their children are computed one by one from the same inputs.
            int k = r.Next(3);
            sb.Append("<div class='k").Append(k).Append(" k").Append(k + r.Next(2)).Append('\'');
            if (r.Next(4) == 0)
            {
                sb.Append(" data-w=").Append(r.Next(3)).Append(" data-t=").Append(r.Next(2) == 0 ? "x" : "y");
                sb.Append(" style='").Append(Pick(Custom)).Append(':').Append(Pick(Values)).Append('\'');
            }
            else if (r.Next(2) == 0)
            {
                sb.Append(" style='order:").Append(e).Append(r.Next(3) == 0 ? ";font-size:" + r.Next(10, 20) + "px" : "").Append('\'');
            }

            sb.Append('>');
            open++;
            while (open > 0 && r.Next(3) == 0)
            {
                sb.Append("</div>");
                open--;
            }
        }

        return sb.ToString();
    }

    private static string Dump(Document doc, DocumentStyles styles)
    {
        var sb = new StringBuilder();
        foreach (Node e in doc.Root.DescendantElements)
        {
            ComputedStyle s = styles.GetStyle(e);
            foreach (string p in Read)
            {
                sb.Append(s.GetPropertyValue(p)).Append('|');
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    [Fact]
    public void Random_pages_get_the_same_styles_with_any_cache_size()
    {
        for (int seed = 0; seed < 250; seed++)
        {
            Document doc = Document.Parse(Page(seed));
            string plain = Dump(doc, DocumentStyles.Create(doc, options: new StyleSourceOptions { ValueCacheCapacity = 0 }));
            foreach (int capacity in new[] { 2, 4096 })
            {
                string cached = Dump(doc, DocumentStyles.Create(doc, options: new StyleSourceOptions { ValueCacheCapacity = capacity }));
                Assert.True(plain == cached, "seed " + seed + ", capacity " + capacity);
            }
        }
    }

    [Fact]
    public void Restyles_after_sheet_changes_equal_a_new_computation()
    {
        // What is remembered from the styles before a change of the sheets goes on to the next ones, also where a registration changed.
        for (int seed = 0; seed < 60; seed++)
        {
            Document doc = Document.Parse(Page(seed));
            DocumentStyles styles = DocumentStyles.Create(doc);
            Dump(doc, styles);
            for (int step = 0; step < 4; step++)
            {
                Node sheet = doc.Root.QuerySelector("style");
                string css = sheet.TextContent!;
                css = step switch
                {
                    0 => css.Replace("syntax: '<length>'", "syntax: '<number>'", StringComparison.Ordinal).Replace("initial-value: 3px", "initial-value: 3", StringComparison.Ordinal),
                    1 => css.Replace("1px", "6px", StringComparison.Ordinal),
                    2 => css.Replace("syntax: '<number>'", "syntax: '*'", StringComparison.Ordinal),
                    _ => css + ".k0{--a:2em;--len:var(--a)}",
                };
                EditResult edit = doc.Apply([Edit.ReplaceText(sheet, css)]);
                doc = edit.Document!;
                styles = styles.Restyle(edit).Styles;
                string fresh = Dump(doc, DocumentStyles.Create(doc, options: new StyleSourceOptions { ValueCacheCapacity = 0 }));
                Assert.True(fresh == Dump(doc, styles), "seed " + seed + ", step " + step);
            }
        }
    }

    [Fact]
    public void A_registered_length_follows_each_elements_font_size_and_color_scheme()
    {
        // The same parent set and the same declarations on every <i>: only what the registered values resolve against differs.
        const string Html = "<style>@property --len { syntax: '<length>'; inherits: true; initial-value: 0px }"
            + "@property --col { syntax: '<color>'; inherits: true; initial-value: red }"
            + "i { --len: 2em; --col: light-dark(red, blue); color-scheme: light dark }</style>"
            + "<b><i style='font-size:10px'></i><i style='font-size:20px'></i><i style='font-size:10px;order:1'></i><i style='color-scheme:dark;font-size:10px'></i></b>";
        Document doc = Document.Parse(Html);
        DocumentStyles styles = DocumentStyles.Create(doc);
        var read = new List<string>();
        foreach (Node e in doc.Root.QuerySelectorAll("i"))
        {
            ComputedStyle s = styles.GetStyle(e);
            read.Add(s.GetPropertyValue("--len") + " " + s.GetPropertyValue("--col"));
        }

        Assert.Equal(["20px rgb(255, 0, 0)", "40px rgb(255, 0, 0)", "20px rgb(255, 0, 0)", "20px rgb(0, 0, 255)"], read);
    }

    [Fact]
    public void Concurrent_readers_of_one_object_get_the_plain_styles()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            Document doc = Document.Parse(Page(seed));
            string plain = Dump(doc, DocumentStyles.Create(doc, options: new StyleSourceOptions { ValueCacheCapacity = 0 }));
            DocumentStyles shared = DocumentStyles.Create(doc, options: new StyleSourceOptions { ValueCacheCapacity = 8 });
            var dumps = new string[8];
            Parallel.For(0, dumps.Length, i => dumps[i] = Dump(doc, shared));
            Assert.All(dumps, d => Assert.Equal(plain, d));
        }
    }

    [Fact]
    public void Substitution_for_text_only_gives_the_text_and_status_of_a_full_substitution()
    {
        var r = new Random(7);
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["--a"] = "1px", ["--b"] = " ( ", ["--c"] = "", ["--d"] = "\"open" };
        string[] parts = ["var(--a)", "var(--b)", "var(--c)", "var(--d)", "var(--e, x)", "var(--e)", " ", "(", ")", "url(", "/*", "*/", "'", ",", "\\", "q"];
        for (int i = 0; i < 5000; i++)
        {
            var sb = new StringBuilder();
            for (int n = r.Next(1, 8); n > 0; n--)
            {
                sb.Append(parts[r.Next(parts.Length)]);
            }

            ComponentValueList value = CssTree.ParseComponentValueList(sb.ToString()).Values;
            foreach (VarLimits limits in new[] { VarLimits.Default, new VarLimits { MaxOutputLength = 6 } })
            {
                SubstitutionResult full = VarSubstitution.Substitute(value, values, limits);
                SubstitutionResult text = VarSubstitution.Substitute(value, values, limits, null, textOnly: true);
                Assert.Equal((full.Status, full.Text), (text.Status, text.Text));
            }
        }
    }
}
