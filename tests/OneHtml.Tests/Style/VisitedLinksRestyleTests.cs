using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A set of visited links names elements, so it follows them to the new document as the hovered element does.</summary>
public class VisitedLinksRestyleTests
{
    [Fact]
    public void TheVisitedLinkIsTheSameElementAfterARestyle()
    {
        var d = MutableDocument.Parse("<!doctype html><style>a:link{color:blue} a:visited{color:purple}</style><p><a id=one href=/1>1</a><a id=two href=/2>2</a></p>");
        WorkingSnapshot from = d.Commit().Snapshot;
        Node two = from.Document.Root.QuerySelector("#two");
        DocumentStyles styles = DocumentStyles.Create(from.Document, StyleContext.Default.WithVisitedLinks([two]), d.CreateStyleSourceOptions(from, new StyleSourceOptions()));
        Assert.Equal(["two"], Visited(styles));
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);

        // A node before the links moves their indices along by one.
        MutableNode body = d.DocumentElement.LastChild;
        body.InsertBefore(d.CreateElement("div"), body.FirstChild);
        DocumentCommit commit = d.Commit();
        RestyleResult result = styles.Restyle(commit);
        Assert.Equal(["two"], Visited(result.Styles));
        Assert.Equal(["two"], Visited(LiveDocumentStyles.Rebase(live, result, from, commit.Snapshot).Styles.ToSnapshot()));

        // A removed link leaves the set, and takes it with it when it was the only one.
        body.LastChild.LastChild.Remove();
        DocumentCommit removed = d.Commit();
        DocumentStyles after = result.Styles.Restyle(removed).Styles;
        Assert.Null(after.Context.VisitedLinks);
        Assert.Empty(Visited(after));
    }

    private static string?[] Visited(DocumentStyles styles) =>
        [.. styles.Document.Root.QuerySelectorAll("a").Where(a => styles.GetVisitedStyle(a).GetComputedValue("color") == "rgb(128, 0, 128)").Select(a => a.GetAttribute("id"))];
}
