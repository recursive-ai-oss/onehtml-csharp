using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Computed-value and parsing behaviour that a rendering consumer and the conformance kit asked for: <c>color-mix()</c> with <c>currentcolor</c>, calculation
/// percentages and the dark scheme, <c>pointer-events: bounding-box</c>, system fonts, ident escapes in grid placement, legacy and print media features,
/// <c>@supports</c> with <c>masonry</c> and <c>calc()</c>, the used direction under upright text, and the computed forms Typed OM probes (range clamping,
/// animation lists, border shorthands, <c>shape-image-threshold</c>). Expectations marked Chrome were read from <c>getComputedStyle</c> in headless Chrome on Linux
/// (149.0.7827.155) for the same declarations.
/// </summary>
public class ConsumerValueFixTests
{
    private static ComputedStyle Style(string declarations, string html = "")
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html + "<div id=t style=\"" + declarations.Replace("\"", "&quot;", System.StringComparison.Ordinal) + "\"></div>"));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
    }

    private static string Computed(string declarations, string property) => Style(declarations).GetComputedValue(property);

    // ---- 1-3: color-mix() ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Color_mix_with_currentcolor_mixes_the_elements_color()
    {
        // Chrome: color(srgb 0.5 0 0.5).
        Assert.Equal("color(srgb 0.5 0 0.5)", Computed("color:red;background-color:color-mix(in srgb, currentColor 50%, blue)", "background-color"));
        Assert.Equal("color(srgb 0.5 0 0.5)", Computed("color:red;background-color:color-mix(in srgb, blue, currentcolor)", "background-color"));
        // On `color` itself currentcolor is the inherited color (CSS Color 4 section 4.4).
        Assert.Equal("color(srgb 0 0 0.5)", Computed("color:color-mix(in srgb, currentColor, blue)", "color"));
    }

    [Fact]
    public void Color_parse_options_carry_the_current_color()
    {
        const string Text = "color-mix(in srgb, currentColor 50%, red)";
        var withCurrent = new ColorParseOptions { CurrentColor = CssColor.FromRgb(0, 0, 255) };
        Assert.True(CssColor.TryParse(Text, out CssColor mixed, withCurrent));
        Assert.Equal("color(srgb 0.5 0 0.5)", mixed.ToCss());

        // Without one the mix stays a function until it is resolved with an element's color.
        Assert.True(CssColor.TryParse(Text, out CssColor noCurrent));
        Assert.Equal("color-mix(in srgb, currentcolor, rgb(255, 0, 0))", noCurrent.ToCss());
        Assert.Equal(mixed, noCurrent.Resolve(CssColor.FromRgb(0, 0, 255)));

        // A bare currentcolor is still the keyword.
        Assert.True(CssColor.TryParse("currentcolor", out CssColor keyword, withCurrent));
        Assert.True(keyword.IsCurrentColor);
    }

    [Theory]
    [InlineData("color-mix(in srgb, red calc(25% + 25%), blue)", "color(srgb 0.5 0 0.5)")]
    [InlineData("color-mix(in srgb, red, blue calc(100% - 75%))", "color(srgb 0.75 0 0.25)")]
    [InlineData("color-mix(in srgb, red calc(10% * 10), blue)", "color(srgb 1 0 0)")]
    [InlineData("color-mix(in srgb, red calc(150%), blue)", "color(srgb 1 0 0)")]
    public void Calculation_percentages_are_color_mix_operand_percentages(string value, string expected)
    {
        Assert.True(CssColor.TryParse(value, out CssColor c));
        Assert.Equal(expected, c.ToCss());
    }

    [Theory]
    [InlineData("color-mix(in srgb, red calc(10px), blue)")]
    [InlineData("color-mix(in srgb, red calc(1 + 1), blue)")]
    [InlineData("color-mix(in srgb, red 150%, blue)")]
    public void Other_calculations_are_not_color_mix_percentages(string value) => Assert.False(CssColor.TryParse(value, out _));

    [Fact]
    public void Dark_scheme_system_colors_resolve_inside_color_mix()
    {
        // Canvas is 18, 18, 18 in the dark palette; half of it with red in sRGB is (0.5353, 0.0353, 0.0353). Chrome: color(srgb 0.535294 0.0352941 0.0352941).
        string dark = Computed("color-scheme:dark;background-color:color-mix(in srgb, Canvas, red)", "background-color");
        string light = Computed("background-color:color-mix(in srgb, Canvas, red)", "background-color");
        Assert.StartsWith("color(srgb 0.535294 0.0352", dark, System.StringComparison.Ordinal);
        Assert.Equal("color(srgb 1 0.5 0.5)", light);
        // The same colors, mixed through the color-mix of two dark system colors.
        Assert.Equal("color(srgb 0.349412 0.349412 0.349412)", Computed("color-scheme:dark;background-color:color-mix(in srgb, CanvasText 30%, Canvas)", "background-color"));
    }

    // ---- 4: pointer-events ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Pointer_events_bounding_box_is_a_typed_value()
    {
        Assert.True(TypedProperties.TryParsePointerEvents(CssTree.ParseComponentValueList("bounding-box").Values, out PointerEventsValue v));
        Assert.Equal(PointerEventsValue.BoundingBox, v);
        ComputedStyle s = Style("pointer-events:bounding-box");
        Assert.Equal(PointerEventsValue.BoundingBox, s.PointerEvents);
        Assert.Equal("bounding-box", s.GetComputedValue("pointer-events"));
        Assert.True(DeclarationSupport.IsSupported("pointer-events", CssTree.ParseComponentValueList("bounding-box").Values));
    }

    // ---- 5: system fonts ------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("caption")]
    [InlineData("icon")]
    [InlineData("menu")]
    [InlineData("message-box")]
    [InlineData("small-caption")]
    [InlineData("status-bar")]
    public void System_fonts_compute_as_chrome_reports_them(string keyword)
    {
        // Chrome: font-family Arial, font-size 16px, weight 400, style normal, line-height normal, for every keyword.
        ComputedStyle s = Style("font-family:Foo;font-size:30px;font:" + keyword);
        Assert.Equal("Arial", s.GetComputedValue("font-family"));
        Assert.Equal("16px", s.GetComputedValue("font-size"));
        Assert.Equal("400", s.GetComputedValue("font-weight"));
        Assert.Equal("normal", s.GetComputedValue("font-style"));
        Assert.Equal("normal", s.GetComputedValue("line-height"));
    }

    // ---- 6: grid placement idents ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Grid_placement_keeps_ident_escapes()
    {
        ComputedStyle area = Style("grid-area:\\31 23 / b");
        Assert.Equal("\\31 23", area.GetPropertyValue("grid-row-start"));
        Assert.Equal("b", area.GetPropertyValue("grid-column-start"));
        Assert.Equal("\\31 23", area.GetPropertyValue("grid-row-end"));
        Assert.Equal("b", area.GetPropertyValue("grid-column-end"));
        Assert.Equal("\\31 23 / b", area.GetComputedValue("grid-area"));

        // The escaped space inside an identifier is not a separator: the lone-identifier end is left out again.
        Assert.Equal("\\31 23", Style("grid-row:\\31 23").GetComputedValue("grid-row"));
        Assert.Equal("a\\ b / span 2", Style("grid-column:a\\ b / span 2").GetComputedValue("grid-column"));
        Assert.Equal("a\\ b", Style("grid-area:a\\ b").GetComputedValue("grid-area"));
    }

    [Fact]
    public void A_grid_placement_that_names_its_ident_with_an_escape_equals_the_plain_spelling()
    {
        // `\62` is the letter b: the same line name written two ways is the same line (CSS Syntax 3 section 4.3.7).
        ComputedStyle s = Style("grid-row:\\62 / a");
        Assert.Equal("b", s.GetPropertyValue("grid-row-start"));
    }

    // ---- 7: media and supports ------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("(-webkit-min-device-pixel-ratio: 1)", 1.0, true)]
    [InlineData("(-webkit-min-device-pixel-ratio: 2)", 1.0, false)]
    [InlineData("(-webkit-min-device-pixel-ratio: 2)", 2.0, true)]
    [InlineData("(-webkit-max-device-pixel-ratio: 1)", 1.0, true)]
    [InlineData("(-webkit-max-device-pixel-ratio: 1.5)", 2.0, false)]
    [InlineData("(-webkit-min-device-pixel-ratio: 1.5) and (-webkit-max-device-pixel-ratio: 2)", 2.0, true)]
    public void Webkit_min_and_max_device_pixel_ratio(string query, double ratio, bool expected)
    {
        MediaQueryList list = MediaQueryList.Parse(query);
        Assert.Equal(expected, list.Matches(MediaFeatures.Default with { DevicePixelRatio = ratio }));
        Assert.Equal(query, list.ToCss());
    }

    [Fact]
    public void Webkit_device_pixel_ratio_prefixes_take_a_number_only()
    {
        Assert.False(MediaQueryList.Parse("(-webkit-min-device-pixel-ratio: 2dppx)").Matches(MediaFeatures.Default with { DevicePixelRatio = 3 }));
        Assert.False(MediaQueryList.Parse("(-webkit-min-device-pixel-ratio)").Matches(MediaFeatures.Default));
    }

    [Fact]
    public void Overflow_inline_is_none_in_print()
    {
        MediaFeatures print = MediaFeatures.Default with { Type = MediaType.Print };
        Assert.True(MediaQueryList.Parse("print and (overflow-inline: none)").Matches(print));
        Assert.False(MediaQueryList.Parse("print and (overflow-inline: scroll)").Matches(print));
        Assert.True(MediaQueryList.Parse("(overflow-inline: scroll)").Matches(MediaFeatures.Default));
        Assert.False(MediaQueryList.Parse("(overflow-inline: none)").Matches(MediaFeatures.Default));
        // overflow-block pages in print, as before.
        Assert.True(MediaQueryList.Parse("print and (overflow-block: paged)").Matches(print));
    }

    [Theory]
    [InlineData("(grid-template-columns: masonry)", false)]
    [InlineData("(grid-template-rows: masonry)", false)]
    [InlineData("(grid-template-columns: masonry) and (width: calc(1px + 2px))", false)]
    [InlineData("(grid-template-columns: masonry) or (width: calc(1px + 2px))", true)]
    [InlineData("(grid-template-columns: subgrid)", true)]
    [InlineData("(width: calc(1px + 2px))", true)]
    [InlineData("(width: calc(1px + 2%))", true)]
    [InlineData("(width: calc(1px + 2))", false)]
    [InlineData("(width: calc(var(--x) + 1px))", true)]
    [InlineData("(aspect-ratio: calc(16) / calc(9))", true)]
    [InlineData("(z-index: calc(1 + 2))", true)]
    [InlineData("(color: color-mix(in srgb, red calc(25% + 25%), blue))", true)]
    public void Supports_follows_chrome_for_masonry_and_calc(string condition, bool expected)
    {
        // `masonry` was a track-list keyword of an early CSS Grid 3 draft; the current draft has `display: grid-lanes` instead, and Chrome rejects the keyword.
        Assert.Equal(expected, SupportsCondition.Parse(condition).Evaluate());
    }

    // ---- 8: used direction under upright text -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("vertical-rl", "upright", "top")]      // direction rtl is forced to ltr: inline-start is the top
    [InlineData("vertical-lr", "upright", "top")]
    [InlineData("vertical-rl", "mixed", "bottom")]     // text-orientation mixed keeps rtl: inline-start is the bottom
    [InlineData("vertical-lr", "sideways", "bottom")]
    [InlineData("sideways-rl", "upright", "bottom")]   // the sideways modes keep the specified direction (Writing Modes 4 section 5.1)
    public void Upright_text_uses_ltr_as_the_used_direction_for_logical_mapping(string writingMode, string orientation, string inlineStartSide)
    {
        ComputedStyle s = Style($"writing-mode:{writingMode};text-orientation:{orientation};direction:rtl;margin-inline-start:7px");
        Assert.Equal("7px", s.GetComputedValue("margin-" + inlineStartSide));
        Assert.Equal("rtl", s.GetComputedValue("direction"));
    }

    [Fact]
    public void Upright_text_orientation_and_direction_read_from_the_same_style_through_inheritance()
    {
        // The writing mode and the orientation come from the parent, the direction from the child, in either order.
        Document doc = Document.Parse(Encoding.UTF8.GetBytes(
            "<!doctype html><div style=\"writing-mode:vertical-rl;text-orientation:upright\"><p id=a dir=rtl style=\"direction:rtl;margin-inline-start:7px\"></p>"
            + "<p id=b style=\"direction:rtl;text-orientation:mixed;margin-inline-start:7px\"></p></div>"));
        DocumentStyles styles = DocumentStyles.Create(doc, StyleContext.Default);
        Assert.Equal("7px", styles.GetStyle(doc.GetElementById("a")).GetComputedValue("margin-top"));
        Assert.Equal("7px", styles.GetStyle(doc.GetElementById("b")).GetComputedValue("margin-bottom"));
    }

    [Fact]
    public void Horizontal_text_ignores_upright_for_the_direction()
    {
        Assert.Equal("7px", Computed("writing-mode:horizontal-tb;text-orientation:upright;direction:rtl;margin-inline-start:7px", "margin-right"));
    }

    // ---- 9: counter style descriptors -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Math_functions_in_counter_style_descriptors_resolve_when_formatting()
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>@counter-style b { system: fixed calc(1 + sign(100em - 1px)); symbols: g h }"
            + " @counter-style p { system: extends decimal; pad: calc(3 + sign(100em - 1px)) '*' }</style>"));
        CounterStyleFormatter f = CounterStyleFormatter.Create(DocumentStyles.Create(doc));
        Assert.Equal("1", f.Format("b", 1));
        Assert.Equal("g", f.Format("b", 2));
        Assert.Equal("h", f.Format("b", 3));
        Assert.Equal("***7", f.Format("p", 7));
    }

    // ---- 10: Typed OM computed forms --------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("width:calc(-5px)", "width", "0px")]
    [InlineData("min-width:calc(-5px)", "min-width", "0px")]
    [InlineData("padding-left:calc(-5px)", "padding-left", "0px")]
    [InlineData("width:calc(10px - 20px)", "width", "0px")]
    [InlineData("border-top-left-radius:calc(-5px)", "border-top-left-radius", "0px")]
    [InlineData("margin-left:calc(-5px)", "margin-left", "-5px")]          // margins take negative values
    [InlineData("animation-duration:calc(-1s)", "animation-duration", "0s")]
    [InlineData("animation-iteration-count:calc(-1)", "animation-iteration-count", "0")]
    [InlineData("animation-iteration-count:calc(1 + 1)", "animation-iteration-count", "2")]
    [InlineData("animation-delay:calc(1s + 500ms)", "animation-delay", "1.5s")]
    [InlineData("animation-delay:calc(-1s)", "animation-delay", "-1s")]     // a negative delay is allowed
    public void Computed_calculations_are_clamped_to_the_property_range(string declaration, string property, string expected)
    {
        Assert.Equal(expected, Computed(declaration, property));
    }

    [Fact]
    public void Animation_longhands_have_computed_values_when_set_and_when_not()
    {
        // Chrome: animation-delay is one list of times, 0s when unset or when var() fails at computed-value time.
        Assert.Equal("0s", Computed("color:red", "animation-delay"));
        Assert.Equal("0s", Computed("animation-delay:var(--missing)", "animation-delay"));
        Assert.Equal("2s", Computed("animation-delay:var(--missing, 2s)", "animation-delay"));
        Assert.Equal("1s, 2s", Computed("animation-delay:1s,2s", "animation-delay"));
        Assert.Equal("3s", Computed("animation-delay:3s", "animation-delay"));
        Assert.Equal("-3.14s", Computed("animation-delay:-3140ms", "animation-delay"));
        Assert.Equal("ease-in", Computed("animation-timing-function:ease-in", "animation-timing-function"));
        Assert.Equal("none", Computed("animation-name:var(--missing)", "animation-name"));
    }

    [Fact]
    public void Border_radius_expands_to_its_corners_and_reads_back_as_one_value()
    {
        // Chrome, for each declaration below.
        Assert.Equal("5px", Computed("border-radius:5px", "border-top-left-radius"));
        ComputedStyle four = Style("border-radius:1px 2px 3px 4px");
        Assert.Equal(["1px", "2px", "3px", "4px"], [four.GetComputedValue("border-top-left-radius"), four.GetComputedValue("border-top-right-radius"), four.GetComputedValue("border-bottom-right-radius"), four.GetComputedValue("border-bottom-left-radius")]);
        ComputedStyle pairs = Style("border-radius:1px 2px / 3px 4px");
        Assert.Equal(["1px 3px", "2px 4px", "1px 3px", "2px 4px"], [pairs.GetComputedValue("border-top-left-radius"), pairs.GetComputedValue("border-top-right-radius"), pairs.GetComputedValue("border-bottom-right-radius"), pairs.GetComputedValue("border-bottom-left-radius")]);
        Assert.Equal("1px 2px / 3px 4px", pairs.GetComputedValue("border-radius"));
        Assert.Equal("1px 2px / 3px 4px", pairs.GetPropertyValue("border-radius"));
        Assert.Equal("16px", Computed("border-radius:1em", "border-radius"));
        Assert.Equal("2px", Computed("border-top-left-radius:2px;border-top-right-radius:2px;border-bottom-right-radius:2px;border-bottom-left-radius:2px", "border-radius"));
        Assert.Equal("0px", Computed("border-radius:calc(-5px)", "border-radius"));
        // A later longhand overrides one corner of an earlier shorthand.
        Assert.Equal("9px", Computed("border-radius:5px;border-top-left-radius:9px", "border-top-left-radius"));
        Assert.Equal("5px", Computed("border-radius:5px;border-top-left-radius:9px", "border-top-right-radius"));
    }

    [Theory]
    [InlineData("border-radius:1px 2px 3px 4px 5px")]
    [InlineData("border-radius:1px / 2px / 3px")]
    [InlineData("border-radius:-1px")]
    [InlineData("border-radius:1px /")]
    [InlineData("border-radius:red")]
    public void Border_radius_rejects_what_its_grammar_rejects(string declaration)
    {
        string value = declaration["border-radius:".Length..];
        Assert.False(DeclarationSupport.IsSupported("border-radius", CssTree.ParseComponentValueList(value).Values));
    }

    [Fact]
    public void Border_image_reads_back_as_one_value()
    {
        // Chrome: the source and all three number parts are written whenever there is a source, and `none` otherwise.
        Assert.Equal("url(a.png) 10 20 / 1 2 / 3 round", Computed("border-image:url(a.png) 10 20 / 1 2 / 3 round", "border-image"));
        Assert.Equal("url(a.png) 100% / 1 / 0 stretch", Computed("border-image:url(a.png)", "border-image"));
        Assert.Equal("url(a.png) 10 / 1 / 3 stretch", Computed("border-image:url(a.png) 10 / / 3", "border-image"));
        Assert.Equal("none", Computed("border-image:none", "border-image"));
        Assert.Equal("none", Computed("border-image-width:2", "border-image"));
        // The longhands keep the forms Chrome gives them.
        Assert.Equal("10 20", Computed("border-image-slice:10 20", "border-image-slice"));
        Assert.Equal("10% fill", Computed("border-image-slice:10% fill", "border-image-slice"));
        Assert.Equal("1 2", Computed("border-image-width:1 2", "border-image-width"));
    }

    [Fact]
    public void Border_block_and_inline_shorthands_have_computed_values()
    {
        ComputedStyle block = Style("border-block:2px solid red");
        Assert.Equal("2px solid rgb(255, 0, 0)", block.GetComputedValue("border-block"));
        Assert.Equal("2px", block.GetComputedValue("border-block-width"));
        Assert.Equal("solid", block.GetComputedValue("border-block-style"));
        Assert.Equal("rgb(255, 0, 0)", block.GetComputedValue("border-block-color"));
        Assert.Equal("2px solid rgb(255, 0, 0)", block.GetComputedValue("border-block-start"));
        Assert.Equal("2px solid rgb(255, 0, 0)", block.GetComputedValue("border-block-end"));
        Assert.Equal("2px solid rgb(255, 0, 0)", block.GetComputedValue("border-top"));
        // The inline sides are untouched: no width because the style is none, and the color is the resolved currentcolor.
        Assert.Equal("0px none rgb(0, 0, 0)", block.GetComputedValue("border-inline-start"));
        Assert.Equal(string.Empty, Style("border-inline-start:2px solid red").GetComputedValue("border-inline"));
        Assert.Equal("2px solid rgb(255, 0, 0)", Style("border-inline-start:2px solid red").GetComputedValue("border-inline-start"));
        Assert.Equal("0px", Computed("border-inline-width:1px 2px", "border-inline-width"));   // no style, so no width
        Assert.Equal("1px 2px", Computed("border-inline:solid;border-inline-width:1px 2px", "border-inline-width"));
        Assert.Equal("1px dotted rgb(0, 0, 255)", Computed("border-inline:2px solid red;border-block:1px dotted blue", "border-block"));
        Assert.Equal("2px solid rgb(255, 0, 0)", Computed("border-inline:2px solid red;border-block:1px dotted blue", "border-inline"));
    }

    [Fact]
    public void Physical_border_shorthands_have_computed_values()
    {
        Assert.Equal("1px solid rgb(255, 0, 0)", Computed("border:1px solid red", "border"));
        Assert.Equal("1px solid rgb(255, 0, 0)", Computed("border:1px solid red", "border-top"));
        Assert.Equal("1px", Computed("border:1px solid red", "border-width"));
        Assert.Equal("solid", Computed("border:1px solid red", "border-style"));
        Assert.Equal(string.Empty, Computed("border-top:1px solid red", "border"));
        Assert.Equal("0px", Computed("border-width:3px", "border-width"));
    }

    [Fact]
    public void All_has_no_computed_value_of_its_own()
    {
        // CSS Cascade 5 section 3.1.3: `all` resets every property and holds no value; Chrome's getComputedStyle gives the empty string.
        Assert.Equal(string.Empty, Computed("all:initial", "all"));
        Assert.Equal(string.Empty, Computed("all:revert", "all"));
    }

    // ---- 11: over-acceptance ----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("column-span", "none", true)]
    [InlineData("column-span", "all", true)]
    [InlineData("column-span", "auto", true)]
    [InlineData("column-span", "2", true)]          // CSS Multicol 2 and its WPT parsing tests; Chrome 156 still rejects it
    [InlineData("column-span", "none all", false)]
    [InlineData("shape-image-threshold", "0.5", true)]
    [InlineData("shape-image-threshold", "50%", true)]
    [InlineData("shape-image-threshold", "red", false)]
    public void Over_acceptance_follows_the_current_specifications(string property, string value, bool expected)
    {
        Assert.Equal(expected, DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));
    }

    [Theory]
    [InlineData("0.5", "0.5")]
    [InlineData("50%", "0.5")]
    [InlineData("2", "1")]
    [InlineData("-1", "0")]
    [InlineData("calc(2 + 3)", "1")]
    [InlineData("calc(0.25 + 0.25)", "0.5")]
    public void Shape_image_threshold_computes_to_a_number_in_range(string value, string expected)
    {
        Assert.Equal(expected, Computed("shape-image-threshold:" + value, "shape-image-threshold"));
    }
}
