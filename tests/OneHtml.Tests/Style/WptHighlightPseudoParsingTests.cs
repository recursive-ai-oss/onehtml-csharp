using System;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The selector cases of web-platform-tests <c>css/css-highlight-api/highlight-pseudo-parsing.html</c> (pinned commit ffc4686d117de150daf1287809302e3edea82dc6),
/// written out as a plain test: <c>test_valid_selector(s)</c> parses and serializes to <c>s</c> (or to the second argument), <c>test_invalid_selector(s)</c> throws.
/// </summary>
public class WptHighlightPseudoParsingTests
{
    [Theory]
    [InlineData("::highlight(foo)", "::highlight(foo)")]
    [InlineData(".a::highlight(foo)", ".a::highlight(foo)")]
    [InlineData("div ::highlight(foo)", "div ::highlight(foo)")]
    [InlineData("::part(my-part)::highlight(foo)", "::part(my-part)::highlight(foo)")]
    [InlineData("::highlight(multi\\ word)", "::highlight(multi\\ word)")]
    [InlineData("::highlight(\\31\\32\\33)", "::highlight(\\31 23)")]
    [InlineData("::highlight(\\*)", "::highlight(\\*)")]
    [InlineData("div::highlight(\\*)", "div::highlight(\\*)")]
    [InlineData(":root::highlight(\\*)", ":root::highlight(\\*)")]
    public void Valid_selectors_serialize_as_expected(string input, string expected)
    {
        Assert.Equal(expected, SelectorList.Parse(input).ToString());
    }

    [Theory]
    [InlineData("::highlight")]
    [InlineData("::before::highlight(foo)")]
    [InlineData("::highlight(foo).a")]
    [InlineData("::highlight(foo) div")]
    [InlineData("::highlight(foo)::after")]
    [InlineData("::highlight(foo):hover")]
    [InlineData(":not(::highlight(foo))")]
    public void Invalid_selectors_are_rejected(string input)
    {
        Assert.Throws<SelectorSyntaxException>(() => SelectorList.Parse(input));
    }

    [Fact]
    public void Computed_colours_of_two_highlights_on_one_element_as_in_highlight_pseudo_computed()
    {
        // css/css-highlight-api/highlight-pseudo-computed.html: getComputedStyle(target, "::highlight(foo)") and "::highlight(bar)".
        Document doc = Document.Parse("<style>#target::highlight(foo){background-color:green;color:lime} #target::highlight(bar){background-color:cyan;color:fuchsia}</style><div id=target></div>");
        RecursiveAI.OneHtml.Css.DocumentStyles st = RecursiveAI.OneHtml.Css.DocumentStyles.Create(doc);
        RecursiveAI.OneHtml.Css.ComputedStyle foo = st.GetHighlightStyle(doc.GetElementById("target"), "foo");
        Assert.Equal("rgb(0, 128, 0)", foo.GetComputedValue("background-color"));
        Assert.Equal("rgb(0, 255, 0)", foo.GetComputedValue("color"));
        RecursiveAI.OneHtml.Css.ComputedStyle bar = st.GetHighlightStyle(doc.GetElementById("target"), "bar");
        Assert.Equal("rgb(0, 255, 255)", bar.GetComputedValue("background-color"));
        Assert.Equal("rgb(255, 0, 255)", bar.GetComputedValue("color"));
    }
}
