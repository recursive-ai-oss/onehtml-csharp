using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// A flush (commit, snapshot, changes, restyle, live styles) of a large page allocates for what changed, and the tables the versions share
/// stay the property of each of them.
/// </summary>
[Collection(SerialRun.Name)]
public class FlushCostTests
{
    private const int Rows = 2000;
    private const int Elements = Rows * 3;

    private sealed class Page
    {
        public readonly MutableDocument Document;
        public WorkingSnapshot Snapshot;
        public LiveDocumentStyles Live;

        public Page(int rows = Rows)
        {
            var html = new StringBuilder("<!doctype html><style>.on{color:red} .row{margin:1px} a{color:blue} a:hover{color:green}</style><body><div id=box></div>");
            for (int i = 0; i < rows; i++)
            {
                html.Append("<div class=row><span>row</span> <a href=#>link</a></div>");
            }

            html.Append("<div id=t>x</div>");
            Document = MutableDocument.Parse(html.ToString());
            Document.Commit();
            Snapshot = Document.Snapshot();
            Live = LiveDocumentStyles.Create(DocumentStyles.Create(Snapshot.Document, null, Document.CreateStyleSourceOptions(Snapshot)));
        }

        public void Flush()
        {
            Document.Commit();
            WorkingSnapshot to = Document.Snapshot();
            DocumentChanges changes = Document.ChangesSince(Snapshot);
            RestyleResult restyle = Live.ToSnapshot().Restyle(changes, Snapshot, to);
            Live = LiveDocumentStyles.Rebase(Live, restyle, Snapshot, to).Styles;
            Snapshot = to;
        }

        public MutableNode Id(string id) => Document.GetElementById(id);
    }

    // The smallest of the flushes after a few to warm up, so that what the runtime allocates once is not counted.
    private static long BytesPerFlush(Action<Page, int> change)
    {
        var page = new Page();
        long best = long.MaxValue;
        for (int k = 0; k < 12; k++)
        {
            change(page, k);
            long before = GC.GetAllocatedBytesForCurrentThread();
            page.Flush();
            if (k >= 4)
            {
                best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
            }
        }

        return best;
    }

    [Fact]
    public void An_attribute_change_does_not_pay_for_the_document()
    {
        long bytes = BytesPerFlush((p, k) => p.Id("t").SetAttribute("style", "left:" + k + "px"));
        Assert.True(bytes < 25 * Elements, $"{bytes} bytes");
    }

    [Fact]
    public void A_text_change_does_not_pay_for_the_document()
    {
        long bytes = BytesPerFlush((p, k) => p.Id("t").FirstChild.SetData("v" + k));
        Assert.True(bytes < 40 * Elements, $"{bytes} bytes");
    }

    [Fact]
    public void New_content_costs_the_columns_of_the_snapshot_and_little_more()
    {
        // The snapshot's columns are numbered in document order and so are written anew; the styles and what goes with them are not.
        long bytes = BytesPerFlush((p, k) => p.Id("box").SetInnerHtml("<p>" + k + "</p>"));
        Assert.True(bytes < 200 * Elements, $"{bytes} bytes");
    }

    [Fact]
    public void Finding_the_changes_since_a_snapshot_does_not_list_the_siblings()
    {
        var page = new Page();
        page.Id("t").SetAttribute("class", "on");
        page.Document.Commit();
        page.Document.ChangesSince(page.Snapshot);
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocumentChanges changes = page.Document.ChangesSince(page.Snapshot);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Single(changes.Attributes);
        Assert.True(bytes < 8192, $"{bytes} bytes");
    }

    [Fact]
    public void Reordered_siblings_are_found_over_several_commits()
    {
        var page = new Page(20);
        MutableNode body = page.Document.DocumentElement.LastChild;
        MutableNode t = page.Id("t");
        MutableNode box = page.Id("box");
        t.SetAttribute("class", "on");
        page.Document.Commit();
        body.InsertBefore(t, body.FirstChild);
        page.Document.Commit();
        box.SetAttribute("class", "on");
        page.Document.Commit();
        DocumentChanges moved = page.Document.ChangesSince(page.Snapshot);
        Assert.Equal(t, Assert.Single(moved.Moved).Node);

        // Away and back to the same place is no move.
        body.AppendChild(t);
        page.Document.Commit();
        body.AppendChild(t);
        page.Document.Commit();
        Assert.Empty(page.Document.ChangesSince(page.Snapshot).Moved);
    }

    [Fact]
    public async Task Older_snapshots_and_styles_stay_as_they_were()
    {
        var page = new Page(300);
        var kept = new List<(WorkingSnapshot Snapshot, LiveDocumentStyles Live, string Html, string Colors)>();
        for (int k = 0; k < 12; k++)
        {
            kept.Add((page.Snapshot, page.Live, Html(page.Snapshot), Colors(page.Live)));
            MutableNode body = page.Document.DocumentElement.LastChild;
            switch (k % 4)
            {
                case 0:
                    page.Id("t").SetAttribute("class", k % 8 == 0 ? "on" : "row");
                    break;
                case 1:
                    page.Id("box").SetInnerHtml("<p class=on>" + k + "</p><a href=#>a</a>");
                    break;
                case 2:
                    body.InsertBefore(page.Document.CreateElement("p"), body.FirstChild);
                    break;
                default:
                    page.Id("t").FirstChild.SetData("v" + k);
                    break;
            }

            page.Flush();
            Assert.Equal(Colors(LiveDocumentStyles.Create(DocumentStyles.Create(page.Snapshot.Document))), Colors(page.Live));
        }

        await Task.WhenAll(kept.Select(old => Task.Run(() =>
        {
            Assert.Equal(old.Html, Html(old.Snapshot));
            Assert.Equal(old.Colors, Colors(old.Live));
        })));
    }

    [Fact]
    public void A_state_change_of_live_styles_does_not_reach_the_ones_that_share_their_tables()
    {
        var page = new Page(300);
        LiveDocumentStyles first = page.Live;
        WorkingSnapshot firstSnapshot = page.Snapshot;
        page.Id("t").SetAttribute("data-x", "1");
        page.Flush();
        LiveDocumentStyles second = page.Live;
        string plain = Colors(second);
        Assert.Equal(plain, Colors(first));

        first.ApplyState(ElementStateChange.Hover(firstSnapshot.Document.DocumentElement.QuerySelector("a")));
        Assert.NotEqual(plain, Colors(first));
        Assert.Equal(plain, Colors(second));

        string hovered = Colors(first);
        second.ApplyState(ElementStateChange.Hover(page.Snapshot.Document.DocumentElement.QuerySelectorAll("a")[^1]));
        Assert.Equal(hovered, Colors(first));
        Assert.NotEqual(plain, Colors(second));
    }

    private static string Html(WorkingSnapshot snapshot) =>
        snapshot.Document.SerializeChildren(snapshot.Document.GetNode(0));

    private static string Colors(LiveDocumentStyles live)
    {
        var text = new StringBuilder();
        foreach (Node e in live.Document.DocumentElement.QuerySelectorAll("*"))
        {
            text.Append(live.GetStyle(e).GetValue("color")).Append(';');
        }

        return text.ToString();
    }
}
