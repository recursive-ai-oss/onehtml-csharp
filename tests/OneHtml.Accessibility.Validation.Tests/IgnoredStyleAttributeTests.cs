using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

/// <summary>The accessibility tree and the checker see an ignored style attribute as having no effect, also when updated in place.</summary>
public sealed class IgnoredStyleAttributeTests
{
    [Fact]
    public void Tree_update_and_check_leave_the_attribute_out()
    {
        MutableDocument d = MutableDocument.Parse(
            "<!doctype html><html lang=en><head><title>t</title></head><body><main><button id=b style=display:none>Go</button>"
            + "<p id=p style=\"line-height:1em !important\">Some words that are long enough to read as a paragraph of text on the page.</p></main></body></html>");
        WorkingSnapshot from = d.Snapshot();
        AccessibilityTree tree = AccessibilityTree.Build(from.Document, DocumentStyles.Create(from.Document));
        var checker = new Checker();
        CheckReport report = checker.Check(tree);
        Assert.DoesNotContain("\"Go\"", tree.ToChromeJson());
        Assert.Contains(report.Results, r => r.RuleId == "avoid-inline-spacing" && r.Outcome != Outcome.Inapplicable);

        d.SetStyleAttributeIgnored(d.Root.QuerySelector("#b"), true);
        d.SetStyleAttributeIgnored(d.Root.QuerySelector("#p"), true);
        DocumentCommit commit = d.Commit();
        AccessibilityTree updated = tree.Update(commit, tree.Styles.Restyle(commit));
        AccessibilityTree fresh = AccessibilityTree.Build(commit.Snapshot.Document, DocumentStyles.Create(commit.Snapshot.Document));

        Assert.Equal(fresh.ToChromeJson(), updated.ToChromeJson());
        Assert.Contains("\"Go\"", updated.ToChromeJson());
        CheckReport again = checker.Check(updated);
        Assert.Equal(RecheckEquivalenceTests.Describe(checker.Check(fresh)), RecheckEquivalenceTests.Describe(again));
        Assert.DoesNotContain(again.Results, r => r.RuleId == "avoid-inline-spacing" && r.Outcome != Outcome.Inapplicable);
    }
}
