using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// text-box, grid-template, grid, mask, offset and the clip keywords of background expand to their longhands, read back as the shorthand,
/// and take CSS-wide keywords and <c>var()</c>.
/// </summary>
public class CompoundShorthandTests
{
    private static string Longhand(string shorthand, string value, string longhand)
    {
        ShorthandExpansion e = Shorthands.Expand(shorthand, CssTree.ParseComponentValueList(value).Values);
        Assert.Equal(ShorthandStatus.Expanded, e.Status);
        ExpandedLonghand l = e.Longhands.Single(x => x.Name == longhand);
        return l.Keyword != CssWideKeyword.None ? CssWideKeywords.ToCss(l.Keyword) : l.Value.Raw.ToString().Trim();
    }

    private static bool Invalid(string shorthand, string value) =>
        Shorthands.Expand(shorthand, CssTree.ParseComponentValueList(value).Values).Status == ShorthandStatus.Invalid;

    private static ComputedStyle Style(string css)
    {
        DocumentStyles s = CascadeTests.Styles("<style>#t{" + css + "}</style><div id=t></div>");
        return s.GetStyle(s.Document.GetElementById("t"));
    }

    [Theory]
    [InlineData("normal", "none", "auto")]
    [InlineData("none", "none", "auto")]
    [InlineData("trim-start", "trim-start", "auto")]
    [InlineData("ex text", "trim-both", "ex")]
    [InlineData("cap", "trim-both", "cap")]
    [InlineData("alphabetic trim-end", "trim-end", "alphabetic")]
    [InlineData("text text", "trim-both", "text")]
    [InlineData("auto", "trim-both", "auto")]
    [InlineData("trim-both ideographic alphabetic", "trim-both", "ideographic alphabetic")]
    public void Text_box_expands(string value, string trim, string edge)
    {
        Assert.Equal(trim, Longhand("text-box", value, "text-box-trim"));
        Assert.Equal(edge, Longhand("text-box", value, "text-box-edge"));
    }

    [Theory]
    [InlineData("text-box", "alphabetic text")]
    [InlineData("text-box", "normal none")]
    [InlineData("text-box", "trim-start trim-end")]
    [InlineData("text-box", "")]
    [InlineData("grid-template", "\"a b\" \"c\"")]
    [InlineData("grid-template", "\"a b\" \"b a\"")]
    [InlineData("grid-template", "\"a\" [x] [y] [z] \"b\"")]
    [InlineData("grid-template", "\"a\" 1fr 2fr")]
    [InlineData("grid-template", "[a] 1fr [b] [c] 2fr / 1fr")]
    [InlineData("grid-template", "10px")]
    [InlineData("grid-template", "10px / 20px / 30px")]
    [InlineData("grid-template", "\"a\" / repeat(2, 1fr)")]
    [InlineData("grid-template", "\"1a\"")]
    [InlineData("grid", "auto-flow / auto-flow")]
    [InlineData("grid", "auto-flow dense dense 10px / 20px")]
    [InlineData("grid", "10px / dense")]
    [InlineData("grid", "-10px / 20px")]
    [InlineData("mask", "none none")]
    [InlineData("mask", "no-clip border-box")]
    [InlineData("mask", "border-box border-box border-box")]
    [InlineData("mask", "none,")]
    [InlineData("mask", "1px 2px 3px 4px 5px")]
    [InlineData("mask", "/ contain")]
    [InlineData("offset", "10px 20px 30px")]
    [InlineData("offset", "path(nonzero, \"M 0 0 H 1\")")]
    [InlineData("offset", "none auto auto")]
    [InlineData("offset", "left top / ")]
    [InlineData("offset", "none / normal")]
    [InlineData("background", "text border-area text")]
    [InlineData("background", "border-box content-box text")]
    public void Invalid_values_drop_the_declaration(string shorthand, string value) => Assert.True(Invalid(shorthand, value));

    [Theory]
    [InlineData("none", "none", "none", "none")]
    [InlineData("10px / 20%", "10px", "20%", "none")]
    [InlineData("subgrid / subgrid [a] [b]", "subgrid", "subgrid [a] [b]", "none")]
    [InlineData("[a] 1fr [b c] 2fr / [] auto [] 1fr []", "[a] 1fr [b c] 2fr", "auto 1fr", "none")]
    [InlineData("repeat(2, 10px) / repeat(auto-fill, 20px)", "repeat(2, 10px)", "repeat(auto-fill, 20px)", "none")]
    [InlineData("\"a a\" \"b b\"", "auto auto", "none", "\"a a\" \"b b\"")]
    [InlineData("'a .' 10px '. b' / 1fr 2fr", "10px auto", "1fr 2fr", "\"a .\" \". b\"")]
    [InlineData("[x] \"a\" [y] [z] \"b\" 1fr [w]", "[x] auto [y z] 1fr [w]", "none", "\"a\" \"b\"")]
    [InlineData("\"a ... b\"", "auto", "none", "\"a ... b\"")]
    public void Grid_template_expands(string value, string rows, string columns, string areas)
    {
        Assert.Equal(rows, Longhand("grid-template", value, "grid-template-rows"));
        Assert.Equal(columns, Longhand("grid-template", value, "grid-template-columns"));
        Assert.Equal(areas, Longhand("grid-template", value, "grid-template-areas"));
    }

    [Theory]
    [InlineData("none", "none", "none", "auto", "auto", "row")]
    [InlineData("\"a\" 1fr / 2fr", "1fr", "2fr", "auto", "auto", "row")]
    [InlineData("10px / auto-flow dense 20px 30px", "10px", "none", "auto", "20px 30px", "column dense")]
    [InlineData("10px / auto-flow", "10px", "none", "auto", "auto", "column")]
    [InlineData("dense auto-flow minmax(10px, 1fr) / [a] 1fr", "none", "[a] 1fr", "minmax(10px, 1fr)", "auto", "dense")]
    [InlineData("auto-flow / 1fr 1fr", "none", "1fr 1fr", "auto", "auto", "row")]
    public void Grid_expands(string value, string rows, string columns, string autoRows, string autoColumns, string flow)
    {
        Assert.Equal(rows, Longhand("grid", value, "grid-template-rows"));
        Assert.Equal(columns, Longhand("grid", value, "grid-template-columns"));
        Assert.Equal(autoRows, Longhand("grid", value, "grid-auto-rows") is "initial" ? "auto" : Longhand("grid", value, "grid-auto-rows"));
        Assert.Equal(autoColumns, Longhand("grid", value, "grid-auto-columns") is "initial" ? "auto" : Longhand("grid", value, "grid-auto-columns"));
        Assert.Equal(flow, Longhand("grid", value, "grid-auto-flow") is "initial" ? "row" : Longhand("grid", value, "grid-auto-flow"));
    }

    [Theory]
    [InlineData("none", "none", "0% 0%", "auto", "repeat", "border-box", "border-box", "add", "match-source")]
    [InlineData("url(a.png) 1px 2px / contain space round fill-box no-clip subtract luminance", "url(a.png)", "1px 2px", "contain", "space round", "fill-box", "no-clip", "subtract", "luminance")]
    [InlineData("no-clip", "none", "0% 0%", "auto", "repeat", "border-box", "no-clip", "add", "match-source")]
    [InlineData("content-box", "none", "0% 0%", "auto", "repeat", "content-box", "content-box", "add", "match-source")]
    [InlineData("padding-box view-box", "none", "0% 0%", "auto", "repeat", "padding-box", "view-box", "add", "match-source")]
    [InlineData("none, linear-gradient(red, blue) right 10px top 20px repeat-x alpha, intersect", "none, linear-gradient(red, blue), none", "0% 0%, right 10px top 20px, 0% 0%", "auto, auto, auto", "repeat, repeat-x, repeat", "border-box, border-box, border-box", "border-box, border-box, border-box", "add, add, intersect", "match-source, alpha, match-source")]
    public void Mask_expands(string value, string image, string position, string size, string repeat, string origin, string clip, string composite, string mode)
    {
        Assert.Equal(image, Longhand("mask", value, "mask-image"));
        Assert.Equal(position, Longhand("mask", value, "mask-position"));
        Assert.Equal(size, Longhand("mask", value, "mask-size"));
        Assert.Equal(repeat, Longhand("mask", value, "mask-repeat"));
        Assert.Equal(origin, Longhand("mask", value, "mask-origin"));
        Assert.Equal(clip, Longhand("mask", value, "mask-clip"));
        Assert.Equal(composite, Longhand("mask", value, "mask-composite"));
        Assert.Equal(mode, Longhand("mask", value, "mask-mode"));
    }

    [Theory]
    [InlineData("left bottom ray(0rad closest-corner) 10px auto 30deg / right bottom", "left bottom", "ray(0rad closest-corner)", "10px", "auto 30deg", "right bottom")]
    [InlineData("top right / top left", "right top", "none", "0px", "auto", "left top")]
    [InlineData("path(\"M 0 0 H 2\") reverse 50%", "normal", "path(\"M 0 0 H 2\")", "50%", "reverse", "auto")]
    [InlineData("auto", "auto", "none", "0px", "auto", "auto")]
    [InlineData("none", "normal", "none", "0px", "auto", "auto")]
    [InlineData("10px 20px url(a.svg) border-box 30deg 5%", "10px 20px", "url(a.svg) border-box", "5%", "30deg", "auto")]
    [InlineData("border-box inset(10px) / bottom 10px right 20px", "normal", "border-box inset(10px)", "0px", "auto", "right 20px bottom 10px")]
    public void Offset_expands(string value, string position, string path, string distance, string rotate, string anchor)
    {
        Assert.Equal(position, Longhand("offset", value, "offset-position"));
        Assert.Equal(path, Longhand("offset", value, "offset-path"));
        Assert.Equal(distance, Longhand("offset", value, "offset-distance"));
        Assert.Equal(rotate, Longhand("offset", value, "offset-rotate"));
        Assert.Equal(anchor, Longhand("offset", value, "offset-anchor"));
    }

    [Theory]
    [InlineData("border-area", "border-box", "border-area")]
    [InlineData("border-area text", "border-box", "border-area text")]
    [InlineData("text border-area", "border-box", "border-area text")]
    [InlineData("text", "padding-box", "text")]
    [InlineData("content-box text", "content-box", "text")]
    [InlineData("content-box", "content-box", "content-box")]
    [InlineData("padding-box content-box", "padding-box", "content-box")]
    public void Background_boxes_and_clip_keywords(string value, string origin, string clip)
    {
        Assert.Equal(origin, Longhand("background", value, "background-origin") is "initial" ? "padding-box" : Longhand("background", value, "background-origin"));
        Assert.Equal(clip, Longhand("background", value, "background-clip"));
    }

    [Fact]
    public void Background_position_and_size_fill_the_position_longhands_per_layer()
    {
        const string v = "url(a.png) right 10px top 20px / 30px 40px no-repeat, url(b.png) center / cover, red";
        Assert.Equal("right 10px, center, 0%", Longhand("background", v, "background-position-x"));
        Assert.Equal("top 20px, center, 0%", Longhand("background", v, "background-position-y"));
        Assert.Equal("30px 40px, cover, auto", Longhand("background", v, "background-size"));
        Assert.Equal("red", Longhand("background", v, "background-color"));
    }

    [Theory]
    [InlineData("text-box")]
    [InlineData("grid-template")]
    [InlineData("grid")]
    [InlineData("mask")]
    [InlineData("offset")]
    public void Css_wide_keywords_reach_every_longhand_and_var_waits(string shorthand)
    {
        ShorthandExpansion wide = Shorthands.Expand(shorthand, CssTree.ParseComponentValueList("inherit").Values);
        Assert.Equal(ShorthandStatus.Expanded, wide.Status);
        Assert.All(wide.Longhands, l => Assert.Equal(CssWideKeyword.Inherit, l.Keyword));
        ShorthandExpansion pending = Shorthands.Expand(shorthand, CssTree.ParseComponentValueList("var(--x)").Values);
        Assert.Equal(ShorthandStatus.PendingSubstitution, pending.Status);
        Assert.Equal(wide.Longhands.Select(l => l.Name), pending.Longhands.Select(l => l.Name));
    }

    [Fact]
    public void Mask_resets_the_mask_border_longhands()
    {
        ShorthandExpansion e = Shorthands.Expand("mask", CssTree.ParseComponentValueList("none").Values);
        string[] border = ["mask-border-source", "mask-border-slice", "mask-border-width", "mask-border-outset", "mask-border-repeat", "mask-border-mode"];
        foreach (string b in border)
        {
            Assert.Equal(CssWideKeyword.Initial, e.Longhands.Single(x => x.Name == b).Keyword);
        }
    }

    [Fact]
    public void A_declaration_with_var_in_a_grid_shorthand_sets_the_longhands_after_substitution()
    {
        ComputedStyle s = Style("--t: 10px / 1fr 2fr; grid-template: var(--t)");
        Assert.Equal("10px", s.GetPropertyValue("grid-template-rows"));
        Assert.Equal("1fr 2fr", s.GetPropertyValue("grid-template-columns"));
        Assert.Equal("none", s.GetPropertyValue("grid-template-areas"));
    }

    [Theory]
    [InlineData("text-box: trim-both cap", "text-box", "cap")]
    [InlineData("text-box: trim-both auto", "text-box", "trim-both")]
    [InlineData("text-box: none", "text-box", "normal")]
    [InlineData("text-box: trim-end ex", "text-box", "trim-end ex")]
    [InlineData("grid-template: 10px / 20px", "grid-template", "10px / 20px")]
    [InlineData("grid-template: none", "grid-template", "none")]
    [InlineData("grid-template: [a] 'x y' [b] [c] 'z w' 1fr [d] / auto 1fr", "grid-template", "[a] \"x y\" [b c] \"z w\" 1fr [d] / auto 1fr")]
    [InlineData("grid: auto-flow 10px / 20px", "grid", "auto-flow 10px / 20px")]
    [InlineData("grid: 10px / auto-flow dense 20px", "grid", "10px / auto-flow dense 20px")]
    [InlineData("grid: 10px / 20px", "grid", "10px / 20px")]
    [InlineData("grid: none", "grid", "none")]
    [InlineData("offset: top right / bottom", "offset", "right top / center bottom")]
    [InlineData("offset: path(\"M 0 0 L 1 1\") 50% 30deg", "offset", "path(\"M 0 0 L 1 1\") 50% 30deg")]
    [InlineData("offset: none", "offset", "normal")]
    [InlineData("mask: none", "mask", "none")]
    [InlineData("mask: url(a.png) 1px 2px / contain space round fill-box no-clip subtract luminance", "mask", "url(a.png) 1px 2px / contain space round fill-box no-clip subtract luminance")]
    [InlineData("mask: border-box no-clip, none", "mask", "no-clip, none")]
    [InlineData("background: url(a.png) 10px 20px / cover no-repeat fixed content-box red", "background", "url(a.png) 10px 20px / cover no-repeat fixed content-box red")]
    [InlineData("background: none", "background", "none")]
    [InlineData("background: linear-gradient(red, blue), url(b.png) padding-box content-box", "background", "linear-gradient(red, blue), url(b.png) padding-box content-box")]
    public void Shorthands_serialize_from_their_longhands(string css, string property, string expected)
    {
        Assert.Equal(expected, Style(css).GetPropertyValue(property));
    }

    [Fact]
    public void Longhands_that_cannot_form_one_value_serialize_as_empty()
    {
        // Areas with rows that do not pair up with the strings, a grid whose auto-flow and template axes disagree, a mask with a border image.
        Assert.Equal(string.Empty, Style("grid-template-areas: 'a' 'b'; grid-template-rows: 1fr").GetPropertyValue("grid-template"));
        Assert.Equal(string.Empty, Style("grid-auto-flow: column; grid-template-rows: 10px; grid-template-columns: 10px").GetPropertyValue("grid"));
        Assert.Equal(string.Empty, Style("mask-border-source: url(a.png)").GetPropertyValue("mask"));
    }
}
