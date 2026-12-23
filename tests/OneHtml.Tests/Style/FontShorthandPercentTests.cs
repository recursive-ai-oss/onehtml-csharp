using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A percentage in the <c>font</c> shorthand is the size; the stretch is a keyword there (CSS Fonts 4 section 2.7).</summary>
public class FontShorthandPercentTests
{
    [Theory]
    [InlineData("100%/1.5 serif", "normal", "normal", "normal", "100%", "1.5", "serif")]
    [InlineData("100% serif", "normal", "normal", "normal", "100%", "normal", "serif")]
    [InlineData("italic bold 87.5%/1.4 \"A\", serif", "italic", "bold", "normal", "87.5%", "1.4", "\"A\", serif")]
    [InlineData("condensed 100% serif", "normal", "normal", "condensed", "100%", "normal", "serif")]
    [InlineData("700 62.5%/normal x", "normal", "700", "normal", "62.5%", "normal", "x")]
    public void A_percentage_size_gives_the_longhands_written_or_through_var(string font, string style, string weight, string stretch, string size, string lineHeight, string family)
    {
        foreach (string css in new[] { "p{font:" + font + "}", "p{--f:" + font + ";font:var(--f)}" })
        {
            ComputedStyle p = Style(css);
            Assert.Equal(
                (style, weight, stretch, size, lineHeight, family),
                (Or(p, "font-style", "normal"), Or(p, "font-weight", "normal"), Or(p, "font-stretch", "normal"), p.GetPropertyValue("font-size"), Or(p, "line-height", "normal"), p.GetPropertyValue("font-family")));
        }
    }

    [Theory]
    [InlineData("p{font:50% 16px serif}")]
    [InlineData("p{--f:50% 16px serif;font:var(--f)}")]
    public void A_percentage_before_the_size_is_invalid(string css)
    {
        ComputedStyle p = Style("div{font-size:20px}" + css);
        Assert.Equal("20px", p.GetComputedValue("font-size"));
        Assert.Equal(Style(string.Empty).GetPropertyValue("font-family"), p.GetPropertyValue("font-family"));
    }

    [Fact]
    public void A_stretch_percentage_is_still_a_longhand_and_the_shorthand_reads_back()
    {
        ComputedStyle longhand = Style("p{font:100% serif;font-stretch:75%}");
        Assert.Equal("75%", longhand.GetComputedValue("font-stretch"));
        Assert.Equal("condensed 16px serif", longhand.GetComputedValue("font"));
        Assert.Equal("24px / 36px serif", Style("p{font:150%/1.5 serif}").GetComputedValue("font"));
    }

    private static string Or(ComputedStyle style, string property, string initial) =>
        style.GetPropertyValue(property) is { Length: > 0 } value ? value : initial;

    private static ComputedStyle Style(string css)
    {
        DocumentStyles s = CascadeTests.Styles("<style>" + css + "</style><div><p id=p>t</p></div>");
        return s.GetStyle(s.Document.GetElementById("p"));
    }
}
