using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A CSS-wide keyword on a shorthand sets every longhand it covers, reset-only ones included, to that keyword (CSS Cascade 4 section 7.3.1;
/// CSS Fonts 4 section 2.8 for <c>font</c>).
/// </summary>
public class ShorthandKeywordTests
{
    private static ComputedStyle Style(string css, string html = "<div><div id=c></div></div>")
    {
        DocumentStyles s = CascadeTests.Styles("<style>" + css + "</style>" + html);
        return s.GetStyle(s.Document.GetElementById("c"));
    }

    private static ComputedStyle Parent(string css, string html = "<div id=p><div id=c></div></div>")
    {
        DocumentStyles s = CascadeTests.Styles("<style>" + css + "</style>" + html);
        return s.GetStyle(s.Document.GetElementById("p"));
    }

    [Fact]
    public void Font_inherit_takes_the_parents_computed_font_size()
    {
        const string Css = "div{font:1.25em/1 serif;width:10em} #c{font:inherit}";
        ComputedStyle c = Style(Css);
        ComputedStyle p = Parent(Css);
        Assert.Equal(p.FontSizePx, c.FontSizePx);
        Assert.Equal(200, c.FontSizePx * 10);
        Assert.Equal(p.GetComputedValue("font-size"), c.GetComputedValue("font-size"));
        Assert.Equal("20px", c.GetValue("font-size")!.Text);
        Assert.Equal("20px", c.GetComputedValue("font-size"));
        Assert.Equal(p.GetComputedValue("font-family"), c.GetComputedValue("font-family"));
        Assert.Equal(p.GetComputedValue("line-height"), c.GetComputedValue("line-height"));
    }

    [Theory]
    [InlineData("font-size:inherit")]
    [InlineData("font:inherit")]
    [InlineData("all:inherit")]
    public void Inherited_font_size_is_not_scaled_a_second_time(string decl)
    {
        const string Html = "<div style='font-size:10px'><div id=p style='font-size:150%'><div id=c><div id=g></div></div></div></div>";
        DocumentStyles s = CascadeTests.Styles("<style>#c{" + decl + "} #g{font-size:inherit}</style>" + Html);
        Assert.Equal(15, s.GetStyle(s.Document.GetElementById("c")).FontSizePx);
        Assert.Equal("15px", s.GetStyle(s.Document.GetElementById("c")).GetComputedValue("font-size"));
        Assert.Equal("15px", s.GetStyle(s.Document.GetElementById("g")).GetComputedValue("font-size"));
    }

    [Fact]
    public void Font_inherit_reaches_the_reset_only_subproperties()
    {
        const string Css = "#p{font:italic small-caps 700 12px/20px serif;font-stretch:condensed;font-kerning:none;font-variant-ligatures:none;font-size-adjust:0.5} #c{font:inherit}";
        ComputedStyle c = Style(Css, "<div id=p><div id=c></div></div>");
        Assert.Equal("75%", c.GetComputedValue("font-stretch"));
        Assert.Equal("none", c.GetComputedValue("font-kerning"));
        Assert.Equal("none", c.GetComputedValue("font-variant-ligatures"));
        Assert.Equal("0.5", c.GetComputedValue("font-size-adjust"));
        Assert.Equal("italic", c.GetComputedValue("font-style"));
        Assert.Equal("700", c.GetComputedValue("font-weight"));
        Assert.Equal("20px", c.GetComputedValue("line-height"));
    }

    [Fact]
    public void Font_initial_and_unset()
    {
        const string P = "#p{font:italic 700 20px/30px serif;font-kerning:none}";
        ComputedStyle initial = Style(P + "#c{font:initial}", "<div id=p><div id=c></div></div>");
        Assert.Equal(16, initial.FontSizePx);
        Assert.Equal("normal", initial.GetComputedValue("font-style"));
        Assert.Equal("auto", initial.GetComputedValue("font-kerning"));
        ComputedStyle unset = Style(P + "#c{font:unset}", "<div id=p><div id=c></div></div>");
        Assert.Equal(20, unset.FontSizePx);
        Assert.Equal("italic", unset.GetComputedValue("font-style"));
        Assert.Equal("30px", unset.GetComputedValue("line-height"));
        // font-kerning inherits, so it is reset-only for the shorthand yet unset still inherits it.
        Assert.Equal("none", unset.GetComputedValue("font-kerning"));
    }

    [Fact]
    public void Margin_and_border_inherit_initial_unset()
    {
        const string P = "#p{margin:1em 2em;border:3px solid red;font-size:10px}#c{font-size:5px;";
        ComputedStyle i = Style(P + "margin:inherit;border:inherit}", "<div id=p><div id=c></div></div>");
        Assert.Equal("10px", i.GetComputedValue("margin-top"));
        Assert.Equal("20px", i.GetComputedValue("margin-left"));
        Assert.Equal("3px", i.GetComputedValue("border-top-width"));
        Assert.Equal("solid", i.GetComputedValue("border-left-style"));
        Assert.Equal("rgb(255, 0, 0)", i.GetComputedValue("border-bottom-color"));
        ComputedStyle n = Style(P + "margin:initial;border:initial}", "<div id=p><div id=c></div></div>");
        Assert.Equal("0px", n.GetComputedValue("margin-top"));
        Assert.Equal("none", n.GetComputedValue("border-left-style"));
        ComputedStyle u = Style(P + "margin:unset;border:unset}", "<div id=p><div id=c></div></div>");
        Assert.Equal("0px", u.GetComputedValue("margin-left"));
        Assert.Equal("none", u.GetComputedValue("border-top-style"));
    }

    [Fact]
    public void Background_inherit_initial_unset()
    {
        const string P = "#p{background:red no-repeat;background-position:3em 4em;font-size:10px}#c{font-size:5px;";
        ComputedStyle i = Style(P + "background:inherit}", "<div id=p><div id=c></div></div>");
        Assert.Equal("rgb(255, 0, 0)", i.GetComputedValue("background-color"));
        Assert.Equal("no-repeat", i.GetComputedValue("background-repeat"));
        Assert.Equal("30px 40px", i.GetComputedValue("background-position"));
        ComputedStyle n = Style(P + "background:initial}", "<div id=p><div id=c></div></div>");
        Assert.Equal("rgba(0, 0, 0, 0)", n.GetComputedValue("background-color"));
                ComputedStyle u = Style(P + "background:unset}", "<div id=p><div id=c></div></div>");
        Assert.Equal("rgba(0, 0, 0, 0)", u.GetComputedValue("background-color"));
        Assert.Equal("repeat", u.GetComputedValue("background-repeat"));
    }

    [Fact]
    public void All_inherit_initial_unset()
    {
        const string P = "#p{margin:2px;color:red;display:inline-block;font-size:10px;direction:rtl}#c{font-size:5px;";
        ComputedStyle i = Style(P + "all:inherit}", "<div id=p><div id=c></div></div>");
        Assert.Equal("2px", i.GetComputedValue("margin-top"));
        Assert.Equal("inline-block", i.GetComputedValue("display"));
        Assert.Equal(10, i.FontSizePx);
        ComputedStyle n = Style(P + "all:initial}", "<div id=p><div id=c></div></div>");
        Assert.Equal("0px", n.GetComputedValue("margin-top"));
        Assert.Equal("inline", n.GetComputedValue("display"));
        Assert.Equal("rgb(0, 0, 0)", n.GetComputedValue("color"));
        ComputedStyle u = Style(P + "all:unset}", "<div id=p><div id=c></div></div>");
        Assert.Equal("0px", u.GetComputedValue("margin-top"));
        Assert.Equal("rgb(255, 0, 0)", u.GetComputedValue("color"));
        Assert.Equal("inline", u.GetComputedValue("display"));
        Assert.Equal("rtl", u.GetComputedValue("direction"));
    }

    // Chrome for Testing 156.0.8078.47: <markup> TAB <property> TAB <getComputedStyle value>, the markup holding the element `c` that was measured
    // (tools/capture/shorthand_keyword_probe.html records it).
    [Fact]
    public void Computed_values_of_shorthand_keywords_equal_Chrome_156()
    {
        string path = System.IO.Path.Combine(TestPaths.TestData, "chrome", "shorthand-keyword-156.tsv");
        string[][] rows = [.. System.IO.File.ReadLines(path).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t'))];
        Assert.NotEmpty(rows);
        var failures = new System.Text.StringBuilder();
        int bad = 0;
        foreach (IGrouping<string, string[]> g in rows.GroupBy(r => r[0]))
        {
            DocumentStyles s = CascadeTests.Styles("<!doctype html>" + g.Key);
            ComputedStyle c = s.GetStyle(s.Document.GetElementById("c"));
            foreach (string[] r in g)
            {
                string actual = c.GetComputedValue(r[1]);
                if (actual != r[2] && bad++ < 40)
                {
                    failures.Append(g.Key).Append(" | ").Append(r[1]).Append(": Chrome ").Append(r[2]).Append(", ours ").Append(actual).Append('\n');
                }
            }
        }

        Assert.True(bad == 0, bad + " rows differ\n" + failures);
    }

    [Fact]
    public void Revert_on_a_shorthand_rolls_back_every_longhand()
    {
        // The user-agent sheet gives a div no margin and h1 a block margin; an author revert falls back to it.
        ComputedStyle c = Style("#c{margin:7px;font:revert}", "<h1 id=c></h1>");
        Assert.Equal("7px", c.GetComputedValue("margin-top"));
        Assert.Equal("32px", c.GetComputedValue("font-size"));
        ComputedStyle m = Style("#c{margin:revert}", "<h1 id=c></h1>");
        Assert.Equal("21.44px", m.GetComputedValue("margin-top"));
    }
}
