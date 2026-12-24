using System;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

// Nothing may recurse on the depth of a page. An overflowing stack ends the test process, so a failure here is a crashed run.
public sealed class DeepPageStackTests
{
    private const int Depth = 3_000;

    private static void OnSmallStack(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(action), 256 * 1024);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private static string Page(string open, string close) =>
        "<!doctype html><style>div div { color: red } div:has(> span) { margin: 0 } #t::before { content: 'x' }</style>"
        + string.Concat(Enumerable.Repeat(open, Depth)) + "<span id=t>x</span>" + string.Concat(Enumerable.Repeat(close, Depth));

    [Theory]
    [InlineData("<div>", "</div>")]
    [InlineData("<div><template shadowrootmode=open><slot></slot></template>", "</div>")]
    public void Parsing_querying_styling_and_editing_a_deep_page(string open, string close) => OnSmallStack(() =>
    {
        Document document = Document.Parse(Page(open, close));
        Node deepest = document.DocumentElement.QuerySelector("#t");
        _ = document.DocumentElement.TextContent;
        document.DocumentElement.QuerySelectorAll("div div > span, :has(span) span");

        DocumentStyles styles = DocumentStyles.Create(document);
        _ = styles.GetStyle(deepest).GetComputedValue("line-height");
        styles.ComputeAll();

        var editor = new DocumentEditor(document);
        editor.SetAttribute(deepest, "title", "y");
        EditResult result = editor.Apply();
        Assert.True(result.Succeeded, result.Failure);
        styles.Restyle(result);
        string json = EditJson.Create(document, result.Outcomes.Select(o => o.Edit)).ToJson();
        _ = EditJson.Parse(json).Replay(document);
    });

    [Fact]
    public void Changing_a_deep_mutable_document() => OnSmallStack(() =>
    {
        MutableDocument document = MutableDocument.Parse(Page("<div>", "</div>"));
        MutableNode root = document.DocumentElement;
        MutableNode deepest = root.QuerySelector("#t");
        _ = root.GetHtml();
        _ = root.SerializeToXml();
        Assert.True(root.IsEqualNode(root.CloneNode(true)));
        root.Normalize();
        _ = document.CloneDocument(true);

        DocumentStyles styles = DocumentStyles.Create(document.Snapshot().Document);
        styles.ComputeAll();
        deepest.SetAttribute("class", "c");
        styles.Restyle(document.Commit());
        root.QuerySelector("body").ReplaceChildren(default);
        document.Commit();
    });

    [Fact]
    public void Parsing_deep_xml() => OnSmallStack(() =>
    {
        string xml = string.Concat(Enumerable.Repeat("<a>", Depth)) + string.Concat(Enumerable.Repeat("</a>", Depth));
        _ = MutableDocument.ParseXml(xml).DocumentElement.SerializeToXml(true);
    });
}
