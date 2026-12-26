using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A sheet that a script adds or removes costs what it changes, and the styles are those of a fresh computation.</summary>
public class SheetRestyleWorkTests
{
    private const int Items = 300;

    private static string Page(string rules) =>
        "<!DOCTYPE html><style>" + rules + "</style><style></style><body>" + string.Concat(Enumerable.Range(0, Items).Select(i => "<div class=row><b>" + i + "</b></div>"));

    // Restyles after the second sheet's text changes, compares every element with a fresh computation, and returns how many were cascaded
    // from nothing.
    private static (int FromNothing, RestyleResult Result) Change(MutableDocument doc, ref DocumentStyles styles, string sheet)
    {
        doc.DocumentElement.FirstChild.FirstChild.NextSibling.SetTextContent(sheet);
        DocumentCommit commit = doc.Commit();
        int before = RestyleWork.FromNothing;
        RestyleResult result = styles.Restyle(commit);
        int fromNothing = RestyleWork.FromNothing - before;
        Assert.False(result.FullRecompute, result.Reason.ToString());
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            ComputedStyle now = result.Styles.GetStyle(e), right = fresh.GetStyle(e);
            Assert.Null(now.FirstComputedDifference(right));
            Assert.Equal(right.CustomProperties.OrderBy(p => p.Key, StringComparer.Ordinal), now.CustomProperties.OrderBy(p => p.Key, StringComparer.Ordinal));
        }

        styles = result.Styles;
        return (fromNothing, result);
    }

    private static DocumentStyles Styled(MutableDocument doc)
    {
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        styles.ComputeAll();
        return styles;
    }

    [Theory]
    [InlineData("")]
    [InlineData("@container (min-width: 100px) { b { color: green } }")]
    public void Custom_properties_added_on_the_root_cascade_nothing_but_the_root(string container)
    {
        MutableDocument doc = MutableDocument.Parse(Page("b { color: red; margin-left: 2em; line-height: 1.5em } div { font-size: 12px }" + container));
        DocumentStyles styles = Styled(doc);

        foreach (string sheet in new[] { ":root { --x: 1 }", ":root { --x: 2; --y: 3 }", string.Empty })
        {
            (int fromNothing, RestyleResult result) = Change(doc, ref styles, sheet);
            Assert.InRange(fromNothing, 0, 2);
            Assert.True(result.RestyledElements.Count > 2 * Items);
            Assert.Equal(result.RestyledElements.Count, result.CustomPropertiesOnly.Count);
        }
    }

    [Theory]
    [InlineData("@property --z { syntax: '<length>'; inherits: false; initial-value: 1px }")]
    [InlineData("@property --z { syntax: '<length>'; inherits: true; initial-value: 1px }")]
    public void An_added_or_removed_registration_matches_nothing_again(string registration)
    {
        MutableDocument doc = MutableDocument.Parse(Page("b { color: red; --z: 3px }"));
        DocumentStyles styles = Styled(doc);

        foreach (string sheet in new[] { registration, string.Empty })
        {
            Assert.InRange(Change(doc, ref styles, sheet).FromNothing, 0, 2);
        }
    }

    [Fact]
    public void A_registration_that_drops_a_declaration_lets_the_earlier_one_win()
    {
        MutableDocument doc = MutableDocument.Parse(Page("div { --z: 5px } .row { --z: oops; width: var(--z) }"));
        DocumentStyles styles = Styled(doc);

        Change(doc, ref styles, "@property --z { syntax: '<length>'; inherits: false; initial-value: 1px }");
        Change(doc, ref styles, "@property --z { syntax: '*'; inherits: false }");
        Change(doc, ref styles, string.Empty);
    }

    [Fact]
    public void A_value_an_element_shares_with_its_parent_stays_its_own_when_the_parent_changes()
    {
        MutableDocument doc = MutableDocument.Parse(Page("div, b { color: red }"));
        DocumentStyles styles = Styled(doc);

        Change(doc, ref styles, "div { color: blue; --x: 1 }");
        Change(doc, ref styles, string.Empty);
    }

    [Fact]
    public void A_container_a_sheet_resizes_is_followed_below_it()
    {
        MutableDocument doc = MutableDocument.Parse(Page(".row { container-type: inline-size; width: 50px } @container (min-width: 100px) { b { color: green } }"));
        DocumentStyles styles = Styled(doc);

        Change(doc, ref styles, ".row { width: 200px }");
        Change(doc, ref styles, string.Empty);
    }
}
