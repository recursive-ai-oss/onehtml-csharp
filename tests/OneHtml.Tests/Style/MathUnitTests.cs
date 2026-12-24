using System.Globalization;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// CSS Values 4: a relative length is made absolute at computed-value time, also when a math function's terms all share its unit and simplify to one term.
/// The element has a 20px font and a 30px line height, the root 16px, and the viewport is 1280 by 720.
/// </summary>
public class MathUnitTests
{
    private static ComputedStyle Style(string declarations)
    {
        Document doc = Document.Parse("<!doctype html><style>#t{font-size:20px;line-height:30px;" + declarations + "}</style><div id=t></div>");
        return DocumentStyles.Create(doc).GetStyle(doc.GetElementById("t"));
    }

    [Theory]
    [InlineData("calc(.75rem + .25rem)", "16px")]
    [InlineData("calc(.75rem)", "12px")]
    [InlineData("calc(1rem * 2)", "32px")]
    [InlineData("calc(1em + .25em)", "25px")]
    [InlineData("max(.75rem, .25rem)", "12px")]
    [InlineData("min(1lh, 2lh)", "30px")]
    [InlineData("clamp(.5rem, 1rem, 2rem)", "16px")]
    [InlineData("round(1.3em, 1em)", "20px")]
    [InlineData("mod(5em, 3em)", "40px")]
    [InlineData("rem(5ex, 3ex)", "20px")]
    [InlineData("abs(-1ch)", "10px")]
    [InlineData("hypot(3em, 4em)", "100px")]
    [InlineData("calc(max(1em, 2em) + min(1em, 2em))", "60px")]
    [InlineData("calc(1em - 2em)", "0px")]
    public void A_function_in_one_relative_unit_computes_to_pixels(string value, string expected) =>
        Assert.Equal(expected, Style("padding-top:" + value).GetComputedValue("padding-top"));

    [Theory]
    [InlineData("em", 20)]
    [InlineData("rem", 16)]
    [InlineData("ex", 10)]
    [InlineData("ch", 10)]
    [InlineData("ic", 20)]
    [InlineData("lh", 30)]
    [InlineData("vw", 12.8)]
    [InlineData("vh", 7.2)]
    [InlineData("vi", 12.8)]
    [InlineData("vb", 7.2)]
    [InlineData("vmin", 7.2)]
    [InlineData("vmax", 12.8)]
    [InlineData("svw", 12.8)]
    [InlineData("lvh", 7.2)]
    [InlineData("dvmax", 12.8)]
    [InlineData("cqw", 12.8)]
    [InlineData("cqh", 7.2)]
    [InlineData("cqi", 12.8)]
    [InlineData("cqb", 7.2)]
    [InlineData("cqmin", 7.2)]
    [InlineData("cqmax", 12.8)]
    public void Every_relative_unit_is_made_absolute(string unit, double pixels) =>
        Assert.Equal((2 * pixels).ToString(CultureInfo.InvariantCulture) + "px", Style("width:calc(1" + unit + " + 1" + unit + ")").GetComputedValue("width"));

    [Theory]
    [InlineData("cap")]
    [InlineData("rex")]
    [InlineData("rcap")]
    [InlineData("rch")]
    [InlineData("ric")]
    [InlineData("rlh")]
    public void A_function_of_a_unit_equals_the_lone_length(string unit)
    {
        // padding-top resolves a lone length through the typed path, which was never affected.
        string lone = Style("padding-top:2" + unit).GetComputedValue("padding-top");
        Assert.Equal(lone, Style("padding-top:calc(1" + unit + " + 1" + unit + ")").GetComputedValue("padding-top"));
    }

    [Theory]
    [InlineData("margin-top:calc(1em - 2em)", "margin-top", "-20px")]
    [InlineData("display:none;width:calc(.75rem + .25rem)", "width", "16px")]
    [InlineData("margin:calc(1em + 1em) calc(2rem)", "margin", "40px 32px")]
    [InlineData("column-gap:calc(.75rem + .25rem)", "column-gap", "16px")]
    [InlineData("border-top-left-radius:calc(.75rem + .25rem)", "border-top-left-radius", "16px")]
    [InlineData("letter-spacing:calc(.75rem + .25rem)", "letter-spacing", "16px")]
    [InlineData("text-indent:calc(.75rem + .25rem)", "text-indent", "16px")]
    [InlineData("flex:1 1 calc(1em + 1em)", "flex-basis", "40px")]
    [InlineData("--x:.25rem;padding-top:calc(var(--x) + var(--x))", "padding-top", "8px")]
    [InlineData("--x:calc(.75rem + .25rem);padding-top:var(--x)", "padding-top", "16px")]
    public void Properties_that_take_a_length_get_pixels(string declarations, string property, string expected) =>
        Assert.Equal(expected, Style(declarations).GetComputedValue(property));
}
