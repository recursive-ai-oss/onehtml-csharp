using System;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

// Nothing may recurse on the depth of a page. An overflowing stack ends the test process, so a failure here is a crashed run.
public sealed class DeepPageStackTests
{
    private const int Depth = 2_000;

    [Fact]
    public void The_tree_and_its_views_of_a_deep_page()
    {
        string html = "<!doctype html><body>" + string.Concat(Enumerable.Repeat("<div role=group aria-label=g>", Depth))
            + "<span id=t>x</span><h1>h</h1>";
        Exception? failure = null;
        var thread = new Thread(
            () => failure = Record.Exception(() =>
            {
                Document document = Document.Parse(html);
                DocumentStyles styles = DocumentStyles.Create(document);
                AccessibilityTree tree = AccessibilityTree.Build(document, styles);
                _ = tree.Root.Children.Count;
                _ = tree.CreateReadingView().Diff(AccessibilityTree.Build(document, styles).CreateReadingView());
                _ = tree.CreateNavigationLists();
                _ = PageOutline.Create(document, styles);
                _ = tree.Diff(AccessibilityTree.Build(document, styles));

                var editor = new DocumentEditor(document);
                editor.SetAttribute(document.DocumentElement.QuerySelector("#t"), "title", "y");
                EditResult result = editor.Apply();
                _ = tree.Update(result, styles.Restyle(result)).Root.Children.Count;
            }),
            256 * 1024);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
