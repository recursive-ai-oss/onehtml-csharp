using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>display: -webkit-box</c> and <c>-webkit-inline-box</c> and the legacy box properties around them (Compatibility Standard section 5). The
/// expectations were read from Chrome for Testing 156.0.8078.47: <c>getComputedStyle</c> on the same markup, and <c>CSSStyleDeclaration.setProperty</c> for what is accepted.
/// </summary>
public class WebkitBoxDisplayTests
{
    private static ComputedStyle Style(string css, string id, string body = "")
    {
        Document doc = Document.Parse("<style>" + css + "</style><div id=a></div>" + body);
        return DocumentStyles.Create(doc).GetStyle(doc.GetElementById(id));
    }

    [Theory]
    [InlineData("display:-webkit-box", "-webkit-box")]
    [InlineData("display:-webkit-inline-box", "-webkit-inline-box")]
    [InlineData("display:-WEBKIT-BOX", "-webkit-box")]
    [InlineData("display:-webkit-inline-box;float:left", "-webkit-box")]
    [InlineData("display:-webkit-inline-box;position:absolute", "-webkit-box")]
    [InlineData("display:-webkit-inline-box;position:fixed", "-webkit-box")]
    [InlineData("display:-webkit-box;float:right", "-webkit-box")]
    [InlineData("display:-webkit-flex", "flex")]
    [InlineData("display:-webkit-inline-flex", "inline-flex")]
    public void The_legacy_box_keywords_are_display_values_and_blockify_like_other_inline_level_boxes(string decl, string computed)
    {
        ComputedStyle s = Style("#a{" + decl + "}", "a");
        Assert.Equal(computed, s.GetComputedValue("display"));
        Assert.Equal(computed, s.Display.ToCss());
    }

    [Fact]
    public void The_value_is_typed_so_a_renderer_can_tell_the_legacy_box_from_a_flex_box()
    {
        DisplayValue box = Style("#a{display:-webkit-box}", "a").Display;
        Assert.Equal(DisplayKind.Box, box.Kind);
        Assert.Equal(DisplayOutside.Block, box.Outside);
        Assert.Equal(DisplayInside.WebkitBox, box.Inside);
        DisplayValue inline = Style("#a{display:-webkit-inline-box}", "a").Display;
        Assert.Equal(DisplayOutside.Inline, inline.Outside);
        Assert.Equal(DisplayInside.WebkitBox, inline.Inside);
        Assert.NotEqual(box, inline);
    }

    [Theory]
    [InlineData("block -webkit-box")]
    [InlineData("-webkit-box flow")]
    [InlineData("list-item -webkit-box")]
    [InlineData("inline -webkit-inline-box")]
    [InlineData("-webkit-box -webkit-box")]
    public void The_legacy_keywords_have_no_multi_keyword_form(string value)
    {
        // Chrome drops the declaration, so the earlier display stays.
        Assert.Equal("flex", Style("#a{display:flex;display:" + value + "}", "a").GetPropertyValue("display"));
    }

    [Theory]
    [InlineData("display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3", "flow-root")]
    [InlineData("display:-webkit-inline-box;-webkit-box-orient:vertical;-webkit-line-clamp:3", "inline-block")]
    [InlineData("display:-webkit-box;-webkit-box-orient:block-axis;-webkit-line-clamp:2", "flow-root")]
    [InlineData("display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;float:left", "flow-root")]
    [InlineData("display:-webkit-inline-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;position:absolute", "flow-root")]
    [InlineData("display:-webkit-box;-webkit-box-orient:horizontal;-webkit-line-clamp:3", "-webkit-box")]
    [InlineData("display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:none", "-webkit-box")]
    [InlineData("display:-webkit-box;-webkit-line-clamp:3", "-webkit-box")]
    [InlineData("display:block;-webkit-box-orient:vertical;-webkit-line-clamp:3", "block")]
    public void A_clamping_legacy_box_computes_to_a_block_container_as_in_chrome(string decl, string computed)
    {
        Assert.Equal(computed, Style("#a{" + decl + "}", "a").GetComputedValue("display"));
    }

    [Fact]
    public void The_legacy_box_properties_have_their_initial_values_and_do_not_inherit()
    {
        ComputedStyle initial = Style("#a{display:-webkit-box}", "a");
        Assert.Equal("horizontal", initial.GetComputedValue("-webkit-box-orient"));
        Assert.Equal("stretch", initial.GetPropertyValue("-webkit-box-align"));
        Assert.Equal("start", initial.GetPropertyValue("-webkit-box-pack"));
        Assert.Equal("0", initial.GetPropertyValue("-webkit-box-flex"));
        Assert.Equal("1", initial.GetPropertyValue("-webkit-box-ordinal-group"));
        Assert.Equal("normal", initial.GetPropertyValue("-webkit-box-direction"));
        Assert.Equal("none", initial.GetPropertyValue("-webkit-line-clamp"));

        Document doc = Document.Parse("<style>#o{-webkit-box-orient:vertical;-webkit-box-align:center;-webkit-box-pack:justify;-webkit-box-flex:2;-webkit-box-ordinal-group:3;-webkit-box-direction:reverse;-webkit-line-clamp:4}</style><div id=o><div id=i></div></div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        ComputedStyle o = st.GetStyle(doc.GetElementById("o"));
        Assert.Equal("vertical", o.GetComputedValue("-webkit-box-orient"));
        Assert.Equal("center", o.GetPropertyValue("-webkit-box-align"));
        Assert.Equal("justify", o.GetPropertyValue("-webkit-box-pack"));
        Assert.Equal("2", o.GetPropertyValue("-webkit-box-flex"));
        Assert.Equal("3", o.GetPropertyValue("-webkit-box-ordinal-group"));
        Assert.Equal("reverse", o.GetPropertyValue("-webkit-box-direction"));
        Assert.Equal("4", o.GetPropertyValue("-webkit-line-clamp"));
        ComputedStyle i = st.GetStyle(doc.GetElementById("i"));
        Assert.Equal("horizontal", i.GetComputedValue("-webkit-box-orient"));
        Assert.Equal("stretch", i.GetPropertyValue("-webkit-box-align"));
        Assert.Equal("none", i.GetPropertyValue("-webkit-line-clamp"));
    }

    [Theory]
    [InlineData("-webkit-box-orient", "inline-axis", "horizontal")]
    [InlineData("-webkit-box-orient", "block-axis", "vertical")]
    [InlineData("-webkit-box-orient", "x", "horizontal")]
    [InlineData("-webkit-box-align", "baseline", "baseline")]
    [InlineData("-webkit-box-align", "x", "stretch")]
    [InlineData("-webkit-box-pack", "end", "end")]
    [InlineData("-webkit-box-flex", "1.5", "1.5")]
    [InlineData("-webkit-box-flex", "-1", "-1")]
    [InlineData("-webkit-box-flex", "x", "0")]
    [InlineData("-webkit-box-ordinal-group", "0", "1")]
    [InlineData("-webkit-box-ordinal-group", "-2", "1")]
    [InlineData("-webkit-box-ordinal-group", "1.5", "1")]
    [InlineData("-webkit-box-direction", "x", "normal")]
    [InlineData("-webkit-line-clamp", "0", "none")]
    [InlineData("-webkit-line-clamp", "-1", "none")]
    [InlineData("-webkit-line-clamp", "1.5", "none")]
    [InlineData("-webkit-line-clamp", "auto", "none")]
    [InlineData("-webkit-line-clamp", "3 ellipsis", "none")]
    [InlineData("-webkit-line-clamp", "none", "none")]
    public void Values_are_accepted_or_dropped_as_in_chrome_and_orientation_computes_to_its_physical_name(string property, string value, string computed)
    {
        Assert.Equal(computed, Style("#a{" + property + ":" + value + "}", "a").GetComputedValue(property));
    }
}
