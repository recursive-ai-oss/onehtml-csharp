using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// place-content, place-items, place-self, columns, grid-area, grid-row, grid-column, font-variant, font-synthesis and the system-font form of
/// font expand to their longhands, read back as the shorthand, and take CSS-wide keywords and <c>var()</c>.
/// </summary>
public class PlacementShorthandTests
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
    [InlineData("place-content", "normal", "normal", "normal")]
    [InlineData("place-content", "first baseline", "baseline", "start")]
    [InlineData("place-content", "last baseline flex-start", "last baseline", "flex-start")]
    [InlineData("place-content", "space-around", "space-around", "space-around")]
    [InlineData("place-content", "space-evenly unsafe end", "space-evenly", "unsafe end")]
    [InlineData("place-content", "normal right", "normal", "right")]
    [InlineData("place-items", "first baseline", "baseline", "baseline")]
    [InlineData("place-items", "stretch right legacy", "stretch", "legacy right")]
    [InlineData("place-items", "safe normal unsafe normal", "safe normal", "unsafe normal")]
    [InlineData("place-self", "unsafe self-start stretch", "unsafe self-start", "stretch")]
    [InlineData("place-self", "anchor-center", "anchor-center", "anchor-center")]
    public void Place_shorthands_split_into_two_longhands(string shorthand, string value, string first, string second)
    {
        string[] names = shorthand switch
        {
            "place-content" => ["align-content", "justify-content"],
            "place-items" => ["align-items", "justify-items"],
            _ => ["align-self", "justify-self"],
        };
        Assert.Equal(first, Longhand(shorthand, value, names[0]));
        Assert.Equal(second, Longhand(shorthand, value, names[1]));
    }

    [Theory]
    [InlineData("place-content", "auto")]
    [InlineData("place-content", "left")]
    [InlineData("place-content", "first baseline first baseline")]
    [InlineData("place-content", "normal flex-start baseline")]
    [InlineData("place-items", "legacy")]
    [InlineData("place-self", "stretch stretch stretch")]
    [InlineData("columns", "10px 20px")]
    [InlineData("columns", "0 7px")]
    [InlineData("columns", "auto auto auto")]
    [InlineData("columns", "/ 10px")]
    [InlineData("grid-row", "1 / 2 / 3")]
    [InlineData("grid-row", "5 8")]
    [InlineData("grid-column", "span")]
    [InlineData("grid-column", "0 / 6")]
    [InlineData("grid-area", "auto / initial")]
    [InlineData("grid-area", "auto / auto / auto / auto / auto")]
    [InlineData("font-variant", "normal small-caps")]
    [InlineData("font-variant", "common-ligatures no-common-ligatures")]
    [InlineData("font-synthesis", "none weight")]
    [InlineData("font-synthesis", "weight weight")]
    public void Invalid_values_are_refused(string shorthand, string value) => Assert.True(Invalid(shorthand, value));

    [Theory]
    [InlineData("10px", "10px", "auto", "auto")]
    [InlineData("3", "auto", "3", "auto")]
    [InlineData("auto 2", "auto", "2", "auto")]
    [InlineData("2 10px / 5em", "10px", "2", "5em")]
    [InlineData("auto / 50px", "auto", "auto", "50px")]
    public void Columns_sets_width_count_and_height(string value, string width, string count, string height)
    {
        Assert.Equal(width == "auto" ? "initial" : width, Longhand("columns", value, "column-width"));
        Assert.Equal(count == "auto" ? "initial" : count, Longhand("columns", value, "column-count"));
        Assert.Equal(height == "auto" ? "initial" : height, Longhand("columns", value, "column-height"));
    }

    [Theory]
    [InlineData("grid-area", "i", "i", "i", "i", "i")]
    [InlineData("grid-area", "1", "1", "auto", "auto", "auto")]
    [InlineData("grid-area", "1 / i", "1", "i", "auto", "i")]
    [InlineData("grid-area", "a / b / c / d", "a", "b", "c", "d")]
    [InlineData("grid-area", "span 1 i / 2 SpAn j / auto", "span i", "span 2 j", "auto", "auto")]
    [InlineData("grid-area", "+90 -a-", "90 -a-", "auto", "auto", "auto")]
    public void Grid_area_fills_omitted_lines(string shorthand, string value, string rowStart, string columnStart, string rowEnd, string columnEnd)
    {
        Assert.Equal(rowStart, Longhand(shorthand, value, "grid-row-start"));
        Assert.Equal(columnStart, Longhand(shorthand, value, "grid-column-start"));
        Assert.Equal(rowEnd, Longhand(shorthand, value, "grid-row-end"));
        Assert.Equal(columnEnd, Longhand(shorthand, value, "grid-column-end"));
    }

    [Theory]
    [InlineData("grid-row", "i", "i", "i")]
    [InlineData("grid-row", "2 j / span 3 k", "2 j", "span 3 k")]
    [InlineData("grid-column", "1 / auto", "1", "auto")]
    public void Grid_row_and_column_set_start_and_end(string shorthand, string value, string start, string end)
    {
        string axis = shorthand == "grid-row" ? "row" : "column";
        Assert.Equal(start, Longhand(shorthand, value, "grid-" + axis + "-start"));
        Assert.Equal(end, Longhand(shorthand, value, "grid-" + axis + "-end"));
    }

    [Fact]
    public void Font_variant_distributes_keywords_and_resets_the_rest()
    {
        Assert.Equal("no-common-ligatures", Longhand("font-variant", "no-common-ligatures small-caps", "font-variant-ligatures"));
        Assert.Equal("small-caps", Longhand("font-variant", "no-common-ligatures small-caps", "font-variant-caps"));
        Assert.Equal("normal", Longhand("font-variant", "no-common-ligatures small-caps", "font-variant-numeric"));
        Assert.Equal("stylistic(a) historical-forms", Longhand("font-variant", "stylistic(a) historical-forms", "font-variant-alternates"));
        Assert.Equal("none", Longhand("font-variant", "none", "font-variant-ligatures"));
        Assert.Equal("normal", Longhand("font-variant", "none", "font-variant-caps"));
        Assert.Equal("super", Longhand("font-variant", "super emoji", "font-variant-position"));
        Assert.Equal("emoji", Longhand("font-variant", "super emoji", "font-variant-emoji"));
    }

    [Fact]
    public void Font_synthesis_lists_the_kinds_it_allows()
    {
        Assert.Equal("auto", Longhand("font-synthesis", "weight position", "font-synthesis-weight"));
        Assert.Equal("none", Longhand("font-synthesis", "weight position", "font-synthesis-style"));
        Assert.Equal("auto", Longhand("font-synthesis", "weight position", "font-synthesis-position"));
        Assert.Equal("none", Longhand("font-synthesis", "none", "font-synthesis-small-caps"));
    }

    [Fact]
    public void Css_wide_keywords_reach_every_longhand_and_var_waits_for_substitution()
    {
        foreach (string name in new[] { "place-content", "place-items", "place-self", "columns", "grid-area", "grid-row", "grid-column", "font-variant", "font-synthesis" })
        {
            ShorthandExpansion inherit = Shorthands.Expand(name, CssTree.ParseComponentValueList("inherit").Values);
            Assert.Equal(ShorthandStatus.Expanded, inherit.Status);
            Assert.All(inherit.Longhands, l => Assert.Equal(CssWideKeyword.Inherit, l.Keyword));
            ShorthandExpansion pending = Shorthands.Expand(name, CssTree.ParseComponentValueList("var(--x)").Values);
            Assert.Equal(ShorthandStatus.PendingSubstitution, pending.Status);
            Assert.Equal(inherit.Longhands.Select(l => l.Name), pending.Longhands.Select(l => l.Name));
        }

        Assert.Contains(Shorthands.Expand("font-synthesis", CssTree.ParseComponentValueList("unset").Values).Longhands, l => l.Name == "font-synthesis-position");
    }

    [Fact]
    public void The_cascade_applies_the_longhands_and_reads_the_shorthand_back()
    {
        ComputedStyle s = Style("place-items: first baseline stretch; place-content: last baseline; grid-area: a / b; columns: 3 12px; font-synthesis: weight style; font-variant: small-caps");
        Assert.Equal("baseline", s.GetPropertyValue("align-items"));
        Assert.Equal("stretch", s.GetPropertyValue("justify-items"));
        Assert.Equal("baseline stretch", s.GetPropertyValue("place-items"));
        Assert.Equal("last baseline start", s.GetPropertyValue("place-content"));
        Assert.Equal("a", s.GetPropertyValue("grid-row-start"));
        Assert.Equal("b", s.GetPropertyValue("grid-column-start"));
        Assert.Equal("a / b", s.GetPropertyValue("grid-area"));
        Assert.Equal("12px", s.GetPropertyValue("column-width"));
        Assert.Equal("3", s.GetPropertyValue("column-count"));
        Assert.Equal("12px 3", s.GetPropertyValue("columns"));
        Assert.Equal("none", s.GetPropertyValue("font-synthesis-small-caps"));
        Assert.Equal("weight style", s.GetPropertyValue("font-synthesis"));
        Assert.Equal("small-caps", s.GetPropertyValue("font-variant-caps"));
        Assert.Equal("small-caps", s.GetPropertyValue("font-variant"));
    }

    [Fact]
    public void A_later_longhand_overrides_part_of_a_placement_shorthand_and_var_substitutes()
    {
        ComputedStyle s = Style("--p: center end; place-self: var(--p); align-self: start");
        Assert.Equal("start", s.GetPropertyValue("align-self"));
        Assert.Equal("end", s.GetPropertyValue("justify-self"));
        Assert.Equal("center", Style("--p: center end; place-self: var(--p)").GetPropertyValue("align-self"));
    }

    [Theory]
    [InlineData("caption")]
    [InlineData("icon")]
    [InlineData("menu")]
    [InlineData("message-box")]
    [InlineData("small-caption")]
    [InlineData("status-bar")]
    public void System_fonts_set_every_font_longhand(string keyword)
    {
        ComputedStyle s = Style("font: italic bold 20px/2 serif; font: " + keyword);
        Assert.Equal("normal", s.GetPropertyValue("font-style"));
        Assert.Equal("normal", s.GetPropertyValue("font-weight") == "400" ? "normal" : s.GetPropertyValue("font-weight"));
        Assert.Equal("16px", s.GetPropertyValue("font-size"));
        Assert.Equal("normal", s.GetPropertyValue("line-height"));
        Assert.Equal("Arial", s.GetComputedValue("font-family"));
    }

    [Fact]
    public void System_font_family_is_the_platforms_not_the_contexts_default()
    {
        DocumentStyles s = DocumentStyles.Create(Document.Parse("<style>#t{font: menu}</style><div id=t></div>"), new StyleContext { DefaultFontFamily = "Cantarell" });
        // The system font is what the platform names (Arial on Linux in Chrome), not the default font of ordinary text.
        Assert.Equal("Arial", s.GetStyle(s.Document.GetElementById("t")).GetComputedValue("font-family"));
    }
}
