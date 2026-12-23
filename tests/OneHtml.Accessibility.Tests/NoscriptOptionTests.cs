using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary><see cref="AccessibilityOptions.NoscriptFollowsStyle"/>: by default noscript is left out whatever its style.</summary>
public sealed class NoscriptOptionTests
{
    [Theory]
    [InlineData(false, "none", false)]
    [InlineData(false, "enabled", false)]
    [InlineData(true, "none", true)]
    [InlineData(true, "enabled", false)]
    [InlineData(true, "initial-only", false)]
    public void Noscript_content_is_exposed_only_with_the_option_and_a_style_that_renders_it(bool followsStyle, string scripting, bool exposed)
    {
        var context = StyleContext.Default.WithMedia(MediaFeatures.Default with { Scripting = scripting });
        var options = new AccessibilityOptions { NoscriptFollowsStyle = followsStyle };
        Document doc = Document.Parse("<!doctype html><body><p id=a>a</p><noscript id=n><p id=x>x</p></noscript>");
        DocumentStyles styles = DocumentStyles.Create(doc, context);
        AccessibilityTree tree = AccessibilityTree.Build(doc, styles, context, options);
        Check(doc, tree, exposed);

        // An edit inside the noscript element, and one outside it: the updated tree answers as a new one does.
        foreach (string target in new[] { "#x", "#a" })
        {
            EditResult edit = tree.Document.Apply([Edit.SetAttribute(tree.Document.Root.QuerySelector(target), "aria-label", "changed")]);
            tree = tree.Update(edit, tree.Styles.Restyle(edit));
            Check(tree.Document, tree, exposed);
            AccessibilityTree built = AccessibilityTree.Build(tree.Document, DocumentStyles.Create(tree.Document, context), context, options);
            Assert.Equal(TreeDump.Of(built), TreeDump.Of(tree));
        }
    }

    [Fact]
    public void A_noscript_element_hidden_by_an_author_rule_stays_hidden_with_the_option()
    {
        Document doc = Document.Parse("<!doctype html><style>noscript{display:none}</style><body><noscript><p id=x>x</p></noscript>");
        AccessibilityTree tree = AccessibilityTree.Build(doc, DocumentStyles.Create(doc), options: new AccessibilityOptions { NoscriptFollowsStyle = true });
        Assert.Null(tree.Find(doc.Root.QuerySelector("#x")));
    }

    private static void Check(Document doc, AccessibilityTree tree, bool exposed)
    {
        foreach (string id in new[] { "#n", "#x" })
        {
            Assert.Equal(exposed, tree.Find(doc.Root.QuerySelector(id)) is not null);
        }
    }
}
