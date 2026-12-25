using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Selectors taken over from an earlier sheet mean what the new sheet would read, and finding them writes none out.</summary>
public class PreludeReuseTests
{
    [Theory]
    [InlineData("svg|a { fill: red }")]
    [InlineData("svg|a {}")]
    public void A_prelude_of_an_import_with_other_namespaces_is_read_again(string imported)
    {
        const string Sheet = "@import 'b.css'; @namespace svg url(http://www.w3.org/2000/svg); p { color: red }";
        var source = new StyleSourceOptions
        {
            BaseUrl = "https://example.test/",
            Resolver = _ => new StylesheetResource(Encoding.UTF8.GetBytes(imported)),
        };
        MutableDocument d = MutableDocument.Parse("<!doctype html><style>" + Sheet + "</style><svg><a></a></svg>");
        WorkingSnapshot from = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(from.Document, null, d.CreateStyleSourceOptions(from, source));
        styles.ComputeAll();

        d.DocumentElement.FirstChild.FirstChild.SetTextContent(Sheet + " svg|a { color: rgb(0, 128, 0) }");
        DocumentCommit commit = d.Commit();
        styles = styles.Restyle(commit).Styles;

        Document after = commit.Snapshot.Document;
        Assert.Equal("rgb(0, 128, 0)", styles.GetStyle(after.DocumentElement.QuerySelector("a")).GetPropertyValue("color"));
    }

    [Fact]
    public void Looking_for_has_slotted_writes_no_selector_out()
    {
        DocumentStyles styles = Styles(
            ".a > b { top: 0 } :is(.c, slot:has-slotted) p { top: 0 } slot:not(:has-slotted(i)) { top: 0 } .has-slotted { top: 0 }");
        Invalidation found = styles.Database.HasSlotted;

        Assert.Equal(2, found.Selectors.Count);
        Assert.All(styles.Database.Rules, r => Assert.True(r.Origin == StyleOrigin.UserAgent || !r.Selectors!.HasText));
    }

    [Fact]
    public void Comparing_rule_lists_writes_no_selector_out()
    {
        DocumentStyles before = Styles(".a { top: 0 } .b > i:nth-child(2) { top: 0 } .c { top: 0 }");
        DocumentStyles after = Styles(".x { top: 0 } .b > i:nth-child(2) { top: 0 } .y { top: 0 }");

        RuleChanges changes = RuleChanges.Between(before.Database.Rules, after.Database.Rules);

        Assert.Equal((2, 2), (changes.Removed.Count, changes.Added.Count));
        Assert.All([.. changes.Removed, .. changes.Added], r => Assert.False(r.Selectors!.HasText));
    }

    private static DocumentStyles Styles(string css) =>
        DocumentStyles.Create(Document.Parse("<!doctype html><style>" + css + "</style><p></p>"), null, new StyleSourceOptions { IncludeUserAgentSheet = false });
}
