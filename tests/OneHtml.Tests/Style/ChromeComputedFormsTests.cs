using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Computed values against Chrome for Testing 156.0.8078.47: every row of <c>testdata/chrome/computed-forms-156.tsv</c> is a declaration list written on
/// a <c>div</c>, a property, and what <c>getComputedStyle</c> returned for it. The rows cover the box shorthands (<c>margin</c>, <c>padding</c>, <c>inset</c>
/// and their logical and scroll forms), <c>outline</c>, <c>animation</c>, <c>transition</c>, <c>gap</c>, <c>flex</c>, <c>font</c>, <c>background</c> and the other
/// shorthands <c>ComputedStyle.GetComputedValue</c> writes from longhands, and the six-significant-digit form of lengths, numbers, times and color components.
/// </summary>
public class ChromeComputedFormsTests
{
    private static readonly (string Declarations, string Property, string Expected)[] Rows = [.. File
        .ReadLines(Path.Combine(TestPaths.TestData, "chrome", "computed-forms-156.tsv"))
        .Where(l => l.Length > 0 && l[0] != '#')
        .Select(l => l.Split('\t'))
        .Select(p => (p[0], p[1], p[2]))];

    [Fact]
    public void Computed_values_equal_Chrome_156()
    {
        var failures = new StringBuilder();
        int bad = 0;
        foreach (IGrouping<string, (string Declarations, string Property, string Expected)> group in Rows.GroupBy(r => r.Declarations))
        {
            DocumentStyles styles = CascadeTests.Styles("<!doctype html><div id=t style=\"" + group.Key.Replace("\"", "&quot;", System.StringComparison.Ordinal) + "\"></div>");
            ComputedStyle style = styles.GetStyle(styles.Document.GetElementById("t"));
            foreach ((_, string property, string expected) in group)
            {
                string actual = style.GetComputedValue(property);
                if (actual != expected && bad++ < 40)
                {
                    failures.Append(group.Key).Append(" | ").Append(property).Append(": Chrome ").Append(expected).Append(", ours ").Append(actual).Append('\n');
                }
            }
        }

        Assert.True(bad == 0, bad + " rows differ\n" + failures);
    }

    [Theory]
    [InlineData("margin", 20)]
    [InlineData("padding", 15)]
    [InlineData("inset", 20)]
    [InlineData("outline", 20)]
    [InlineData("animation", 35)]
    [InlineData("transition", 20)]
    [InlineData("gap", 5)]
    [InlineData("flex", 10)]
    [InlineData("font", 10)]
    [InlineData("background", 5)]
    [InlineData("column-rule", 5)]
    [InlineData("list-style", 5)]
    [InlineData("text-decoration", 5)]
    public void The_recording_covers_each_shorthand(string property, int atLeast) =>
        Assert.True(Rows.Count(r => r.Property == property) >= atLeast, property);

    [Theory]
    [InlineData("letter-spacing:1.23456789px", "letter-spacing", "1.23457px")]
    [InlineData("letter-spacing:1234567.891px", "letter-spacing", "1.23457e+06px")]
    [InlineData("letter-spacing:0.0000012345px", "letter-spacing", "1.2345e-06px")]
    [InlineData("letter-spacing:1pt", "letter-spacing", "1.33333px")]
    [InlineData("letter-spacing:12345.67px", "letter-spacing", "12345.7px")]
    [InlineData("opacity:calc(2/3)", "opacity", "0.666667")]
    [InlineData("transition-duration:1234.5678ms", "transition-duration", "1.23457s")]
    [InlineData("color:rgb(1 2 3 / .999)", "color", "rgba(1, 2, 3, 1)")]
    [InlineData("color:color(display-p3 0.123456789 .5 .5)", "color", "color(display-p3 0.123457 0.5 0.5)")]
    [InlineData("color:oklch(0.123456789 0.123456789 270.123456789)", "color", "oklch(0.123457 0.123457 270.123)")]
    [InlineData("color:lab(50% 20 -30)", "color", "lab(50 20 -30)")]
    [InlineData("border-top-color:#12345678", "border-top-color", "rgba(18, 52, 86, 0.47)")]
    [InlineData("opacity:-0", "opacity", "0")]
    public void Numbers_carry_six_significant_digits(string declarations, string property, string chrome)
    {
        DocumentStyles styles = CascadeTests.Styles("<!doctype html><div id=t style=\"" + declarations + "\"></div>");
        Assert.Equal(chrome, styles.GetStyle(styles.Document.GetElementById("t")).GetComputedValue(property));
    }
}
