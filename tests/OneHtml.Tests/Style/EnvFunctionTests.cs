using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>env()</c> (CSS Environment Variables 1 section 3) in any property, typed or not. Expectations are what Chrome for Testing 156.0.8078.47 returned from
/// <c>getComputedStyle</c> for the same declarations: the safe-area and keyboard insets are <c>0px</c>, every other name falls back, names are case-sensitive and
/// a name with the wrong number of indices is unknown.
/// </summary>
public class EnvFunctionTests
{
    private static string Computed(string declarations, string property)
    {
        DocumentStyles s = CascadeTests.Styles("<div id=a style='" + declarations + "'>x</div>");
        return s.GetStyle(s.Document.GetElementById("a")).GetComputedValue(property);
    }

    [Theory]
    [InlineData("margin-top:env(safe-area-inset-top)", "margin-top", "0px")]
    [InlineData("margin-top:env(safe-area-inset-top, 7px)", "margin-top", "0px")]
    [InlineData("margin-top:env(nope, 7px)", "margin-top", "7px")]
    [InlineData("padding-left:calc(env(safe-area-inset-left) + 3px)", "padding-left", "3px")]
    [InlineData("padding-top:env(keyboard-inset-top, 9px)", "padding-top", "0px")]
    [InlineData("padding-top:env(safe-area-max-inset-top, 9px)", "padding-top", "0px")]
    [InlineData("padding-top:env(keyboard-inset-width, 9px)", "padding-top", "0px")]
    [InlineData("padding-top:env(titlebar-area-x, 9px)", "padding-top", "9px")]
    [InlineData("padding-top:env(viewport-segment-width 0 0, 9px)", "padding-top", "9px")]
    [InlineData("padding-top:env(safe-area-inset-top 0, 9px)", "padding-top", "9px")]
    [InlineData("padding-top:env(SAFE-AREA-INSET-TOP, 9px)", "padding-top", "9px")]
    [InlineData("padding-top:env(--custom, 5px)", "padding-top", "5px")]
    [InlineData("padding-top:env(nope, env(safe-area-inset-top, 3px))", "padding-top", "0px")]
    [InlineData("padding-top:env(nope, env(nope2, 3px))", "padding-top", "3px")]
    [InlineData("font-size:calc(10px * env(preferred-text-scale, 2))", "font-size", "10px")]
    [InlineData("padding-top:5px;padding-top:env(nope,)", "padding-top", "0px")]
    [InlineData("color:env(nope, red)", "color", "rgb(255, 0, 0)")]
    [InlineData("margin:env(safe-area-inset-top) env(nope, 2px)", "margin-left", "2px")]
    [InlineData("margin:env(safe-area-inset-top) env(nope, 2px)", "margin-top", "0px")]
    [InlineData("--x:env(safe-area-inset-top, 4px);padding-top:var(--x)", "padding-top", "0px")]
    [InlineData("--x:env(nope, 4px);padding-top:var(--x)", "padding-top", "4px")]
    public void Substitutes_a_known_variable_or_the_fallback(string declarations, string property, string expected)
    {
        Assert.Equal(expected, Computed(declarations, property));
    }

    [Theory]
    [InlineData("padding-top:5px;padding-top:env(nope)", "0px")]
    [InlineData("padding-top:5px;padding-top:env(safe-area-inset-top 0)", "0px")]
    public void An_unknown_name_without_a_fallback_is_invalid_at_computed_value_time(string declarations, string expected)
    {
        Assert.Equal(expected, Computed(declarations, "padding-top"));
    }

    [Theory]
    [InlineData("padding-top:5px;padding-top:env()")]
    [InlineData("padding-top:5px;padding-top:env(1px)")]
    [InlineData("padding-top:5px;padding-top:env(a -1)")]
    [InlineData("padding-top:5px;padding-top:env(a 1.5)")]
    [InlineData("padding-top:5px;padding-top:env(a b)")]
    public void A_malformed_env_function_drops_the_declaration_at_parse_time(string declarations)
    {
        Assert.Equal("5px", Computed(declarations, "padding-top"));
    }

    [Fact]
    public void An_env_function_in_an_untyped_property_is_substituted()
    {
        Assert.Equal("0px", Computed("column-gap:env(safe-area-inset-left)", "column-gap"));
        Assert.Equal("none", Computed("border-top:1px solid env(nope)", "border-top-style"));
    }
}
