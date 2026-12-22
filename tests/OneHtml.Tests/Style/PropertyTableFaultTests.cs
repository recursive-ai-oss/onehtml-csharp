using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public class PropertyTableFaultTests
{
    [Theory]
    [InlineData("stop-color", "black")]
    [InlineData("stop-opacity", "1")]
    [InlineData("column-width", "auto")]
    public void A_property_without_a_definition_table_has_its_initial_value_and_does_not_inherit(string name, string initial)
    {
        Document doc = Document.Parse("<!DOCTYPE html><div style='stop-color:red;stop-opacity:0.5;column-width:9px'><p id=p>x</p></div>");
        ComputedStyle style = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("p"));
        Assert.Equal(initial, style.GetPropertyValue(name));
    }

    [Fact]
    public void A_placeholder_of_a_draft_is_not_a_property() => Assert.DoesNotContain(PropertyTable.All, p => p.Name == "background-tbd");

    [Theory]
    [InlineData("<button id=x>b</button>", "buttontext")]
    [InlineData("<input id=x type=submit>", "buttontext")]
    [InlineData("<input id=x>", "fieldtext")]
    [InlineData("<textarea id=x></textarea>", "fieldtext")]
    [InlineData("<select id=x></select>", "fieldtext")]
    [InlineData("<input id=x type=file>", "red")]
    public void The_text_of_a_control_has_its_system_color(string control, string color)
    {
        Document doc = Document.Parse("<!DOCTYPE html><div style=color:red>" + control + "</div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal(color, styles.GetStyle(doc.GetElementById("x")).GetPropertyValue("color"), ignoreCase: true);
    }
}
