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
        Document doc = Document.Parse(
            "<!doctype html><style>@property --l{syntax:'<length-percentage>';inherits:false;initial-value:0px}"
            + "#t{font-size:20px;line-height:30px;" + declarations + "}</style><div id=t></div>");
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

    [Theory]
    [InlineData("padding-top:calc(50% + .75em + .25em)", "padding-top", "calc(50% + 20px)")]
    [InlineData("padding-top:max(1em, 10%)", "padding-top", "max(20px, 10%)")]
    [InlineData("transform:translate(calc(1em + 1em), calc(1rem))", "transform", "translate(40px, 16px)")]
    [InlineData("translate:calc(1em + 1em) calc(1rem)", "translate", "40px 16px")]
    [InlineData("grid-template-columns:calc(1em + 1em) minmax(calc(1em), 1fr)", "grid-template-columns", "40px minmax(20px, 1fr)")]
    [InlineData("background-image:linear-gradient(red calc(1em + 1em), blue)", "background-image", "linear-gradient(rgb(255, 0, 0) 40px, rgb(0, 0, 255))")]
    [InlineData("background-position:calc(1% + .5em + .5em) 0", "background-position", "calc(1% + 20px) 0px")]
    [InlineData("position:absolute;top:calc(1em + 1em + 1%)", "top", "calc(1% + 40px)")]
    [InlineData("position:absolute;inset-inline-start:calc(1em + 1%)", "left", "calc(1% + 20px)")]
    [InlineData("column-width:calc(1em + 1%)", "column-width", "calc(1% + 20px)")]
    [InlineData("fit-tolerance:calc(1em + 1%)", "fit-tolerance", "calc(1% + 20px)")]
    [InlineData("clip-path:inset(calc(1em + 1em) calc(1rem))", "clip-path", "inset(40px 16px)")]
    [InlineData("clip:rect(calc(1em + 1em), calc(1rem), auto, 0)", "clip", "rect(40px, 16px, auto, 0px)")]
    [InlineData("filter:blur(calc(1em + 1em))", "filter", "blur(40px)")]
    [InlineData("border-radius:calc(1em + 1em) / calc(1rem)", "border-top-left-radius", "40px 16px")]
    [InlineData("z-index:calc(sign(1em))", "z-index", "1")]
    [InlineData("flex-grow:calc(1em / 1px)", "flex-grow", "20")]
    [InlineData("corner-top-left-shape:superellipse(calc(1em / 1px))", "corner-top-left-shape", "superellipse(20)")]
    [InlineData("--x:calc(.75rem + .25rem)", "--x", "calc(.75rem + .25rem)")]
    [InlineData("--l:calc(1em + 1em)", "--l", "40px")]
    [InlineData("--l:calc(50% + 1em)", "--l", "calc(50% + 20px)")]
    public void Math_functions_inside_other_values_and_beside_percentages_are_made_absolute(string declarations, string property, string expected) =>
        Assert.Equal(expected, Style(declarations).GetComputedValue(property));

    [Fact]
    public void An_inherited_registered_value_keeps_the_length_of_the_element_that_declared_it()
    {
        Document doc = Document.Parse(
            "<!doctype html><style>@property --l{syntax:'<length-percentage>';inherits:true;initial-value:0px}"
            + "#p{font-size:20px;--l:calc(50% + 1em)}#c{font-size:10px;width:var(--l)}</style><div id=p><div id=c></div></div>");

        ComputedStyle child = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("c"));

        Assert.Equal("calc(50% + 20px)", child.GetComputedValue("width"));
    }

    [Fact]
    public void A_specified_value_keeps_its_unit() =>
        Assert.Equal("calc(1rem)", SpecifiedValueText.Serialize(CssTree.ParseComponentValueList("calc(.75rem + .25rem)").Values));
}
