using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Declarations of properties that have a value grammar but no typed check. Every row is the answer headless Chrome 149 gave to
/// <c>CSS.supports(property, value)</c> (tools/chrome-supports/probe.mjs), for the property's own value definition and for the
/// declaration as the cascade drops it at parse time.
/// </summary>
public class DeclarationSupportChromeTests
{
    private static ComponentValueList Parse(string value) => CssTree.ParseComponentValueList(value).Values;

    [Theory]
    [InlineData("anchor-name", "none")]
    [InlineData("anchor-name", "--a")]
    [InlineData("anchor-name", "--a, --b")]
    [InlineData("anchor-scope", "all")]
    [InlineData("anchor-scope", "--a, --b")]
    [InlineData("position-anchor", "--a")]
    [InlineData("position-anchor", "auto")]
    [InlineData("position-area", "top left")]
    [InlineData("position-area", "block-start inline-end")]
    [InlineData("position-area", "span-all")]
    [InlineData("position-try-fallbacks", "flip-block, flip-inline flip-start")]
    [InlineData("position-try-fallbacks", "--a, top left")]
    [InlineData("position-try-order", "most-width")]
    [InlineData("position-try", "most-width flip-block")]
    [InlineData("position-visibility", "anchors-visible no-overflow")]
    [InlineData("position-visibility", "anchor-valid anchor-visible no-overflow")]
    [InlineData("position-visibility", "anchors-valid")]
    [InlineData("object-view-box", "inset(1px 2px round 3px)")]
    [InlineData("object-view-box", "xywh(0 0 10px 10px)")]
    [InlineData("overscroll-behavior", "contain none")]
    [InlineData("overscroll-behavior-y", "none")]
    [InlineData("column-span", "all")]
    [InlineData("column-span", "2")]
    [InlineData("container", "foo bar / inline-size")]
    [InlineData("container", "none / size")]
    [InlineData("border-top-color", "rgb(1 2 3 / 50%)")]
    [InlineData("border-start-start-radius", "1px 2px")]
    [InlineData("-webkit-border-top-left-radius", "1px 2px")]
    [InlineData("fill", "url(#a) red")]
    [InlineData("fill", "context-stroke")]
    [InlineData("fill-opacity", "50%")]
    [InlineData("stroke-width", "10%")]
    [InlineData("stroke-miterlimit", "0.5")]
    [InlineData("stroke-dasharray", "1px 2, 3 4")]
    [InlineData("marker-start", "url(#a)")]
    [InlineData("mask-image", "url(a.png), none")]
    [InlineData("mask-image", "linear-gradient(red, blue)")]
    [InlineData("-webkit-mask-image", "url(a)")]
    [InlineData("rotate", "0deg")]
    [InlineData("rotate", "1 1 1 45deg")]
    [InlineData("hyphenate-limit-chars", "5 2 3")]
    [InlineData("view-transition-class", "a b")]
    [InlineData("column-rule-inset", "1px / 2px")]
    [InlineData("column-rule-inset-start", "overlap-join")]
    [InlineData("column-rule-inset-cap", "1px 2px")]
    [InlineData("row-rule-color", "red, blue")]
    [InlineData("row-rule-color", "repeat(2, red, blue)")]
    [InlineData("row-rule-style", "repeat(auto, solid)")]
    [InlineData("row-rule-width", "1px, repeat(auto, 2px), 3px")]
    [InlineData("column-rule-width", "1px, 2px")]
    [InlineData("column-rule", "1px solid red, 2px dotted blue")]
    [InlineData("column-rule", "repeat(auto, 1px solid red)")]
    [InlineData("rule", "red")]
    [InlineData("rule-width", "1px, 2px")]
    [InlineData("rule-inset", "1px / 2px")]
    [InlineData("interest-delay", "normal 1s")]
    [InlineData("appearance", "menulist-button")]
    [InlineData("appearance", "base-select")]
    // CSS Forms 1 (a renderer lays controls out for it); Chrome 149 predates it.
    [InlineData("appearance", "base")]
    [InlineData("-webkit-appearance", "base")]
    [InlineData("position-anchor", "match-parent")]
    [InlineData("-webkit-appearance", "button")]
    [InlineData("-webkit-transform", "rotate(1deg)")]
    [InlineData("-webkit-animation", "1s ease foo")]
    [InlineData("outline-color", "currentcolor")]
    [InlineData("display", "block flow list-item")]
    [InlineData("display", "inline math")]
    [InlineData("display", "-webkit-inline-box")]
    [InlineData("x", "1.5")]
    [InlineData("cy", "-1")]
    [InlineData("rx", "1.5")]
    public void Chrome_supports(string property, string value)
    {
        Assert.True(DeclarationSupport.IsSupported(property, Parse(value)), property + ": " + value);
    }

    [Theory]
    [InlineData("anchor-name", "a")]
    [InlineData("anchor-name", "--a --b")]
    [InlineData("anchor-name", "banana banana banana")]
    [InlineData("anchor-scope", "0")]
    [InlineData("position-anchor", "normal")]
    [InlineData("position-anchor", "a")]
    [InlineData("position-area", "top top")]
    [InlineData("position-try-order", "most-foo")]
    [InlineData("position-visibility", "always anchor-valid")]
    [InlineData("position-visibility", "anchor-valid anchors-valid")]
    [InlineData("object-view-box", "banana")]
    [InlineData("overscroll-behavior", "banana")]
    [InlineData("overscroll-behavior", "0")]
    [InlineData("overscroll-behavior", "chain")]
    [InlineData("overscroll-behavior", "contain none auto")]
    [InlineData("column-span", "0")]
    [InlineData("column-span", "-1")]
    [InlineData("container", "none none")]
    [InlineData("container", "and")]
    [InlineData("container", "/ size")]
    [InlineData("border-top-color", "0")]
    [InlineData("border-top-color", "url(x)")]
    [InlineData("border-start-start-radius", "-1px")]
    [InlineData("border-start-start-radius", "1px / 2px")]
    [InlineData("-webkit-border-top-left-radius", "banana")]
    [InlineData("fill", "banana")]
    [InlineData("fill", "0")]
    [InlineData("fill", "child")]
    [InlineData("fill-opacity", "banana")]
    [InlineData("stroke-width", "1px 2px")]
    [InlineData("stroke-width", "thin")]
    [InlineData("stroke-width", "-1")]
    [InlineData("stroke-miterlimit", "-1")]
    [InlineData("stroke-dasharray", "-1")]
    [InlineData("marker-start", "a")]
    [InlineData("marker", "0")]
    [InlineData("mask-image", "banana")]
    [InlineData("mask-image", "0")]
    [InlineData("-webkit-mask-image", "banana")]
    [InlineData("rotate", "0")]
    [InlineData("hyphenate-limit-chars", "0")]
    [InlineData("hyphenate-limit-chars", "1 2 3 4")]
    [InlineData("view-transition-class", "none none")]
    [InlineData("column-rule-inset", "banana")]
    [InlineData("column-rule-inset-cap-start", "1px 2px")]
    [InlineData("row-rule-color", "red blue")]
    [InlineData("row-rule-color", "1px")]
    [InlineData("row-rule-style", "solid dashed")]
    [InlineData("row-rule-style", "1px")]
    [InlineData("row-rule-width", "1px 2px")]
    [InlineData("row-rule-width", "repeat(2, 1px 2px)")]
    [InlineData("column-rule-width", "-1px")]
    [InlineData("column-rule", "banana")]
    [InlineData("rule", "banana")]
    [InlineData("rule-width", "1px 2px")]
    [InlineData("interest-delay", "0")]
    [InlineData("interest-delay", "-1s")]
    [InlineData("interest-delay", "1px")]
    [InlineData("appearance", "banana")]
    [InlineData("appearance", "push-button")]
    [InlineData("-webkit-appearance", "banana")]
    [InlineData("-webkit-transform", "banana")]
    [InlineData("-webkit-animation", "banana banana banana")]
    [InlineData("display", "banana")]
    [InlineData("display", "block block")]
    [InlineData("display", "list-item list-item")]
    [InlineData("display", "contents flex")]
    public void Chrome_does_not_support(string property, string value)
    {
        Assert.False(DeclarationSupport.IsSupported(property, Parse(value)), property + ": " + value);
    }

    // The properties a browser checks when it parses the declaration drop a value outside their grammar in the cascade too.
    [Theory]
    [InlineData("appearance", "base", true)]
    [InlineData("position-anchor", "match-parent", true)]
    [InlineData("anchor-name", "a", false)]
    [InlineData("anchor-name", "--a, --b", true)]
    [InlineData("overscroll-behavior-x", "banana", false)]
    [InlineData("column-span", "0", false)]
    [InlineData("column-span", "all", true)]
    [InlineData("border-top-color", "0", false)]
    [InlineData("border-top-color", "red", true)]
    [InlineData("fill-opacity", "banana", false)]
    [InlineData("fill-opacity", "0.5", true)]
    [InlineData("rotate", "0", false)]
    [InlineData("rotate", "10deg", true)]
    [InlineData("mask-image", "banana", false)]
    [InlineData("mask-image", "none", true)]
    [InlineData("row-rule-width", "1px 2px", false)]
    [InlineData("row-rule-width", "1px, 2px", true)]
    public void The_cascade_drops_them_at_parse_time(string property, string value, bool kept)
    {
        Assert.Equal(kept, ParsedDeclaration.IsValidLonghand(property, Parse(value)));
    }

    [Fact]
    public void An_invalid_declaration_does_not_reach_the_computed_style()
    {
        Document doc = Document.Parse("<!doctype html><style>#a{column-span:0} #b{column-span:all} #c{border-top-color:0;border-top-style:solid;color:red}</style><p id=a></p><p id=b></p><p id=c></p>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal("none", styles.GetStyle(doc.GetElementById("a")).GetComputedValue("column-span"));
        Assert.Equal("all", styles.GetStyle(doc.GetElementById("b")).GetComputedValue("column-span"));
        Assert.Equal(styles.GetStyle(doc.GetElementById("c")).GetComputedValue("color"), styles.GetStyle(doc.GetElementById("c")).GetComputedValue("border-top-color"));
    }

    [Fact]
    public void Every_type_the_property_table_names_for_display_is_defined()
    {
        foreach (string name in new[] { "display-outside", "display-inside", "display-listitem", "display-internal", "display-box", "display-legacy", "self-position", "content-distribution", "content-position", "overflow-position", "baseline-position", "easing-function", "single-animation", "single-transition", "bg-layer", "final-bg-layer", "absolute-size", "paint", "anchor-name", "position-area", "inset-value", "gap-rule-list", "line-width-list", "try-tactic" })
        {
            Assert.True(ValueGrammar.IsDefined(name), name);
        }
    }
}
