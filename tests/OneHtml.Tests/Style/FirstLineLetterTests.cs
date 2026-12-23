using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The styles of <c>::first-line</c> and <c>::first-letter</c> (CSS Pseudo-Elements 4 sections 2.1 and 2.2): only the properties that apply to them are kept.</summary>
public class FirstLineLetterTests
{
    private const string Page =
        "<!doctype html><style>" +
        "p::first-line{color:red;font-weight:bold;margin-left:10px;width:50px;background-color:yellow;--x:1}" +
        "p::first-letter{color:blue;margin-left:3px;float:left;width:5px;font-size:2em;border-top-width:1px;border-top-style:solid}" +
        "#plain{color:green}</style><p id=a>First line</p><p id=plain>No rule here</p><div id=d>text</div>";

    private static Document Doc() => Document.Parse(Encoding.UTF8.GetBytes(Page));

    [Fact]
    public void First_line_keeps_the_properties_that_apply_to_a_line()
    {
        Document doc = Doc();
        DocumentStyles st = DocumentStyles.Create(doc);
        ComputedStyle line = st.GetPseudoStyle(doc.GetElementById("a"), PseudoElementKind.FirstLine)!;
        Assert.Equal("red", line.GetPropertyValue("color"));
        Assert.Equal("bold", line.GetPropertyValue("font-weight"));
        Assert.Equal("yellow", line.GetPropertyValue("background-color"));
        Assert.NotEqual("10px", line.GetPropertyValue("margin-left")); // a line takes no margin
        Assert.NotEqual("50px", line.GetPropertyValue("width"));
    }

    [Fact]
    public void First_letter_also_takes_margins_borders_and_float()
    {
        Document doc = Doc();
        DocumentStyles st = DocumentStyles.Create(doc);
        ComputedStyle letter = st.GetPseudoStyle(doc.GetElementById("a"), PseudoElementKind.FirstLetter)!;
        Assert.Equal("blue", letter.GetPropertyValue("color"));
        Assert.Equal("3px", letter.GetPropertyValue("margin-left"));
        Assert.Equal("left", letter.GetPropertyValue("float"));
        Assert.Equal("solid", letter.GetPropertyValue("border-top-style"));
        Assert.NotEqual("5px", letter.GetPropertyValue("width"));
    }

    [Fact]
    public void An_element_with_no_rule_has_no_style_for_the_part_and_live_styles_agree()
    {
        Document doc = Doc();
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.NotNull(st.GetPseudoStyle(doc.GetElementById("plain"), PseudoElementKind.FirstLine)); // the p rule matches every paragraph
        Assert.Null(st.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.FirstLine));
        Assert.Null(st.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.FirstLetter));
        LiveDocumentStyles live = LiveDocumentStyles.Create(st);
        ComputedStyle a = st.GetPseudoStyle(doc.GetElementById("a"), PseudoElementKind.FirstLine)!;
        ComputedStyle b = live.GetPseudoStyle(doc.GetElementById("a"), PseudoElementKind.FirstLine)!;
        Assert.Null(a.FirstComputedDifference(b));
    }
}
