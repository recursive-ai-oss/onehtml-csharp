using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The legacy <c>-webkit-</c> names that stand for a standard property; names and results from Chrome 156.</summary>
public class LegacyNameTests
{
    private static ComputedStyle Read(string css)
    {
        Document doc = Document.Parse("<!doctype html><style>" + css + "</style><div id=p><div id=t></div></div>");
        return DocumentStyles.Create(doc).GetStyle(doc.GetElementById("t"));
    }

    public static TheoryData<string, string> Names => new()
    {
        { "-webkit-align-content", "align-content" },
        { "-webkit-align-items", "align-items" },
        { "-webkit-align-self", "align-self" },
        { "-webkit-animation", "animation" },
        { "-webkit-animation-delay", "animation-delay" },
        { "-webkit-animation-direction", "animation-direction" },
        { "-webkit-animation-duration", "animation-duration" },
        { "-webkit-animation-fill-mode", "animation-fill-mode" },
        { "-webkit-animation-iteration-count", "animation-iteration-count" },
        { "-webkit-animation-name", "animation-name" },
        { "-webkit-animation-play-state", "animation-play-state" },
        { "-webkit-animation-timing-function", "animation-timing-function" },
        { "-webkit-app-region", "app-region" },
        { "-webkit-appearance", "appearance" },
        { "-webkit-backface-visibility", "backface-visibility" },
        { "-webkit-background-clip", "background-clip" },
        { "-webkit-background-origin", "background-origin" },
        { "-webkit-background-size", "background-size" },
        { "-webkit-border-after", "border-block-end" },
        { "-webkit-border-after-color", "border-block-end-color" },
        { "-webkit-border-after-style", "border-block-end-style" },
        { "-webkit-border-after-width", "border-block-end-width" },
        { "-webkit-border-before", "border-block-start" },
        { "-webkit-border-before-color", "border-block-start-color" },
        { "-webkit-border-before-style", "border-block-start-style" },
        { "-webkit-border-before-width", "border-block-start-width" },
        { "-webkit-border-bottom-left-radius", "border-bottom-left-radius" },
        { "-webkit-border-bottom-right-radius", "border-bottom-right-radius" },
        { "-webkit-border-end", "border-inline-end" },
        { "-webkit-border-end-color", "border-inline-end-color" },
        { "-webkit-border-end-style", "border-inline-end-style" },
        { "-webkit-border-end-width", "border-inline-end-width" },
        { "-webkit-border-radius", "border-radius" },
        { "-webkit-border-start", "border-inline-start" },
        { "-webkit-border-start-color", "border-inline-start-color" },
        { "-webkit-border-start-style", "border-inline-start-style" },
        { "-webkit-border-start-width", "border-inline-start-width" },
        { "-webkit-border-top-left-radius", "border-top-left-radius" },
        { "-webkit-border-top-right-radius", "border-top-right-radius" },
        { "-webkit-box-decoration-break", "box-decoration-break" },
        { "-webkit-box-shadow", "box-shadow" },
        { "-webkit-box-sizing", "box-sizing" },
        { "-webkit-clip-path", "clip-path" },
        { "-webkit-column-break-after", "break-after" },
        { "-webkit-column-break-before", "break-before" },
        { "-webkit-column-break-inside", "break-inside" },
        { "-webkit-column-count", "column-count" },
        { "-webkit-column-gap", "column-gap" },
        { "-webkit-column-rule", "column-rule" },
        { "-webkit-column-rule-color", "column-rule-color" },
        { "-webkit-column-rule-style", "column-rule-style" },
        { "-webkit-column-rule-width", "column-rule-width" },
        { "-webkit-column-span", "column-span" },
        { "-webkit-column-width", "column-width" },
        { "-webkit-columns", "columns" },
        { "-webkit-filter", "filter" },
        { "-webkit-flex", "flex" },
        { "-webkit-flex-basis", "flex-basis" },
        { "-webkit-flex-direction", "flex-direction" },
        { "-webkit-flex-flow", "flex-flow" },
        { "-webkit-flex-grow", "flex-grow" },
        { "-webkit-flex-shrink", "flex-shrink" },
        { "-webkit-flex-wrap", "flex-wrap" },
        { "-webkit-font-feature-settings", "font-feature-settings" },
        { "-webkit-hyphenate-character", "hyphenate-character" },
        { "-webkit-justify-content", "justify-content" },
        { "-webkit-line-break", "line-break" },
        { "-webkit-logical-height", "block-size" },
        { "-webkit-logical-width", "inline-size" },
        { "-webkit-margin-after", "margin-block-end" },
        { "-webkit-margin-before", "margin-block-start" },
        { "-webkit-margin-end", "margin-inline-end" },
        { "-webkit-margin-start", "margin-inline-start" },
        { "-webkit-mask", "mask" },
        { "-webkit-mask-clip", "mask-clip" },
        { "-webkit-mask-composite", "mask-composite" },
        { "-webkit-mask-image", "mask-image" },
        { "-webkit-mask-origin", "mask-origin" },
        { "-webkit-mask-position", "mask-position" },
        { "-webkit-mask-repeat", "mask-repeat" },
        { "-webkit-mask-size", "mask-size" },
        { "-webkit-max-logical-height", "max-block-size" },
        { "-webkit-max-logical-width", "max-inline-size" },
        { "-webkit-min-logical-height", "min-block-size" },
        { "-webkit-min-logical-width", "min-inline-size" },
        { "-webkit-opacity", "opacity" },
        { "-webkit-order", "order" },
        { "-webkit-padding-after", "padding-block-end" },
        { "-webkit-padding-before", "padding-block-start" },
        { "-webkit-padding-end", "padding-inline-end" },
        { "-webkit-padding-start", "padding-inline-start" },
        { "-webkit-perspective", "perspective" },
        { "-webkit-perspective-origin", "perspective-origin" },
        { "-webkit-print-color-adjust", "print-color-adjust" },
        { "-webkit-ruby-position", "ruby-position" },
        { "-webkit-shape-image-threshold", "shape-image-threshold" },
        { "-webkit-shape-margin", "shape-margin" },
        { "-webkit-shape-outside", "shape-outside" },
        { "-webkit-text-combine", "text-combine-upright" },
        { "-webkit-text-emphasis", "text-emphasis" },
        { "-webkit-text-emphasis-color", "text-emphasis-color" },
        { "-webkit-text-emphasis-position", "text-emphasis-position" },
        { "-webkit-text-emphasis-style", "text-emphasis-style" },
        { "-webkit-text-orientation", "text-orientation" },
        { "-webkit-text-size-adjust", "text-size-adjust" },
        { "-webkit-transform", "transform" },
        { "-webkit-transform-origin", "transform-origin" },
        { "-webkit-transform-style", "transform-style" },
        { "-webkit-transition", "transition" },
        { "-webkit-transition-delay", "transition-delay" },
        { "-webkit-transition-duration", "transition-duration" },
        { "-webkit-transition-property", "transition-property" },
        { "-webkit-transition-timing-function", "transition-timing-function" },
        { "-webkit-user-select", "user-select" },
        { "-webkit-writing-mode", "writing-mode" },
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void The_legacy_name_stands_for_the_standard_one(string legacy, string standard)
    {
        Assert.Equal(standard, PropertyTable.ResolveAlias(PropertyTable.Find(legacy)!).Name);
        Assert.Equal(PropertyTable.IdOf(standard), PropertyTable.IdOf(legacy));
        Assert.True(DeclarationSupport.IsSupported(legacy, CssTree.ParseComponentValueList("inherit").Values));
    }

    [Theory]
    [InlineData("-webkit-border-image")]
    [InlineData("-webkit-box-reflect")]
    [InlineData("-webkit-font-smoothing")]
    [InlineData("-webkit-locale")]
    [InlineData("-webkit-margin-block-start")]
    [InlineData("-webkit-padding-inline")]
    [InlineData("-webkit-border-block-end")]
    [InlineData("-webkit-width")]
    [InlineData("-webkit-margin")]
    [InlineData("-webkit-padding")]
    [InlineData("-webkit-logical-inline-size")]
    [InlineData("-moz-padding-start")]
    [InlineData("-webkit-inset-inline-start")]
    [InlineData("-webkit-gap")]
    public void A_name_Chrome_does_not_take_as_an_alias_stays_unknown(string name) => Assert.Null(PropertyTable.Find(name));

    [Theory]
    [InlineData("#t{-webkit-padding-start:5px}", "padding-left", "5px")]
    [InlineData("#t{-WEBKIT-PADDING-START:5px}", "padding-left", "5px")]
    [InlineData("#t{-webkit-padding-start:5px; padding-left:7px}", "padding-left", "7px")]
    [InlineData("#t{padding-left:7px; -webkit-padding-start:5px}", "padding-left", "5px")]
    [InlineData("#t{direction:rtl; -webkit-padding-start:5px}", "padding-right", "5px")]
    [InlineData("#t{padding-inline-start:7px} div div{-webkit-padding-start:5px}", "padding-left", "7px")]
    [InlineData("div div{padding-inline-start:7px} #t{-webkit-padding-start:5px}", "padding-left", "5px")]
    [InlineData("#t{-webkit-padding-start:5px !important; padding-left:7px}", "padding-left", "5px")]
    [InlineData("#p{padding-left:9px} #t{-webkit-padding-start:inherit}", "padding-left", "9px")]
    [InlineData("#t{--a:4px; -webkit-padding-start:var(--a)}", "padding-left", "4px")]
    [InlineData("@supports (-webkit-padding-start:1px){#t{-webkit-padding-start:3px}}", "-webkit-padding-start", "3px")]
    [InlineData("#t{-webkit-writing-mode:vertical-rl; -webkit-logical-width:40px}", "height", "40px")]
    [InlineData("#t{writing-mode:vertical-lr; -webkit-writing-mode:vertical-rl}", "writing-mode", "vertical-rl")]
    [InlineData("#t{writing-mode:vertical-lr; -webkit-writing-mode:sideways-rl}", "writing-mode", "vertical-lr")]
    [InlineData("#t{-webkit-column-break-before:always}", "break-before", "column")]
    [InlineData("#t{break-before:avoid; -webkit-column-break-before:page}", "break-before", "avoid")]
    [InlineData("#t{break-inside:auto; -webkit-column-break-inside:avoid-column}", "break-inside", "auto")]
    [InlineData("#t{-webkit-text-orientation:vertical-right}", "text-orientation", "mixed")]
    [InlineData("#t{-webkit-text-orientation:sideways-right}", "text-orientation", "sideways")]
    [InlineData("#t{-webkit-ruby-position:after}", "ruby-position", "under")]
    [InlineData("#t{-webkit-text-combine:horizontal}", "text-combine-upright", "all")]
    [InlineData("#t{line-break:strict; -webkit-line-break:after-white-space}", "line-break", "auto")]
    [InlineData("#t{-webkit-user-select:none}", "user-select", "none")]
    [InlineData("#t{-webkit-border-before:2px solid; }", "border-top-width", "2px")]
    [InlineData("#t{-webkit-columns:2 100px}", "column-count", "2")]
    public void A_legacy_name_cascades_with_the_standard_one(string css, string property, string expected) =>
        Assert.Equal(expected, Read(css).GetComputedValue(property));

    [Theory]
    [InlineData("-webkit-column-break-before", "always", true)]
    [InlineData("-webkit-column-break-before", "avoid", true)]
    [InlineData("-webkit-column-break-before", "column", false)]
    [InlineData("-webkit-column-break-inside", "avoid-page", false)]
    [InlineData("-webkit-writing-mode", "sideways-lr", false)]
    [InlineData("-webkit-line-break", "anywhere", false)]
    [InlineData("-webkit-ruby-position", "over", false)]
    [InlineData("-webkit-margin-start", "auto", true)]
    [InlineData("-webkit-padding-start", "-1px", false)]
    public void Supports_takes_the_values_the_legacy_name_takes(string name, string value, bool expected) =>
        Assert.Equal(expected, DeclarationSupport.IsSupported(name, CssTree.ParseComponentValueList(value).Values));

    [Fact]
    public void The_style_attribute_and_keyframes_take_the_legacy_name()
    {
        Document doc = Document.Parse("<!doctype html><style>@keyframes k{from{-webkit-padding-start:10px}to{-webkit-padding-start:30px}} #k{animation:k 1s}</style><div id=t style=\"-webkit-margin-start: 3px !important; margin-left: 9px\"></div><div id=k></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal("3px", styles.GetStyle(doc.GetElementById("t")).GetComputedValue("margin-left"));
        ResolvedKeyframes frames = styles.GetAnimationKeyframes(styles.GetStyle(doc.GetElementById("k")))[0]!;
        Assert.Equal(["10px", "30px"], frames.Keyframes.Select(f => Assert.Single(f.Values).Value));
    }
}
