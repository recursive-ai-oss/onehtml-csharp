using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Elements whose values are adjusted at computed-value time, alike and under one parent style, are given one style object.</summary>
public sealed class AdjustedValueSharingTests
{
    [Theory]
    // Positioned elements inside SVG are blockified in the cascade itself.
    [InlineData("svg", "position:absolute", "display", "block")]
    [InlineData("svg", "position:fixed;display:inline-flex", "display", "flex")]
    [InlineData("svg", "position:absolute;display:table-cell", "display", "block")]
    // HTML elements are blockified when their display is read.
    [InlineData("div", "float:left", "float", "left")]
    [InlineData("div", "position:absolute", "position", "absolute")]
    // attr() that gives a CSS-wide keyword.
    [InlineData("div", "color:attr(data-k type(*))", "color", null)]
    [InlineData("div", "width:attr(data-r type(*))", "width", null)]
    [InlineData("div", "--c:attr(data-k type(*));margin-left:1px", "margin-left", "1px")]
    public void AlikeElementsShareOneStyle(string container, string declarations, string property, string? expected)
    {
        string child = container == "svg" ? "g" : "span";
        string one = "<" + child + " data-k=initial data-r=revert></" + child + ">";
        Document doc = Document.Parse("<!doctype html><style>" + container + " > * {" + declarations + "}</style><" + container + ">" + one + one + "</" + container + ">");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node first = doc.Root.QuerySelector(container + " > " + child);
        ComputedStyle a = styles.GetStyle(first);
        ComputedStyle b = styles.GetStyle(first.NextSibling);
        Assert.Same(a, b);
        if (expected is not null)
        {
            Assert.Equal(expected, a.GetValue(property)!.Text);
        }
    }
}
