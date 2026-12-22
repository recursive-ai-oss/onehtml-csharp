using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>contrast-color()</c> (CSS Color 5 section 8) and the <c>display-p3-linear</c> color space (CSS Color 4 section 10).</summary>
public class ContrastColorTests
{
    private const string Black = "rgb(0, 0, 0)";
    private const string White = "rgb(255, 255, 255)";

    private static CssColor Color(string text)
    {
        Assert.True(CssColor.TryParse(text, out CssColor c), text);
        return c;
    }

    [Theory]
    [InlineData("white", Black)]
    [InlineData("black", White)]
    [InlineData("pink", Black)]
    [InlineData("darkblue", White)]
    [InlineData("transparent", White)]
    [InlineData("rgba(255, 255, 255, 0.2)", Black)]
    [InlineData("color(srgb 10 10 10)", Black)]
    [InlineData("color(srgb -10 -10 -10)", White)]
    [InlineData("contrast-color(pink)", White)]
    [InlineData("color-mix(in srgb, white, black)", Black)]
    public void Contrast_color_is_black_or_white(string argument, string expected) =>
        Assert.Equal(expected, Color("contrast-color(" + argument + ")").ToCss());

    [Theory]
    [InlineData("contrast-color()")]
    [InlineData("contrast-color(1)")]
    [InlineData("contrast-color(white black)")]
    [InlineData("contrast-color(white, black)")]
    [InlineData("contrast-color(white max)")]
    public void Contrast_color_takes_one_color(string value) => Assert.False(CssColor.TryParse(value, out _));

    [Fact]
    public void Declarations_are_checked_like_other_colors()
    {
        static bool Supported(string value) => DeclarationSupport.IsSupported("color", CssTree.ParseComponentValueList(value).Values);
        Assert.True(Supported("contrast-color(currentcolor)"));
        Assert.True(Supported("color-mix(red, contrast-color(blue))"));
        Assert.False(Supported("contrast-color()"));
        Assert.False(Supported("contrast-color(white black)"));
    }

    [Fact]
    public void Contrast_color_of_currentcolor_stays_a_function_and_resolves_per_element()
    {
        CssColor c = Color("contrast-color(color-mix(in srgb, currentColor, black 10%))");
        Assert.True(c.DependsOnCurrentColor);
        Assert.Equal("contrast-color(color-mix(in srgb, currentcolor 90%, rgb(0, 0, 0) 10%))", c.ToCss());
        Assert.Equal(c, Color(c.ToCss()));

        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>#p{color:white;background-color:contrast-color(currentcolor)}"
            + "#c{color:black;background-color:inherit}</style><div id=p><div id=c></div></div>"));
        DocumentStyles styles = DocumentStyles.Create(doc, StyleContext.Default);
        Assert.Equal(Black, styles.GetStyle(doc.GetElementById("p")).GetComputedValue("background-color"));
        Assert.Equal(White, styles.GetStyle(doc.GetElementById("c")).GetComputedValue("background-color"));
    }

    [Fact]
    public void Display_p3_linear_is_display_p3_without_the_transfer_function()
    {
        CssColor linear = Color("color(display-p3-linear 0.214041 0 1)");
        Assert.Equal(ColorSpace.DisplayP3Linear, linear.Space);
        Assert.Equal("color(display-p3 0.5 0 1)", linear.ConvertTo(ColorSpace.DisplayP3).ToCss());
        Assert.Equal("color(display-p3-linear 0.214041 0 1)", Color("color(display-p3 0.5 0 1)").ConvertTo(ColorSpace.DisplayP3Linear).ToCss());
        Assert.Equal("color(display-p3-linear 0.5 0 0.5)", Color("color-mix(in display-p3-linear, color(display-p3-linear 1 0 0), color(display-p3-linear 0 0 1))").ToCss());
        Assert.Equal("color(display-p3-linear 1 0.5 0)", Color("color(from color(display-p3-linear 1 0.5 0) display-p3-linear r g b)").ToCss());
        Assert.Equal("color-mix(in display-p3-linear, currentcolor, rgb(0, 0, 255))", Color("color-mix(in display-p3-linear, currentcolor, blue)").ToCss());
    }
}
