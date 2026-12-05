using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Images are matched against their CSS Images 4 grammars, and a few math functions in the typed font properties are accepted.</summary>
public class ImageGrammarTests
{
    private static bool Supported(string property, string value) => DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values);

    [Theory]
    [InlineData("linear-gradient(red, blue)")]
    [InlineData("linear-gradient(red)")]
    [InlineData("linear-gradient(to left bottom, red 10%, 20%, blue 30% 40%)")]
    [InlineData("linear-gradient(45deg in oklch longer hue, red, blue)")]
    [InlineData("linear-gradient(in srgb, red, blue)")]
    [InlineData("repeating-linear-gradient(0, red, blue 10px)")]
    [InlineData("radial-gradient(circle 10px at left 10px top 20px, red, blue)")]
    [InlineData("radial-gradient(ellipse 10% 20px, red, blue)")]
    [InlineData("radial-gradient(10px, red, blue)")]
    [InlineData("radial-gradient(closest-side at center, red, blue)")]
    [InlineData("radial-gradient(farthest-side closest-corner in lab, red, blue)")]
    [InlineData("conic-gradient(from 10deg at 25% 30% in hsl, red 0deg, 50%, blue calc(0deg + 100%))")]
    [InlineData("repeating-conic-gradient(red 10deg 20deg, blue 30%)")]
    [InlineData("image(red)")]
    [InlineData("image(rgb(from red r g b))")]
    [InlineData("cross-fade(image(green) 50%, red)")]
    [InlineData("cross-fade(url(a.png), 10% url(b.png))")]
    [InlineData("image-set(url(a.png) 1x, \"b.png\" 2x type(\"image/png\"))")]
    [InlineData("image-set(linear-gradient(red, blue) 1x)")]
    [InlineData("light-dark(url(a.png), linear-gradient(red))")]
    [InlineData("-webkit-linear-gradient(left, red, blue)")]
    [InlineData("-webkit-image-set(url(a.png) 1x)")]
    [InlineData("linear-gradient(var(--a), blue)")]
    [InlineData("url(a.png), none, linear-gradient(red, blue)")]
    public void Valid_images(string value) => Assert.True(Supported("background-image", value), value);

    [Theory]
    [InlineData("linear-gradient()")]
    [InlineData("linear-gradient(, red, blue)")]
    [InlineData("linear-gradient(red blue)")]
    [InlineData("linear-gradient(red, blue, in srgb)")]
    [InlineData("linear-gradient(in, red, blue)")]
    [InlineData("linear-gradient(srgb srgb, red, blue)")]
    [InlineData("linear-gradient(in srgb shorter hue, red, blue)")]
    [InlineData("linear-gradient(in hsl hue, red, blue)")]
    [InlineData("linear-gradient(to top top, red, blue)")]
    [InlineData("linear-gradient(red 10% 20% 30%, blue)")]
    [InlineData("linear-gradient(red calc(50% + 30deg), blue)")]
    [InlineData("radial-gradient(circle -10px, red, blue)")]
    [InlineData("radial-gradient(circle 10px 20px, red, blue)")]
    [InlineData("radial-gradient(ellipse 10px, red, blue)")]
    [InlineData("radial-gradient(20px -30px, red, blue)")]
    [InlineData("radial-gradient(at bottom 6% center, red, blue)")]
    [InlineData("conic-gradient(from calc(50% + 30deg), red, blue)")]
    [InlineData("conic-gradient(red calc(50% + 0), blue)")]
    [InlineData("conic-gradient(in from 90deg, red, blue)")]
    [InlineData("image()")]
    [InlineData("image(none)")]
    [InlineData("image(red, blue)")]
    [InlineData("image(url(a.png))")]
    [InlineData("cross-fade(red, 150% blue)")]
    [InlineData("cross-fade(1px red, green)")]
    [InlineData("cross-fade(auto blue, 50% red)")]
    [InlineData("image-set(light-dark(\"a.png\", \"b.png\") 1x)")]
    [InlineData("light-dark(red, blue)")]
    [InlineData("light-dark(url(a.png))")]
    public void Invalid_images(string value) => Assert.False(Supported("background-image", value), value);

    [Theory]
    [InlineData("cursor", "light-dark(url(a.png), url(b.png)) 5 6, grab", true)]
    [InlineData("cursor", "light-dark(image-set(\"a.png\" 1x), url(b.png)), pointer", true)]
    [InlineData("cursor", "light-dark(linear-gradient(red), none), pointer", false)]
    [InlineData("cursor", "light-dark(url(a.png), linear-gradient(red)), pointer", false)]
    [InlineData("font-palette", "palette-mix(in oklab, dark 150%, light 40%)", false)]
    [InlineData("font-palette", "palette-mix(in oklab, dark 60%, light 40%)", true)]
    [InlineData("offset-path", "path(\"M 0 0 H 100\")", true)]
    [InlineData("offset-path", "path(nonzero, \"M 0 0 H 100\")", false)]
    [InlineData("clip-path", "path(nonzero, \"M 0 0 H 100\")", true)]
    [InlineData("outline", "invert solid", false)]
    [InlineData("outline", "2px solid red", true)]
    [InlineData("font-weight", "calc(100 + (sign(20cqw - 10px) * 5))", true)]
    [InlineData("font-style", "oblique calc(100deg)", true)]
    [InlineData("font-style", "oblique calc(30deg + (sign(2cqw - 10px) * 5deg))", true)]
    [InlineData("font-style", "oblique 100deg", false)]
    public void Other_properties(string property, string value, bool valid) => Assert.Equal(valid, Supported(property, value));

    [Fact]
    public void Font_style_math_is_clamped_and_weight_resolves()
    {
        Assert.True(TypedProperties.TryParseFontStyle(CssTree.ParseComponentValueList("oblique calc(100deg)").Values, out FontStyleValue s));
        Assert.Equal(90, s.ObliqueAngleDegrees);
        Assert.True(TypedProperties.TryParseFontWeight(CssTree.ParseComponentValueList("calc(100 + (sign(20cqw - 10px) * 5))").Values, out FontWeightValue? w));
        Assert.Equal(95, w!.Number);
    }
}
