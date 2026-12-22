using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>color-mix()</c> and relative colors that use <c>currentcolor</c> compute to the function (CSS Color 5 sections 10.1 and 10.2) and are
/// resolved per element with <see cref="CssColor.Resolve"/>.
/// </summary>
public class DeferredColorTests
{
    private static Document Parse(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static CssColor Color(string text)
    {
        Assert.True(CssColor.TryParse(text, out CssColor c), text);
        return c;
    }

    [Theory]
    [InlineData("color-mix(in srgb, currentColor, red)", "color-mix(in srgb, currentcolor, rgb(255, 0, 0))")]
    [InlineData("color-mix(in srgb, currentcolor 1e-10%, red 0%)", "color-mix(in srgb, currentcolor 1e-10%, rgb(255, 0, 0) 0%)")]
    [InlineData("color-mix(in oklab, currentcolor 25%, red)", "color-mix(currentcolor 25%, rgb(255, 0, 0) 75%)")]
    [InlineData("color-mix(currentcolor, transparent)", "color-mix(currentcolor, rgba(0, 0, 0, 0))")]
    [InlineData("color-mix(in hsl longer hue, currentcolor 70%, Canvas 70%)", "color-mix(in hsl longer hue, currentcolor, rgb(255, 255, 255))")]
    [InlineData("color-mix(in srgb, color-mix(in xyz, currentcolor, red), blue)", "color-mix(in srgb, color-mix(in xyz-d65, currentcolor, rgb(255, 0, 0)), rgb(0, 0, 255))")]
    [InlineData("rgba(from currentColor R g 10% / 0.5)", "rgb(from currentcolor r g 10% / 0.5)")]
    [InlineData("hsl(from currentcolor calc(h) s l)", "hsl(from currentcolor calc(h) s l)")]
    [InlineData("color(from currentcolor xyz x y z / alpha)", "color(from currentcolor xyz-d65 x y z / alpha)")]
    [InlineData("oklch(from color-mix(in srgb, currentcolor, red) l c 90deg)", "oklch(from color-mix(in srgb, currentcolor, rgb(255, 0, 0)) l c 90deg)")]
    [InlineData("light-dark(rgb(from currentcolor r g b), red)", "rgb(from currentcolor r g b)")]
    public void A_function_of_currentcolor_stays_a_function_and_reads_back(string input, string computed)
    {
        CssColor c = Color(input);
        Assert.Equal(ColorKind.CurrentColorFunction, c.Kind);
        Assert.True(c.DependsOnCurrentColor);
        Assert.False(c.IsCurrentColor);
        Assert.Equal(computed, c.ToCss());
        Assert.Equal(c, Color(computed));
        Assert.Equal(computed, Color(computed).ToCss());

        // Resolving equals parsing with the current color supplied.
        CssColor current = Color("rebeccapurple");
        Assert.True(CssColor.TryParse(input, out CssColor direct, new ColorParseOptions { CurrentColor = current }));
        Assert.False(direct.DependsOnCurrentColor);
        Assert.Equal(direct, c.Resolve(current));
    }

    [Fact]
    public void A_function_without_currentcolor_and_an_unresolvable_current_color()
    {
        Assert.False(Color("color-mix(in srgb, red, blue)").DependsOnCurrentColor);
        Assert.True(Color("currentcolor").DependsOnCurrentColor);
        CssColor mix = Color("color-mix(in srgb, currentcolor, red)");
        Assert.Equal(mix, mix.Resolve(CssColor.CurrentColor));
        Assert.NotEqual(mix, Color("color-mix(in srgb, currentcolor, blue)"));
    }

    [Fact]
    public void An_inherited_mix_resolves_against_each_elements_color()
    {
        Document doc = Parse("<style>#p{color:blue;background-color:color-mix(in srgb, currentcolor, red);border:1px solid;border-color:rgb(from currentcolor r g b);"
            + "accent-color:color-mix(in srgb, currentcolor, red);caret-color:color-mix(in srgb, currentcolor, red)}"
            + "#c{color:lime;background-color:inherit;border-top-color:inherit;accent-color:inherit;caret-color:inherit}</style><div id=p><div id=c></div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, StyleContext.Default);
        ComputedStyle p = styles.GetStyle(doc.GetElementById("p"));
        ComputedStyle c = styles.GetStyle(doc.GetElementById("c"));

        foreach (string property in new[] { "background-color", "accent-color", "caret-color" })
        {
            Assert.Equal("color(srgb 0.5 0 0.5)", p.GetComputedValue(property));
            Assert.Equal("color(srgb 0.5 0.5 0)", c.GetComputedValue(property));

            // The value a renderer reads: the same function on both, resolved with each element's color.
            Assert.True(CssColor.TryParse(c.GetValue(property)!.Tokens, out CssColor deferred));
            Assert.True(deferred.DependsOnCurrentColor);
            Assert.Equal("color(srgb 0.5 0 0.5)", deferred.Resolve(p.Color).ToCss());
            Assert.Equal("color(srgb 0.5 0.5 0)", deferred.Resolve(c.Color).ToCss());
        }

        Assert.Equal("color(srgb 0.5 0 0.5)", p.BackgroundColor.ToCss());
        Assert.Equal("color(srgb 0.5 0.5 0)", c.BackgroundColor.ToCss());
        Assert.Equal("color(srgb 0 0 1)", p.GetComputedValue("border-top-color"));
        Assert.Equal("color(srgb 0 1 0)", c.GetComputedValue("border-top-color"));
    }

    [Fact]
    public void The_color_property_mixes_the_inherited_color_once()
    {
        Document doc = Parse("<style>body{color:lime}#p{color:color-mix(in srgb, currentcolor, white)}#c{color:inherit}#r{color:rgb(from currentcolor 0 g b)}</style>"
            + "<div id=p><div id=c><div id=d><div id=r></div></div></div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, StyleContext.Default);
        foreach (string id in new[] { "p", "c", "d" })
        {
            Assert.Equal("color(srgb 0.5 1 0.5)", styles.GetStyle(doc.GetElementById(id)).GetComputedValue("color"));
        }

        Assert.Equal("color(srgb 0 1 0.5)", styles.GetStyle(doc.GetElementById("r")).GetComputedValue("color"));
    }

    [Fact]
    public void A_registered_color_keeps_the_function()
    {
        Document doc = Parse("<style>@property --x{syntax:'<color>';inherits:true;initial-value:black}#p{color:blue;--x:color-mix(in srgb, currentcolor, red)}"
            + "#c{color:lime;background-color:var(--x)}</style><div id=p><div id=c></div></div>");
        ComputedStyle c = DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("c"));
        Assert.Equal("color-mix(in srgb, currentcolor, rgb(255, 0, 0))", c.GetPropertyValue("--x"));
        Assert.Equal("color(srgb 0.5 0.5 0)", c.GetComputedValue("background-color"));
    }
}
