using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The legacy <c>overflow: overlay</c> keyword, <c>display: math</c> and the style argument of <c>counter()</c> and <c>counters()</c>, against the
/// specifications and the recording of Chrome for Testing 156.0.8078.47.
/// </summary>
public class OverflowMathCounterTests
{
    private static ComputedStyle T(string markup)
    {
        DocumentStyles s = CascadeTests.Styles("<!doctype html>" + markup);
        return s.GetStyle(s.Document.GetElementById("t"));
    }

    private static string Before(string css)
    {
        DocumentStyles s = CascadeTests.Styles("<!doctype html><style>#t::before{content:\"early\";" + css + "}</style><div id=t></div>");
        return s.GetPseudoStyle(s.Document.GetElementById("t"), PseudoElementKind.Before)!.GetComputedValue("content");
    }

    [Theory]
    [InlineData("overflow-x:overlay", "auto", "auto")]
    [InlineData("overflow-y:OVERLAY", "auto", "auto")]
    [InlineData("overflow:overlay", "auto", "auto")]
    [InlineData("overflow:overlay hidden", "auto", "hidden")]
    [InlineData("overflow:clip overlay", "clip", "auto")]
    [InlineData("overflow:visible overlay", "auto", "auto")]
    [InlineData("overflow-x:overlay;overflow-x:bogus", "auto", "auto")]
    [InlineData("overflow:hidden;overflow:overlay bogus", "hidden", "hidden")]
    [InlineData("overflow:overlay scroll auto", "visible", "visible")]
    [InlineData("overflow-x:overlay overlay", "visible", "visible")]
    public void Overflow_overlay_is_accepted_and_computes_as_auto(string decl, string x, string y)
    {
        ComputedStyle t = T("<div id=t style=\"" + decl + "\"></div>");
        Assert.Equal(x, t.GetComputedValue("overflow-x"));
        Assert.Equal(y, t.GetComputedValue("overflow-y"));
    }

    [Fact]
    public void Overflow_overlay_gives_the_auto_keyword_in_the_typed_view()
    {
        Assert.Equal(OverflowValue.Auto, T("<div id=t style=\"overflow-x:overlay\"></div>").OverflowX);
    }

    [Theory]
    [InlineData("math", "math")]
    [InlineData("inline math", "math")]
    [InlineData("block math", "block math")]
    [InlineData("MATH", "math")]
    [InlineData("math block", "block math")]
    public void Display_math_defaults_to_inline_math(string input, string expected)
    {
        Assert.True(DisplayValue.TryParse(CssTree.ParseComponentValueList(input).Values, out DisplayValue d));
        Assert.Equal(expected, d.ToCss());
    }

    [Theory]
    [InlineData("flow math")]
    [InlineData("math list-item")]
    [InlineData("inline-math")]
    public void Display_math_does_not_combine_with_other_inner_types(string input)
    {
        Assert.False(DisplayValue.TryParse(CssTree.ParseComponentValueList(input).Values, out _));
    }

    [Theory]
    [InlineData("float:left;display:math")]
    [InlineData("position:absolute;display:inline math")]
    public void A_floated_or_positioned_math_box_is_blockified_to_block_math(string decl)
    {
        Assert.Equal("block math", T("<math id=t style=\"" + decl + "\"></math>").GetComputedValue("display"));
    }

    [Theory]
    [InlineData("counter(c, none)")]
    [InlineData("counters(c, \".\", none)")]
    [InlineData("counter(c, NONE)")]
    [InlineData("counter(c, \"x\")")]
    [InlineData("counter(c, 1)")]
    [InlineData("counter(c, inherit)")]
    [InlineData("counter(c, default)")]
    [InlineData("counter(c, decimal foo)")]
    [InlineData("counter(c, symbols())")]
    [InlineData("counter(c, symbols(numeric \"0\"))")]
    [InlineData("counter(c,)")]
    [InlineData("counters(c, \".\", )")]
    public void An_invalid_counter_style_drops_the_declaration_so_the_earlier_one_wins(string value)
    {
        Assert.Equal("\"early\"", Before("content:" + value));
    }

    [Theory]
    [InlineData("counter(c, decimal)", "counter(c, decimal)")]
    [InlineData("counter(c, symbols(cyclic \"*\"))", "counter(c, symbols(cyclic \"*\"))")]
    [InlineData("counters(c, \".\", upper-roman)", "counters(c, \".\", upper-roman)")]
    [InlineData("counter(c, foo)", "counter(c, foo)")]
    [InlineData("counter(none)", "counter(none)")]
    public void A_valid_counter_style_is_kept(string value, string expected)
    {
        Assert.Equal(expected, Before("content:" + value));
    }

    // The recording of Chrome for Testing 156.0.8078.47: <markup> TAB <property> TAB <value>.
    private static readonly (string Markup, string Property, string Expected)[] Rows =
        File.Exists(Path.Combine(TestPaths.TestData, "chrome", "overflow-math-counter-156.tsv"))
            ? [.. File.ReadLines(Path.Combine(TestPaths.TestData, "chrome", "overflow-math-counter-156.tsv")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).Select(p => (p[0], p[1], p[2]))]
            : [];

    [Fact]
    public void Computed_values_equal_Chrome_156()
    {
        Assert.NotEmpty(Rows);
        var failures = new StringBuilder();
        int bad = 0;
        foreach (IGrouping<string, (string Markup, string Property, string Expected)> g in Rows.GroupBy(r => r.Markup))
        {
            DocumentStyles s = CascadeTests.Styles("<!doctype html>" + g.Key);
            Node t = s.Document.GetElementById("t");
            foreach ((_, string property, string expected) in g)
            {
                string actual = property.StartsWith("::before|", StringComparison.Ordinal)
                    ? s.GetPseudoStyle(t, PseudoElementKind.Before)?.GetComputedValue(property.Substring(9)) ?? "none"
                    : s.GetStyle(t).GetComputedValue(property);
                // Chrome drops `decimal` and normalizes the spacing when it serializes a counter; only whether the declaration was accepted is compared.
                bool counterRow = property.StartsWith("::before|", StringComparison.Ordinal);
                bool same = counterRow ? (actual == "\"early\"") == (expected == "\"early\"") : actual == expected;
                if (!same && bad++ < 40)
                {
                    failures.Append(g.Key).Append(" | ").Append(property).Append(": Chrome ").Append(expected).Append(", ours ").Append(actual).Append('\n');
                }
            }
        }

        Assert.True(bad == 0, bad + " rows differ\n" + failures);
    }
}
