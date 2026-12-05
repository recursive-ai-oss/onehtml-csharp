using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>CSS Grid Layout 3 §2.2 and §4.2 at the cascade level: the grid lanes <c>display</c> values and the grid lanes properties.</summary>
public class GridLanesTests
{
    private static ComputedStyle StyleOf(string markup, string id = "x") => CascadeTests.Styles(markup) is { } s ? s.GetStyle(s.Document.GetElementById(id)) : throw new System.InvalidOperationException();

    private static string Computed(string declarations, string property, string extraMarkup = "") =>
        StyleOf("<div id=x style=\"" + declarations + "\"></div>" + extraMarkup).GetComputedValue(property);

    [Theory]
    [InlineData("grid-lanes", "grid-lanes", DisplayOutside.Block)]
    [InlineData("block grid-lanes", "grid-lanes", DisplayOutside.Block)]
    [InlineData("grid-lanes block", "grid-lanes", DisplayOutside.Block)]
    [InlineData("GRID-LANES", "grid-lanes", DisplayOutside.Block)]
    [InlineData("inline-grid-lanes", "inline-grid-lanes", DisplayOutside.Inline)]
    [InlineData("inline grid-lanes", "inline grid-lanes", DisplayOutside.Inline)]
    [InlineData("grid-lanes inline", "inline grid-lanes", DisplayOutside.Inline)]
    [InlineData("run-in grid-lanes", "run-in grid-lanes", DisplayOutside.RunIn)]
    public void Display_values_parse_and_serialize(string specified, string expected, DisplayOutside outside)
    {
        Assert.True(DisplayValue.TryParse(CssTree.ParseComponentValueList(specified).Values, out DisplayValue d));
        Assert.Equal(DisplayKind.Box, d.Kind);
        Assert.Equal(DisplayInside.GridLanes, d.Inside);
        Assert.Equal(outside, d.Outside);
        Assert.Equal(expected, d.ToCss());
        Assert.Equal(expected, Computed("display:" + specified, "display"));
    }

    [Theory]
    [InlineData("grid-lanes list-item")]
    [InlineData("inline-grid-lanes block")]
    [InlineData("grid-lanes grid")]
    [InlineData("inline-grid-lanes inline")]
    [InlineData("grid lanes")]
    public void Invalid_display_values_are_dropped(string specified)
    {
        Assert.False(DisplayValue.TryParse(CssTree.ParseComponentValueList(specified).Values, out _));
        Assert.Equal("block", Computed("display:" + specified, "display"));
    }

    [Fact]
    public void The_two_spellings_of_an_inline_grid_lanes_box_are_different_values_with_the_same_boxes()
    {
        Assert.True(DisplayValue.TryParse(CssTree.ParseComponentValueList("inline-grid-lanes").Values, out DisplayValue legacy));
        Assert.True(DisplayValue.TryParse(CssTree.ParseComponentValueList("inline grid-lanes").Values, out DisplayValue two));
        Assert.Equal(legacy.Outside, two.Outside);
        Assert.Equal(legacy.Inside, two.Inside);
        Assert.NotEqual(legacy, two);
    }

    [Theory]
    [InlineData("position:absolute", "inline-grid-lanes")]
    [InlineData("position:fixed", "inline-grid-lanes")]
    [InlineData("float:left", "inline-grid-lanes")]
    [InlineData("float:right", "inline-grid-lanes")]
    [InlineData("position:absolute", "inline grid-lanes")]
    [InlineData("float:left", "inline grid-lanes")]
    public void Floats_and_absolutely_positioned_boxes_are_blockified(string layout, string display)
    {
        Assert.Equal("grid-lanes", Computed(layout + ";display:" + display, "display"));
        ComputedStyle s = StyleOf("<div id=x style=\"" + layout + ";display:" + display + "\"></div>");
        Assert.Equal(DisplayOutside.Block, s.Display.Outside);
        Assert.Equal(DisplayInside.GridLanes, s.Display.Inside);
    }

    [Fact]
    public void A_static_inline_grid_lanes_box_stays_inline_and_children_of_containers_are_left_alone_as_for_inline_grid()
    {
        Assert.Equal("inline-grid-lanes", Computed("display:inline-grid-lanes", "display"));
        string markup = "<div style=\"display:{0}\"><div id=x style=\"display:inline-grid-lanes\"></div></div>";
        foreach (string container in new[] { "flex", "grid", "grid-lanes" })
        {
            Assert.Equal("inline-grid-lanes", StyleOf(string.Format(System.Globalization.CultureInfo.InvariantCulture, markup, container)).GetComputedValue("display"));
        }

        Assert.Equal("inline-grid", Computed("display:inline-grid", "display"));
    }

    [Fact]
    public void The_property_table_has_the_grid_lanes_rows()
    {
        Assert.True(PropertyTable.TryGet("fit-tolerance", out PropertyInfo? fit));
        Assert.Equal("normal", fit!.InitialText);
        Assert.Equal(PropertyInheritance.No, fit.Inherited);
        Assert.True(PropertyTable.TryGet("flow-tolerance", out PropertyInfo? flow));
        Assert.Equal("fit-tolerance", flow!.LegacyAliasOf);
        Assert.True(PropertyTable.TryGet("grid-lanes-direction", out PropertyInfo? dir));
        Assert.Equal("normal", dir!.InitialText);
        Assert.Equal(PropertyInheritance.No, dir.Inherited);
        Assert.True(PropertyTable.TryGet("grid-lanes-pack", out PropertyInfo? pack));
        Assert.Equal("normal", pack!.InitialText);
        Assert.Equal(PropertyInheritance.No, pack.Inherited);
        Assert.True(PropertyTable.TryGet("grid-lanes", out PropertyInfo? sh));
        Assert.True(sh!.IsShorthand);
        Assert.Equal(["grid-template-rows", "grid-template-columns", "grid-template-areas", "grid-lanes-direction"], sh.Longhands);
    }

    [Fact]
    public void Initial_values_and_non_inheritance()
    {
        ComputedStyle s = StyleOf("<div style=\"fit-tolerance:3px;grid-lanes-pack:dense;grid-lanes-direction:row\"><div id=x></div></div>");
        Assert.Equal("normal", s.GetComputedValue("fit-tolerance"));
        Assert.Equal("normal", s.GetComputedValue("flow-tolerance"));
        Assert.Equal("normal", s.GetComputedValue("grid-lanes-pack"));
        Assert.Equal("normal", s.GetComputedValue("grid-lanes-direction"));
    }

    [Theory]
    [InlineData("fit-tolerance:infinite", "fit-tolerance", "infinite")]
    [InlineData("fit-tolerance:NORMAL", "fit-tolerance", "normal")]
    [InlineData("fit-tolerance:0", "fit-tolerance", "0px")]
    [InlineData("fit-tolerance:2em", "fit-tolerance", "32px")]
    [InlineData("fit-tolerance:25%", "fit-tolerance", "25%")]
    [InlineData("fit-tolerance:calc(-1em + 10px)", "fit-tolerance", "0px")]
    [InlineData("flow-tolerance:10px", "fit-tolerance", "10px")]
    [InlineData("flow-tolerance:10px", "flow-tolerance", "10px")]
    [InlineData("fit-tolerance:7px;flow-tolerance:9px", "fit-tolerance", "9px")]
    [InlineData("fit-tolerance:-1px", "fit-tolerance", "normal")]
    [InlineData("fit-tolerance:auto", "fit-tolerance", "normal")]
    [InlineData("fit-tolerance:1px 2px", "fit-tolerance", "normal")]
    [InlineData("fit-tolerance:5px;fit-tolerance:1fr", "fit-tolerance", "5px")]
    [InlineData("grid-lanes-pack:dense", "grid-lanes-pack", "dense")]
    [InlineData("grid-lanes-pack:DENSE", "grid-lanes-pack", "dense")]
    [InlineData("grid-lanes-pack:dense reverse", "grid-lanes-pack", "normal")]
    [InlineData("grid-lanes-pack:normal dense", "grid-lanes-pack", "normal")]
    [InlineData("grid-lanes-direction:row", "grid-lanes-direction", "row")]
    [InlineData("grid-lanes-direction:column track-reverse fill-reverse", "grid-lanes-direction", "column fill-reverse track-reverse")]
    [InlineData("grid-lanes-direction:Row Track-Reverse", "grid-lanes-direction", "row track-reverse")]
    [InlineData("grid-lanes-direction:normal fill-reverse", "grid-lanes-direction", "normal")]
    [InlineData("grid-lanes-direction:row fill-reverse fill-reverse", "grid-lanes-direction", "normal")]
    [InlineData("grid-lanes-direction:fill-reverse", "grid-lanes-direction", "normal")]
    [InlineData("grid-lanes-direction:row;grid-lanes-direction:row-reverse", "grid-lanes-direction", "row")]
    [InlineData("grid-lanes-direction:row;grid-lanes-direction:inherit", "grid-lanes-direction", "normal")]
    [InlineData("grid-lanes-direction:row;grid-lanes-direction:initial", "grid-lanes-direction", "normal")]
    public void Property_values(string declarations, string property, string expected) =>
        Assert.Equal(expected, Computed("font-size:16px;" + declarations, property));

    [Fact]
    public void Values_with_var_are_substituted_and_checked_afterwards()
    {
        Assert.Equal("dense", Computed("--p:dense;grid-lanes-pack:var(--p)", "grid-lanes-pack"));
        Assert.Equal("normal", Computed("--p:sparse;grid-lanes-pack:var(--p)", "grid-lanes-pack"));
        Assert.Equal("4px", Computed("--t:4px;fit-tolerance:var(--t)", "fit-tolerance"));
    }

    [Fact]
    public void Supports_knows_the_properties_and_the_display_values()
    {
        Assert.True(SupportsCondition.Parse("(display: grid-lanes)").Evaluate());
        Assert.True(SupportsCondition.Parse("(display: inline-grid-lanes)").Evaluate());
        Assert.False(SupportsCondition.Parse("(display: grid-lanes list-item)").Evaluate());
        Assert.True(SupportsCondition.Parse("(grid-lanes-direction: row fill-reverse)").Evaluate());
        Assert.False(SupportsCondition.Parse("(grid-lanes-direction: row-reverse)").Evaluate());
        Assert.True(SupportsCondition.Parse("(fit-tolerance: 1em)").Evaluate());
        Assert.False(SupportsCondition.Parse("(fit-tolerance: -1em)").Evaluate());
        Assert.True(SupportsCondition.Parse("(grid-lanes: 10px 20px)").Evaluate());
        Assert.False(SupportsCondition.Parse("(grid-lanes: 10px 20px row-reverse)").Evaluate());
    }

    // ---- the grid-lanes shorthand (the grammar the web-platform-tests tentative tests exercise) ----

    [Theory]
    [InlineData("none", "none", "none", "none", "column")]
    [InlineData("10px", "10px", "none", "none", "column")]
    [InlineData("\"b a\" 20% 40% column", "20% 40%", "none", "\"b a\"", "column")]
    [InlineData("\"b b a\" 1fr 2fr 3fr row", "none", "1fr 2fr 3fr", "\"b\" \"b\" \"a\"", "row")]
    [InlineData("repeat(2, auto) row track-reverse fill-reverse", "none", "repeat(2, auto)", "none", "row fill-reverse track-reverse")]
    [InlineData("\"b a\" 20% 40% normal", "20% 40%", "none", "\"b a\"", "normal")]
    [InlineData("row fill-reverse 20% 40% \"b a\"", "none", "20% 40%", "\"b\" \"a\"", "row fill-reverse")]
    [InlineData("column track-reverse repeat(5, auto)", "repeat(5, auto)", "none", "none", "column track-reverse")]
    [InlineData("\"a b c\" row track-reverse 1fr 2fr 3fr", "none", "1fr 2fr 3fr", "\"a\" \"b\" \"c\"", "row track-reverse")]
    [InlineData("column fill-reverse \"a\" calc(10px)", "10px", "none", "\"a\"", "column fill-reverse")]
    [InlineData("minmax(10px, 20px) row", "none", "minmax(10px, 20px)", "none", "row")]
    [InlineData("column [line1] 1fr [line2] 2fr", "[line1] 1fr [line2] 2fr", "none", "none", "column")]
    [InlineData("row repeat(auto-fill, 100px)", "none", "repeat(auto-fill, 100px)", "none", "row")]
    [InlineData("fit-content(200px) \"area\" column", "fit-content(200px)", "none", "\"area\"", "column")]
    public void The_shorthand_sets_its_longhands(string value, string columns, string rows, string areas, string direction)
    {
        ComputedStyle s = StyleOf("<div id=x style='grid-lanes:" + value + "'></div>");
        Assert.Equal(columns, s.GetComputedValue("grid-template-columns"));
        Assert.Equal(rows, s.GetComputedValue("grid-template-rows"));
        Assert.Equal(areas, s.GetComputedValue("grid-template-areas"));
        Assert.Equal(direction, s.GetComputedValue("grid-lanes-direction"));
    }

    [Theory]
    [InlineData("\"a a\" 1fr row normal extra")]
    [InlineData("\"a a a\" \"b b b\" 1fr 1fr 1fr column normal")]
    [InlineData("row normal \"a a\" 1fr")]
    [InlineData("\"a a\" 1fr invalid normal")]
    [InlineData("10px reverse invalid")]
    [InlineData("fit-content(-10px)")]
    [InlineData("[one] 10px [two] [three]")]
    [InlineData("[auto] 1px")]
    [InlineData("20% 40% column, reverse")]
    [InlineData("none auto column-reverse reverse")]
    [InlineData("\"a a\" 1fr row normal fill-reverse")]
    [InlineData("\"a a\" 1fr normal track-reverse")]
    [InlineData("\"a a\" 1fr normal fill-reverse track-reverse")]
    [InlineData("repeat(auto-fill, 10px) row-reverse")]
    [InlineData("100px 100px column-reverse")]
    [InlineData("10px 20px \"a a\" \"b b\" row")]
    [InlineData("\"a\" \"b\" track-reverse fill-reverse row")]
    [InlineData("row")]
    [InlineData("none 10px")]
    [InlineData("10px minmax(1fr, 2fr)")]
    [InlineData("repeat(0, 10px)")]
    [InlineData("repeat(2)")]
    [InlineData("-10px")]
    public void Invalid_shorthand_values_are_dropped(string value)
    {
        Assert.False(DeclarationSupport.IsSupported("grid-lanes", CssTree.ParseComponentValueList(value).Values));
        ComputedStyle s = StyleOf("<div id=x style='grid-template-columns:5px;grid-lanes:" + value + "'></div>");
        Assert.Equal("5px", s.GetComputedValue("grid-template-columns"));
        Assert.Equal("normal", s.GetComputedValue("grid-lanes-direction"));
    }

    [Theory]
    [InlineData("column fill-reverse \"a\" calc(10px)", "\"a\" 10px column fill-reverse")]
    [InlineData("minmax(calc(30% + 5px), 200px)", "minmax(calc(30% + 5px), 200px) column")]
    [InlineData("1px 2px", "1px 2px column")]
    [InlineData("\"a b\" 10px 20px row", "\"a b\" 10px 20px row")]
    [InlineData("row 10px 20px \"a b\"", "\"a b\" 10px 20px row")]
    [InlineData("none", "none")]
    [InlineData("\"a b c\" row track-reverse 1fr 2fr 3fr", "\"a b c\" 1fr 2fr 3fr row track-reverse")]
    [InlineData("10px normal", "10px normal")]
    public void The_shorthand_serializes_from_its_longhands(string value, string expected) =>
        Assert.Equal(expected, StyleOf("<div id=x style='grid-lanes:" + value + "'></div>").GetComputedValue("grid-lanes"));

    [Fact]
    public void The_shorthand_serializes_as_empty_when_the_longhands_cannot_form_one_value()
    {
        Assert.Equal(string.Empty, StyleOf("<div id=x style='grid-lanes:10px;grid-template-rows:5px'></div>").GetComputedValue("grid-lanes"));
    }

    [Fact]
    public void The_shorthand_and_its_important_flag_and_css_wide_keywords()
    {
        ComputedStyle s = StyleOf("<style>#x{grid-lanes:\"test\" max-content row !important}</style><div id=x></div>");
        Assert.Equal("\"test\" max-content row", s.GetComputedValue("grid-lanes"));
        ComputedStyle k = StyleOf("<div id=x style='grid-template-columns:5px;grid-lanes:initial'></div>");
        Assert.Equal("none", k.GetComputedValue("grid-template-columns"));
        Assert.Equal("normal", k.GetComputedValue("grid-lanes-direction"));
    }

    [Fact]
    public void The_shorthand_with_var_is_expanded_after_substitution()
    {
        ComputedStyle s = StyleOf("<div id=x style='--tracks:10px 20px;grid-lanes:var(--tracks) row'></div>");
        Assert.Equal("10px 20px", s.GetComputedValue("grid-template-rows"));
        Assert.Equal("row", s.GetComputedValue("grid-lanes-direction"));
    }
}
