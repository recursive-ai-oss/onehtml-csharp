using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Fuzz;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Hostile inputs for the cascade: they finish quickly and fail cleanly (a diagnostic, never a crash or a hang).</summary>
public class StyleLimitsTests
{
    private static void Fast(Action a, int seconds = 20)
    {
        var sw = Stopwatch.StartNew();
        a();
        Assert.True(sw.Elapsed.TotalSeconds < seconds, "took " + sw.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + " s");
    }

    [Fact]
    public void Deeply_nested_elements_do_not_recurse()
    {
        const int depth = 4000;
        var sb = new StringBuilder("<style>div{color:red} div div{margin-left:1px} div:has(> span){color:blue}</style>");
        for (int i = 0; i < depth; i++)
        {
            sb.Append("<div style=\"--a:").Append(i.ToString(CultureInfo.InvariantCulture)).Append("\">");
        }

        sb.Append("<span id=leaf>x</span>");
        Fast(() =>
        {
            Document doc = Document.Parse(sb.ToString());
            DocumentStyles s = DocumentStyles.Create(doc);
            Assert.True(s.ComputeAll() > depth);
            Node leaf = doc.GetElementById("leaf");
            Assert.Equal("blue", s.GetStyle(leaf).GetPropertyValue("color"));
            DocumentStyles o = s.WithContext(StyleContext.Default.WithHover(leaf));
            Assert.NotNull(o.GetStyle(leaf));
        });
    }

    [Fact]
    public void Many_rules_and_the_rule_limit()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 100_000; i++)
        {
            sb.Append(".c").Append(i.ToString(CultureInfo.InvariantCulture)).Append("{color:red}");
        }

        Fast(() =>
        {
            Document doc = Document.Parse("<style>" + sb + "</style><p class=c77>x");
            DocumentStyles s = DocumentStyles.Create(doc);
            Assert.Equal("red", s.GetStyle(doc.Root.QuerySelector("p")).GetPropertyValue("color"));
            DocumentStyles capped = DocumentStyles.Create(doc, null, new StyleSourceOptions { MaxRules = 1000 });
            Assert.Contains(capped.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);
            Assert.True(capped.RuleCount <= 1000 + 64);
        });
    }

    [Fact]
    public void Many_layers_and_the_layer_limit()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 70_000; i++)
        {
            sb.Append("@layer l").Append(i.ToString(CultureInfo.InvariantCulture)).Append("{p{color:red}}");
        }

        Fast(() =>
        {
            Document doc = Document.Parse("<style>" + sb + "</style><p>x");
            DocumentStyles s = DocumentStyles.Create(doc);
            _ = s.GetStyle(doc.Root.QuerySelector("p")).GetPropertyValue("color");
            Assert.Contains(s.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);
        });
    }

    [Theory]
    [InlineData("<!DOCTYPE html>", 3)]
    [InlineData("<!DOCTYPE html>", 20_000)]
    [InlineData("", 3)] // quirks mode: the names match whatever their case
    [InlineData("", 20_000)]
    public void A_repeated_class_takes_its_rules_once(string doctype, int times)
    {
        string css = string.Concat(Enumerable.Repeat(".y{color:red}", 2_000)) + ".z{width:1px}";
        string names = string.Join(' ', Enumerable.Range(0, times).Select(i => doctype.Length == 0 && i % 2 == 0 ? "Y" : "y")) + " z";
        Document doc = Document.Parse(doctype + "<style>" + css + "</style><p class='" + names + "'>x");
        long before = GC.GetAllocatedBytesForCurrentThread();
        ComputedStyle style = DocumentStyles.Create(doc).GetStyle(doc.Root.QuerySelector("p"));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 20_000_000);
        Assert.Equal("red", style.GetPropertyValue("color"));
        Assert.Equal("1px", style.GetPropertyValue("width"));
    }

    [Fact]
    public void One_very_long_layer_name_costs_its_length()
    {
        Document doc = Document.Parse("<style>@layer " + string.Join('.', Enumerable.Repeat("a", 30_000)) + "; p{color:red}</style><p>x");
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocumentStyles s = DocumentStyles.Create(doc);
        Assert.Equal("red", s.GetStyle(doc.Root.QuerySelector("p")).GetPropertyValue("color"));

        // The paths of all these layers hold 900 million characters; the layers themselves take a fraction of this.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100_000_000);
    }

    [Theory]
    [InlineData("self")] // one sheet imported again and again, importing itself
    [InlineData("fan")] // many names answered with the same long sheet
    public void Imported_sheets_stop_at_the_length_limit(string shape)
    {
        string sheet = shape == "self"
            ? string.Concat(Enumerable.Repeat("@import 'x';", 5_000))
            : string.Concat(Enumerable.Range(0, 5_000).Select(i => "@import '" + i.ToString(CultureInfo.InvariantCulture) + "';"));
        int asked = 0;
        var options = new StyleSourceOptions
        {
            BaseUrl = "https://x.test/",
            Resolver = _ =>
            {
                asked++;
                return new StylesheetResource(sheet);
            },
            ParseOptions = new CssParseOptions { MaxInputLength = 40 * sheet.Length },
        };
        DocumentStyles s = DocumentStyles.Create(Document.Parse("<link rel=stylesheet href=a><p>x"), null, options);
        Assert.Single(s.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);

        // The linked sheet, the imports that fit and the one that did not: no sheet past it is asked for or parsed.
        Assert.InRange(asked, 2, 12);
    }

    [Fact]
    public void Imports_within_the_length_limit_all_apply()
    {
        var options = new StyleSourceOptions
        {
            BaseUrl = "https://x.test/",
            Resolver = url => new StylesheetResource(url.EndsWith("/a", StringComparison.Ordinal) ? "@import 'b';@import 'b';" : "p{color:red}"),
            ParseOptions = new CssParseOptions { MaxInputLength = 96 },
        };
        Document doc = Document.Parse("<link rel=stylesheet href=a><p>x");
        DocumentStyles s = DocumentStyles.Create(doc, null, options);
        Assert.Empty(s.Diagnostics);
        Assert.Equal("red", s.GetStyle(doc.Root.QuerySelector("p")).GetPropertyValue("color"));
    }

    [Fact]
    public void A_restyle_drops_the_imports_a_fresh_compute_drops()
    {
        var options = new StyleSourceOptions
        {
            BaseUrl = "https://x.test/",
            Resolver = url => new StylesheetResource(url.EndsWith("/a", StringComparison.Ordinal) ? "@import 'b';" : url.EndsWith("/c", StringComparison.Ordinal) ? "@import 'd';@import 'b';" : url.EndsWith("/b", StringComparison.Ordinal) ? "p{color:red}" : "p{width:1px }"),
            ParseOptions = new CssParseOptions { MaxInputLength = 4 * 30 },
        };
        Document before = Document.Parse("<!DOCTYPE html><html><head><link rel=stylesheet href=a></head><body><p>x</p></body></html>");
        DocumentStyles styles = DocumentStyles.Create(before, null, options);
        Assert.Equal("red", styles.GetStyle(before.Root.QuerySelector("p")).GetPropertyValue("color"));

        // A sheet before the linked one takes up the room its import had.
        EditResult edit = before.Apply([Edit.InsertBefore(before.Root.QuerySelector("link"), "<link rel=stylesheet href=c>")]);
        DocumentStyles after = styles.Restyle(edit).Styles;
        DocumentStyles fresh = DocumentStyles.Create(edit.Document!, null, options);
        Node p = edit.Document!.Root.QuerySelector("p");
        foreach (string property in new[] { "color", "width" })
        {
            Assert.Equal(fresh.GetStyle(p).GetPropertyValue(property), after.GetStyle(p).GetPropertyValue(property));
        }

        Assert.Contains(fresh.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);
        Assert.Equal(fresh.Diagnostics.Select(d => d.Kind), after.Diagnostics.Select(d => d.Kind));
    }

    [Fact]
    public void Import_cycles_and_deep_chains_stop()
    {
        Fast(() =>
        {
            var opts = new StyleSourceOptions
            {
                BaseUrl = "https://x.test/p.html",
                Resolver = url =>
                {
                    string name = url[(url.LastIndexOf('/') + 1)..];
                    if (name == "self.css")
                    {
                        return new StylesheetResource(Encoding.UTF8.GetBytes("@import 'self.css'; p{color:red}"));
                    }

                    if (name.StartsWith('n') && int.TryParse(name.AsSpan(1, name.Length - 5), CultureInfo.InvariantCulture, out int k))
                    {
                        return new StylesheetResource(Encoding.UTF8.GetBytes("@import 'n" + (k + 1).ToString(CultureInfo.InvariantCulture) + ".css'; p{margin-top:" + k.ToString(CultureInfo.InvariantCulture) + "px}"));
                    }

                    return null;
                },
            };
            Document cyc = Document.Parse("<link rel=stylesheet href=self.css><p>x");
            DocumentStyles a = DocumentStyles.Create(cyc, null, opts);
            Assert.Contains(a.Diagnostics, d => d.Kind == StyleDiagnosticKind.ImportCycle);
            Assert.Equal("red", a.GetStyle(cyc.Root.QuerySelector("p")).GetPropertyValue("color"));
            Document chain = Document.Parse("<link rel=stylesheet href=n0.css><p>x");
            DocumentStyles b = DocumentStyles.Create(chain, null, opts);
            Assert.Contains(b.Diagnostics, d => d.Kind == StyleDiagnosticKind.ImportDepthExceeded);
            _ = b.GetStyle(chain.Root.QuerySelector("p"));
        });
    }

    [Fact]
    public void Variable_chains_across_elements_and_within_one_element()
    {
        const int n = 3000;
        var sb = new StringBuilder("<div style=\"--v0:1px");
        for (int i = 1; i < n; i++)
        {
            sb.Append(";--v").Append(i.ToString(CultureInfo.InvariantCulture)).Append(":var(--v").Append((i - 1).ToString(CultureInfo.InvariantCulture)).Append(')');
        }

        sb.Append(";margin-left:var(--v").Append(n - 1).Append(")\"><p id=p>x</p></div>");
        var chain = new StringBuilder();
        string open = "<div style=\"--a:var(--a, 1px)\">";
        for (int i = 0; i < n; i++)
        {
            chain.Append(open);
        }

        chain.Append("<i id=q></i>");
        Fast(() =>
        {
            Document d1 = Document.Parse(sb.ToString());
            DocumentStyles s1 = DocumentStyles.Create(d1);
            _ = s1.GetStyle(d1.GetElementById("p")).GetPropertyValue("margin-left");
            Document d2 = Document.Parse(chain.ToString());
            DocumentStyles s2 = DocumentStyles.Create(d2);
            _ = s2.GetStyle(d2.GetElementById("q")).GetPropertyValue("--a");
        });
    }

    [Fact]
    public void Nesting_that_would_double_the_selector_each_level_is_capped()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 40; i++)
        {
            sb.Append("&, &.x { ");
        }

        sb.Append("color: red");
        for (int i = 0; i < 40; i++)
        {
            sb.Append(" }");
        }

        Fast(() =>
        {
            Document doc = Document.Parse("<style>.a{" + sb + "}</style><p class=a>x");
            DocumentStyles s = DocumentStyles.Create(doc);
            _ = s.GetStyle(doc.Root.QuerySelector("p")).GetPropertyValue("color");
        });
    }

    [Fact]
    public void Style_target_survives_hostile_pages()
    {
        foreach (string css in new[] { "*{all:unset} @layer a{@layer b{@layer c{*{color:red}}}}", "@media (width>0) {@supports (display:grid) {*{--x:var(--x)}}}", "*{width:calc(var(--a) + var(--b))}" })
        {
            StyleTarget.Run(Encoding.UTF8.GetBytes("\u0001<div><p>a<a href=x>b</a></p></div>\0" + css));
        }
    }
}
