using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Which alignment values the cascade keeps and which it drops at parse time. <c>anchor-center</c> belongs to the <c>*-self</c>
/// properties only (CSS Anchor Positioning 1 §3.3); the other alignment properties must drop it, and every keyword their grammars
/// list must still be kept.
/// </summary>
public class ValueAcceptanceTests
{
    private static string Computed(string decl, string property)
    {
        DocumentStyles styles = CascadeTests.Styles("<!doctype html><div id=x style=\"" + decl + "\">");
        return styles.GetStyle(styles.Document.GetElementById("x")).GetComputedValue(property).Trim();
    }

    [Theory]
    [InlineData("align-self:anchor-center", "align-self")]
    [InlineData("justify-self:anchor-center", "justify-self")]
    [InlineData("align-self:safe center", "align-self")]
    [InlineData("justify-self:unsafe left", "justify-self")]
    [InlineData("align-self:first baseline", "align-self")]
    [InlineData("justify-self:stretch", "justify-self")]
    [InlineData("align-items:last baseline", "align-items")]
    [InlineData("align-items:safe self-end", "align-items")]
    [InlineData("justify-items:legacy", "justify-items")]
    [InlineData("justify-items:legacy right", "justify-items")]
    [InlineData("justify-items:right legacy", "justify-items")]
    [InlineData("justify-items:unsafe right", "justify-items")]
    [InlineData("align-content:space-between", "align-content")]
    [InlineData("align-content:safe flex-end", "align-content")]
    [InlineData("justify-content:space-evenly", "justify-content")]
    [InlineData("justify-content:unsafe left", "justify-content")]
    [InlineData("align-content:last baseline", "align-content")]
    [InlineData("align-self:flex-end", "align-self")]
    [InlineData("align-self:safe flow-start", "align-self")]
    [InlineData("align-items:unsafe normal", "align-items")]
    [InlineData("justify-items:safe normal", "justify-items")]
    public void Valid_alignment_values_are_kept(string decl, string property)
    {
        // An earlier valid declaration survives when the later one is dropped, so a changed value shows the later one was kept.
        Assert.NotEqual("end", Computed(property + ":end;" + decl, property));
    }

    [Theory]
    [InlineData("align-items:anchor-center", "align-items", "normal")]
    [InlineData("justify-items:anchor-center", "justify-items", "legacy")]
    [InlineData("align-content:anchor-center", "align-content", "normal")]
    [InlineData("justify-content:anchor-center", "justify-content", "normal")]
    [InlineData("align-self:safe anchor-center", "align-self", "auto")]
    [InlineData("justify-self:anchor-center center", "justify-self", "auto")]
    [InlineData("align-items:left", "align-items", "normal")]
    [InlineData("justify-items:legacy legacy", "justify-items", "legacy")]
    public void Alignment_values_of_another_property_are_dropped(string decl, string property, string initial)
    {
        Assert.Equal(initial, Computed(decl, property));
    }

    [Theory]
    [InlineData("page:foo-bar", "page", "foo-bar")]
    [InlineData("page:\"x\"", "page", "auto")]
    [InlineData("page:auto", "page", "auto")]
    public void Page_takes_an_identifier(string decl, string property, string expected)
    {
        Assert.Equal(expected, Computed(decl, property));
    }
}
