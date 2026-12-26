using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>What styling keeps for the next element or document must not keep a document alive.</summary>
public class StyleRetentionTests
{
    private const string Page = "<!doctype html><style>p{color:red;--a:1px} .x{margin:var(--a)}</style><body><p class=x style='width:1px' width=1>a<table width=3><tr><td>b</table>";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference StyleAndDrop()
    {
        Document doc = MutableDocument.Parse(Page).Snapshot().Document;
        DocumentStyles styles = DocumentStyles.Create(doc);
        foreach (Node e in doc.DocumentElement.DescendantElements)
        {
            styles.GetStyle(e);
        }

        return new WeakReference(doc);
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    [Fact]
    public void A_dropped_document_does_not_stay_because_it_was_the_last_one_styled_on_the_thread()
    {
        WeakReference doc = StyleAndDrop();
        Collect();
        Assert.False(doc.IsAlive);
    }

    // A live page: two edits that restyle an element, whose styles are read, then edits that no selector or hint reads, which a restyle
    // only compares. The view that restyles build on keeps its own snapshot, the first; the others may go.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (LiveDocumentStyles Live, List<WeakReference> Snapshots) Edit()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        d.Commit();
        WorkingSnapshot from = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(from.Document, null, d.CreateStyleSourceOptions(from)));
        var snapshots = new List<WeakReference>();
        for (int i = 0; i < 6; i++)
        {
            MutableNode p = d.Root.QuerySelector("p");
            p.SetAttribute(i < 2 ? "style" : "data-n", i < 2 ? "width:" + (i + 2) + "px" : "v" + i);
            d.Commit();
            WorkingSnapshot to = d.Snapshot();
            RestyleResult restyle = live.ToSnapshot().Restyle(d.ChangesSince(from), from, to);
            live = LiveDocumentStyles.Rebase(live, restyle, from, to).Styles;
            if (i < 2)
            {
                DocumentStyles styles = live.ToSnapshot();
                foreach (Node e in to.Document.DocumentElement.DescendantElements)
                {
                    styles.GetStyle(e);
                }
            }

            snapshots.Add(new WeakReference(to.Document));
            from = to;
        }

        return (live, snapshots);
    }

    [Fact]
    public void A_live_page_does_not_keep_the_snapshot_it_read_last()
    {
        (LiveDocumentStyles live, List<WeakReference> snapshots) = Edit();
        Collect();
        Assert.False(snapshots[1].IsAlive, "alive: " + string.Join(",", Enumerable.Range(0, snapshots.Count).Where(i => snapshots[i].IsAlive)));
        GC.KeepAlive(live);
    }
}
