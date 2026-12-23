using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>One parsed selector can serve several trees of a document; what is cached for a <c>:has()</c> argument must hold for each.</summary>
public class SharedHasSelectorTests
{
    [Fact]
    public void A_has_rule_of_a_sheet_used_by_several_trees_matches_in_every_one()
    {
        const string Tree = "<p><a class=x></a></p>";
        Document document = Document.Parse(
            "<!doctype html><link rel=stylesheet href=a.css>" + Tree
            + "<div><template shadowrootmode=open><link rel=stylesheet href=a.css>" + Tree + "</template></div>"
            + "<div><template shadowrootmode=open><link rel=stylesheet href=a.css>" + Tree + "</template></div>");
        var options = new StyleSourceOptions { BaseUrl = "https://example.test/", Resolver = _ => new StylesheetResource("p:has(.x){color:red}") };
        DocumentStyles styles = DocumentStyles.Create(document, null, options);

        Node[] trees = [document.DocumentElement, .. document.DocumentElement.QuerySelectorAll("div").Select(d => d.ShadowRoot)];
        foreach (Node tree in trees)
        {
            Assert.Equal("red", styles.GetStyle(tree.QuerySelector("p")).GetPropertyValue("color"));
        }
    }
}
