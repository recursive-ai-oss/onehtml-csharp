using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Computed values that Chrome for Testing 156.0.8078.47 writes differently from the cascaded text: math functions inside other values, the legacy
/// <c>clip</c> rectangle, and <c>position</c> on SVG elements other than the outermost <c>svg</c>.
/// </summary>
public class ComputedValueFormsTests
{
    private static string Computed(string html, string id, string property)
    {
        DocumentStyles s = CascadeTests.Styles(html);
        return s.GetStyle(s.Document.GetElementById(id)).GetComputedValue(property);
    }

    [Fact]
    public void A_calc_inside_a_function_is_simplified_in_place()
    {
        const string v = "inset(0px calc(100% - (40px / 2 + (100% - 40px) * (0.2 + (0.6 - 0.2) / 2))) 0px 0px)";
        Assert.Equal("inset(0px calc(60% - 4px) 0px 0px)", Computed("<div id=a style='clip-path:" + v + "'>x</div>", "a", "clip-path"));
    }

    [Fact]
    public void A_calc_that_resolves_through_var_is_simplified_too()
    {
        const string html = "<div id=a style='--w:40px;--s:0.2;clip-path:inset(0px calc(100% - (var(--w) / 2 + (100% - var(--w)) * var(--s))) 0px 0px)'>x</div>";
        Assert.Equal("inset(0px calc(80% - 12px) 0px 0px)", Computed(html, "a", "clip-path"));
    }

    [Fact]
    public void A_min_of_two_percentages_in_a_gradient_stop_is_resolved()
    {
        string v = Computed("<div id=a style='background-image:linear-gradient(to right, red 0%, blue min(40%, 0%))'>x</div>", "a", "background-image");
        Assert.DoesNotContain("min(", v);
        Assert.Contains("rgb(0, 0, 255) 0%", v);
    }

    [Theory]
    [InlineData("rect(0,0,0,0)", "rect(0px, 0px, 0px, 0px)")]
    [InlineData("rect(0 0 0 0)", "rect(0px, 0px, 0px, 0px)")]
    [InlineData("rect(1px, auto, 2px, 0)", "rect(1px, auto, 2px, 0px)")]
    [InlineData("auto", "auto")]
    public void The_legacy_clip_rectangle_computes_unitless_zero_to_pixels(string specified, string expected)
    {
        Assert.Equal(expected, Computed("<div id=a style='position:absolute;clip:" + specified + "'>x</div>", "a", "clip"));
    }

    [Fact]
    public void Only_the_outermost_svg_element_keeps_a_position()
    {
        const string html = "<svg id=root style='position:absolute'><circle id=c style='position:absolute' r=2></circle><g id=g style='position:relative'></g>"
            + "<foreignObject id=fo style='position:absolute'></foreignObject><svg id=inner style='position:absolute'></svg></svg><div id=d style='position:relative'></div>";
        Assert.Equal("absolute", Computed(html, "root", "position"));
        Assert.Equal("static", Computed(html, "c", "position"));
        Assert.Equal("static", Computed(html, "g", "position"));
        Assert.Equal("static", Computed(html, "fo", "position"));
        Assert.Equal("static", Computed(html, "inner", "position"));
        Assert.Equal("relative", Computed(html, "d", "position"));
    }
}
