using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>An attribute of a sheet element that says nothing about its sheet changes no sheet, so no rule is gathered again.</summary>
public sealed class SheetElementAttributeTests
{
    private const string Page = "<!doctype html><base href=\"https://example.test/\"><link rel=stylesheet href=a.css><style>[data-x] + p { color: red }</style><body><style>b {}</style><p>x";

    [Theory]
    [InlineData("link", "data-rspack-loading")]
    [InlineData("link", "class")]
    [InlineData("link", "id")]
    [InlineData("style", "data-x")]
    [InlineData("style", "class")]
    [InlineData("base", "target")]
    public void An_attribute_the_sheet_does_not_depend_on_is_no_sheet_change(string element, string attribute)
    {
        MutableDocument page = MutableDocument.Parse(Page);
        page.Commit();
        page.Root.QuerySelector(element).SetAttribute(attribute, "1");
        Assert.Equal(StyleImpact.Attributes, page.Commit().Changes.Impact);
        page.Root.QuerySelector(element).RemoveAttribute(attribute);
        Assert.Equal(StyleImpact.Attributes, page.Commit().Changes.Impact);
    }

    [Theory]
    [InlineData("link", "rel")]
    [InlineData("link", "href")]
    [InlineData("link", "media")]
    [InlineData("link", "type")]
    [InlineData("link", "disabled")]
    [InlineData("link", "title")]
    [InlineData("link", "charset")]
    [InlineData("link", "crossorigin")]
    [InlineData("style", "media")]
    [InlineData("style", "type")]
    [InlineData("base", "href")]
    public void An_attribute_the_sheet_depends_on_is_a_sheet_change(string element, string attribute)
    {
        MutableDocument page = MutableDocument.Parse(Page);
        page.Commit();
        page.Root.QuerySelector(element).SetAttribute(attribute, "other");
        Assert.Equal(StyleImpact.Attributes | StyleImpact.StyleSheets, page.Commit().Changes.Impact);
    }

    [Fact]
    public void A_selector_that_reads_the_attribute_still_restyles()
    {
        MutableDocument page = MutableDocument.Parse("<!doctype html><style>[data-x] + p { color: red }</style><body><style>b {}</style><p>x");
        WorkingSnapshot snapshot = page.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, page.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        RuleDatabase rules = styles.Database;

        page.Root.QuerySelector("body").FirstChild.SetAttribute("data-x", "1");
        RestyleResult result = styles.Restyle(page.Commit());

        Assert.False(result.FullRecompute);
        Assert.Same(rules, result.Styles.Database);
        Node p = result.Styles.Document.Root.QuerySelector("p");
        Assert.Equal("red", result.Styles.GetStyle(p).GetPropertyValue("color"));
    }
}
