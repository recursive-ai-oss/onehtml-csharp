using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A document that lives long: released nodes leave nothing behind, and the change history has a limit.</summary>
public class LongLivedTests
{
    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // Separate methods, so that no local of the test keeps what it looks at.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (MutableNode Div, ListenerToken Token, WeakReference Behavior, WeakReference Sheet, WeakReference Own) Dress(MutableDocument d, bool drop)
    {
        MutableNode div = d.CreateElement("div");
        MutableNode style = d.CreateElement("style");
        MutableNode shadow = div.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        shadow.AppendChild(style);
        MutableDocumentTests.Find(d, "w").AppendChild(div);
        ListenerToken token = div.AddEventListener("click", _ => div.Remove());
        var behavior = new Behavior(div);
        div.SetActivationBehavior(behavior);
        var sheet = ConstructedStyleSheet.Create("p{color:red}");
        shadow.AdoptedStyleSheets = [sheet];
        var own = ElementSheet.FromText("p{color:blue}");
        style.OwnSheet = own;

        // Several versions that hold the sheets.
        for (int i = 0; i < 5; i++)
        {
            d.Commit();
            div.SetAttribute("data-n", i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        div.Remove();
        d.Commit();
        if (drop)
        {
            shadow.AdoptedStyleSheets = [];
            style.OwnSheet = null;
            div.SetActivationBehavior(null);
        }

        return (div, token, new WeakReference(behavior), new WeakReference(sheet), new WeakReference(own));
    }

    private sealed class Behavior(MutableNode owner) : ActivationBehavior
    {
        public override void Activate(MutableNode element, DomEvent e) => _ = owner;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Release_drops_what_the_document_keeps_for_the_nodes(bool hostDroppedFirst)
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w></div>");
        var (div, token, behavior, sheet, own) = Dress(d, hostDroppedFirst);
        Assert.True(EventDispatcher.HasListeners(d.Root, "click"));

        d.Release(div);
        d.Commit();
        Collect();

        Assert.False(token.IsActive);
        Assert.False(EventDispatcher.HasListeners(d.Root, "click"));
        Assert.False(behavior.IsAlive);
        Assert.False(sheet.IsAlive);
        Assert.False(own.IsAlive);
    }

    [Fact]
    public void A_slot_used_again_starts_clean()
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w></div>");
        var (div, _, _, _, _) = Dress(d, false);
        d.Release(div);
        d.Commit();

        var made = new List<MutableNode>();
        for (int i = 0; i < 8; i++)
        {
            MutableNode e = d.CreateElement(i % 2 == 0 ? "div" : "style");
            MutableDocumentTests.Find(d, "w").AppendChild(e);
            made.Add(e);
        }

        d.Commit();
        foreach (MutableNode e in made)
        {
            Assert.False(e.HasEventListeners("click"));
            Assert.Null(e.OwnSheet);
            Assert.True(e.ShadowRoot.IsNull);
        }
    }

    [Fact]
    public void A_node_released_during_a_dispatch_is_still_called_and_then_dropped()
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w><div id=a><b id=b></b></div></div>");
        MutableNode a = MutableDocumentTests.Find(d, "a"), b = MutableDocumentTests.Find(d, "b");
        var log = new List<string>();
        ListenerToken outer = a.AddEventListener("x", _ => log.Add("a"));
        b.AddEventListener("x", _ =>
        {
            log.Add("b");
            a.Remove();
            d.Release(a);
        });

        b.DispatchEvent(new DomEvent("x", bubbles: true));

        Assert.Equal(["b", "a"], log);
        Assert.False(outer.IsActive);
        Assert.False(EventDispatcher.HasListeners(d.Root, "x"));
    }

    private static void Replace(MutableNode w, int round)
    {
        var markup = new System.Text.StringBuilder();
        for (int i = 0; i < 200; i++)
        {
            markup.Append("<p title=t").Append(round).Append(">x</p>");
        }

        w.SetInnerHtml(markup.ToString());
    }

    [Theory]
    [InlineData(256, long.MaxValue, 20)]
    [InlineData(4, long.MaxValue, 4)]
    [InlineData(256, 0, 1)]
    public void The_history_reaches_back_as_far_as_its_limits(int commits, long bytes, int exact)
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w></div>", new MutableDocumentOptions { JournalCommits = commits, JournalBytes = bytes });
        MutableNode w = MutableDocumentTests.Find(d, "w");
        var snapshots = new List<WorkingSnapshot> { d.Snapshot() };
        for (int i = 0; i < 20; i++)
        {
            Replace(w, i);
            snapshots.Add(d.Commit().Snapshot);
        }

        for (int back = 1; back <= 20; back++)
        {
            Assert.Equal(back > exact, d.ChangesSince(snapshots[^(back + 1)]).IsApproximate);
        }
    }

    [Fact]
    public void The_default_byte_limit_bounds_large_commits_and_keeps_small_ones()
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w></div><i id=i></i>");
        MutableNode i = MutableDocumentTests.Find(d, "i");
        WorkingSnapshot first = d.Snapshot();
        for (int n = 0; n < 250; n++)
        {
            i.SetAttribute("data-n", n.ToString(System.Globalization.CultureInfo.InvariantCulture));
            d.Commit();
        }

        Assert.False(d.ChangesSince(first).IsApproximate);
        WorkingSnapshot small = d.Snapshot();
        for (int n = 0; n < 400; n++)
        {
            Replace(MutableDocumentTests.Find(d, "w"), n);
            d.Commit();
        }

        Assert.True(d.ChangesSince(small).IsApproximate);
    }

    [Fact]
    public void Restyle_and_live_styles_are_right_when_the_history_does_not_reach_back()
    {
        for (int seed = 1; seed <= 6; seed++)
        {
            var random = new Random(seed);
            var d = MutableDocument.Create(Document.Parse(MutationFuzzTests.StyledPage), new MutableDocumentOptions { JournalBytes = 0 });
            var gen = new MutationGen(d, random, false);
            WorkingSnapshot from = d.Snapshot();
            var live = LiveDocumentStyles.Create(DocumentStyles.Create(from.Document, default(StyleContext), d.CreateStyleSourceOptions(from)));
            for (int round = 0; round < 10; round++)
            {
                for (int commit = 0; commit < 3; commit++)
                {
                    for (int step = random.Next(1, 6); step > 0; step--)
                    {
                        gen.Step();
                    }

                    if (commit == 1 && round % 3 == 0)
                    {
                        MutableNode root = d.Root;
                        root.AdoptedStyleSheets = [ConstructedStyleSheet.Create("li,div{color:rgb(1,2," + round + ")}")];
                    }

                    d.Commit();
                }

                WorkingSnapshot to = d.Snapshot();
                if (to.Version < from.Version + 2)
                {
                    continue;
                }

                DocumentChanges since = d.ChangesSince(from);
                Assert.True(since.IsApproximate);
                RestyleResult restyle = live.ToSnapshot().Restyle(since, from, to);
                live = LiveDocumentStyles.Rebase(live, restyle, from, to).Styles;
                DocumentStyles fresh = DocumentStyles.Create(to.Document, default(StyleContext), d.CreateStyleSourceOptions(to));
                foreach (Node e in to.Document.Root.DescendantElements)
                {
                    string where = "seed " + seed + " round " + round + " <" + e.LocalName + "> #" + e.Index;
                    Assert.True(restyle.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null, "restyle " + where);
                    Assert.True(live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null, "live " + where);
                }

                from = to;
            }
        }
    }
}
