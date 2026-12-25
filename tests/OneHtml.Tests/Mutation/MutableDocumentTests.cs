using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The net-effect rules of <see cref="DocumentChanges"/>, one named case each, and the handle, limit and commit-model guarantees.</summary>
public class MutableDocumentTests
{
    internal static MutableDocument Doc(string body, MutableDocumentOptions? options = null) =>
        MutableDocument.Parse("<!doctype html><html><head></head><body>" + body + "</body></html>", null, options);

    internal static MutableNode Find(MutableDocument d, string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            foreach (MutableNode c in n.Children)
            {
                stack.Push(c);
            }
        }

        throw new InvalidOperationException("no #" + id);
    }

    private static string Id(MutableNode n) => n.GetAttribute("id") ?? n.LocalName;

    // ---- coalescing rules ----

    [Fact]
    public void Created_inserted_then_changed_is_one_insertion()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableNode e = d.CreateElement("p");
        Find(d, "a").AppendChild(e);
        e.SetAttribute("id", "p1");
        e.AddClass("x");
        e.AppendChild(d.CreateTextNode("hi"));
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Inserted);
        Assert.Equal(e, c.Inserted[0].Node);
        Assert.Equal(Find(d, "a"), c.Inserted[0].Parent);
        Assert.Empty(c.Attributes);
        Assert.Empty(c.Classes);
        Assert.Empty(c.Text);
        Assert.Empty(c.Removed);
        Assert.Empty(c.Moved);
        Assert.Equal([Find(d, "a")], c.ChildListChanged);
    }

    [Fact]
    public void Inserted_then_removed_is_nothing()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableNode e = d.CreateElement("p");
        Find(d, "a").AppendChild(e);
        e.Remove();
        DocumentChanges c = d.Commit().Changes;
        Assert.True(c.IsEmpty);
    }

    [Fact]
    public void Changed_then_removed_is_one_removal()
    {
        MutableDocument d = Doc("<div id=a><p id=b class=k>x</p></div>");
        MutableNode b = Find(d, "b");
        MutableNode text = b.FirstChild;
        b.SetAttribute("title", "t");
        b.AddClass("z");
        text.SetData("y");
        b.Remove();
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Removed);
        Assert.Equal(b, c.Removed[0].Node);
        Assert.Equal(Find(d, "a"), c.Removed[0].OldParent);
        Assert.Empty(c.Attributes);
        Assert.Empty(c.Classes);
        Assert.Empty(c.Text);
        Assert.Empty(c.Moved);
        Assert.Equal([Find(d, "a")], c.ChildListChanged);
    }

    [Fact]
    public void Removed_then_inserted_at_the_same_place_is_not_structural_but_its_attributes_are_listed()
    {
        MutableDocument d = Doc("<div id=a><i id=x></i><b id=b></b><u id=y></u></div>");
        MutableNode a = Find(d, "a");
        MutableNode b = Find(d, "b");
        b.Remove();
        b.SetAttribute("title", "t");
        a.InsertBefore(b, Find(d, "y"));
        DocumentChanges c = d.Commit().Changes;
        Assert.Empty(c.Inserted);
        Assert.Empty(c.Removed);
        Assert.Empty(c.Moved);
        Assert.Empty(c.ChildListChanged);
        Assert.Single(c.Attributes);
        Assert.Equal(b, c.Attributes[0].Element);
    }

    [Fact]
    public void Inserted_then_moved_in_one_transaction_is_one_insertion_at_the_final_place()
    {
        MutableDocument d = Doc("<div id=a></div><div id=b></div>");
        MutableNode e = d.CreateElement("p");
        Find(d, "a").AppendChild(e);
        Find(d, "b").AppendChild(e);
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Inserted);
        Assert.Equal(Find(d, "b"), c.Inserted[0].Parent);
        Assert.Empty(c.Moved);
        Assert.Equal([Find(d, "b")], c.ChildListChanged);
    }

    [Fact]
    public void Moved_twice_is_one_move_and_moving_back_cancels()
    {
        MutableDocument d = Doc("<div id=a><p id=p></p></div><div id=b></div><div id=c></div>");
        MutableNode p = Find(d, "p");
        Find(d, "b").AppendChild(p);
        Find(d, "c").AppendChild(p);
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Moved);
        Assert.Equal(Find(d, "a"), c.Moved[0].OldParent);
        Assert.Equal(Find(d, "c"), c.Moved[0].NewParent);
        Assert.Equal(new HashSet<MutableNode> { Find(d, "a"), Find(d, "c") }, c.ChildListChanged.ToHashSet());

        Find(d, "b").AppendChild(p);
        Find(d, "c").AppendChild(p);
        Find(d, "a").AppendChild(p);
        Assert.True(d.Commit().Changes.Moved.Count == 1);
        Find(d, "b").AppendChild(p);
        Find(d, "a").AppendChild(p);
        Assert.True(d.Commit().Changes.IsEmpty);
    }

    [Fact]
    public void Removed_from_one_parent_and_inserted_into_another_is_a_move_but_across_commits_it_is_removal_then_insertion()
    {
        MutableDocument d = Doc("<div id=a><p id=p></p></div><div id=b></div>");
        MutableNode p = Find(d, "p");
        p.Remove();
        Find(d, "b").AppendChild(p);
        DocumentChanges one = d.Commit().Changes;
        Assert.Single(one.Moved);
        Assert.Empty(one.Inserted);
        Assert.Empty(one.Removed);

        p.Remove();
        DocumentChanges rem = d.Commit().Changes;
        Assert.Single(rem.Removed);
        Find(d, "a").AppendChild(p);
        DocumentChanges ins = d.Commit().Changes;
        Assert.Single(ins.Inserted);
        Assert.Empty(ins.Moved);
    }

    [Fact]
    public void Reordering_within_a_parent_lists_only_the_nodes_that_moved()
    {
        MutableDocument d = Doc("<ul id=u><li id=l1></li><li id=l2></li><li id=l3></li><li id=l4></li><li id=l5></li></ul>");
        MutableNode u = Find(d, "u");
        u.AppendChild(Find(d, "l2"));
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Moved);
        Assert.Equal(Find(d, "l2"), c.Moved[0].Node);
        Assert.Equal(Find(d, "l1"), c.Moved[0].OldPreviousSibling);
        Assert.Equal(Find(d, "l3"), c.Moved[0].OldNextSibling);
        Assert.Equal(Find(d, "l5"), c.Moved[0].NewPreviousSibling);
        Assert.True(c.Moved[0].NewNextSibling.IsNull);
        Assert.Equal([u], c.ChildListChanged);

        // Moving one more node moves only that node.
        u.InsertBefore(Find(d, "l5"), Find(d, "l1"));
        Assert.Single(d.Commit().Changes.Moved);
    }

    [Fact]
    public void Appending_to_a_long_list_reports_only_the_new_node()
    {
        MutableDocument d = Doc("<ul id=u>" + string.Concat(Enumerable.Range(0, 200).Select(i => "<li>" + i + "</li>")) + "</ul>");
        MutableNode u = Find(d, "u");
        u.AppendChild(d.CreateElement("li"));
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Inserted);
        Assert.Empty(c.Moved);
        Assert.Empty(c.Removed);
        Assert.Equal(u.LastChild.PreviousSibling, c.Inserted[0].PreviousSibling);
    }

    [Fact]
    public void Attribute_set_then_restored_is_nothing_and_several_sets_keep_the_first_old_and_last_new()
    {
        MutableDocument d = Doc("<p id=p title=a></p>");
        MutableNode p = Find(d, "p");
        p.SetAttribute("title", "b");
        p.SetAttribute("title", "a");
        p.SetAttribute("lang", "en");
        p.RemoveAttribute("lang");
        Assert.True(d.Commit().Changes.IsEmpty);

        p.SetAttribute("title", "b");
        p.SetAttribute("title", "c");
        p.SetAttribute("data-x", "1");
        DocumentChanges c = d.Commit().Changes;
        AttributeChange ac = Assert.Single(c.Attributes);
        Assert.Equal(2, ac.Deltas.Count);
        Assert.Contains(new AttributeDelta(AttributeNamespace.None, "title", "a", "c"), ac.Deltas);
        Assert.Contains(new AttributeDelta(AttributeNamespace.None, "data-x", null, "1"), ac.Deltas);
        Assert.Equal(StyleImpact.Attributes, c.Impact);
    }

    [Fact]
    public void Class_changes_appear_in_attributes_and_as_token_deltas()
    {
        MutableDocument d = Doc("<p id=p class='a b'></p>");
        MutableNode p = Find(d, "p");
        p.RemoveClass("a");
        p.AddClass("c");
        p.ToggleClass("d");
        p.ToggleClass("d");
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Attributes);
        ClassChange cc = Assert.Single(c.Classes);
        Assert.Equal(["c"], cc.Added);
        Assert.Equal(["a"], cc.Removed);
        Assert.Equal("b c", p.GetAttribute("class"));

        p.SetAttribute("class", "c  b");
        DocumentChanges reorder = d.Commit().Changes;
        Assert.Single(reorder.Attributes);
        Assert.Empty(reorder.Classes);
    }

    [Fact]
    public void Text_changed_twice_is_one_change_and_a_replaced_text_node_is_removal_plus_insertion()
    {
        MutableDocument d = Doc("<p id=p>one</p>");
        MutableNode p = Find(d, "p");
        MutableNode t = p.FirstChild;
        t.SetData("two");
        t.SetData("three");
        DocumentChanges c = d.Commit().Changes;
        TextChange tc = Assert.Single(c.Text);
        Assert.Equal("one", tc.Old);
        Assert.Equal("three", tc.New);
        Assert.Equal(StyleImpact.Text, c.Impact);

        p.ReplaceChild(d.CreateTextNode("four"), t);
        DocumentChanges r = d.Commit().Changes;
        Assert.Single(r.Removed);
        Assert.Single(r.Inserted);
        Assert.Empty(r.Text);
    }

    [Fact]
    public void Only_subtree_roots_are_listed_and_a_moved_subtree_is_one_move()
    {
        MutableDocument d = Doc("<div id=a><section id=s><p>1</p><p>2</p></section></div><div id=b></div>");
        MutableNode frag = d.CreateElement("div");
        frag.SetInnerHtml("<ul><li>a</li><li>b</li></ul>");
        Find(d, "a").AppendChild(frag);
        Find(d, "b").AppendChild(Find(d, "s"));
        DocumentChanges c = d.Commit().Changes;
        Assert.Single(c.Inserted);
        Assert.Single(c.Moved);
        Assert.Empty(c.Removed);
        Assert.Empty(c.Attributes);
    }

    [Fact]
    public void Style_sheet_impact_is_flagged_for_style_link_and_their_text()
    {
        MutableDocument d = Doc("<div id=a><style id=st>p{}</style></div>");
        MutableNode a = Find(d, "a");
        a.AppendChild(d.CreateElement("p"));
        Assert.Equal(StyleImpact.Structure, d.Commit().Changes.Impact);
        Find(d, "st").FirstChild.SetData("p{color:red}");
        Assert.Equal(StyleImpact.Text | StyleImpact.StyleSheets, d.Commit().Changes.Impact);
        MutableNode wrapper = d.CreateElement("div");
        wrapper.SetInnerHtml("<link rel=stylesheet href=x.css>");
        a.AppendChild(wrapper);
        Assert.True((d.Commit().Changes.Impact & StyleImpact.StyleSheets) != 0);
    }

    // ---- handles ----

    [Fact]
    public void Handles_survive_commits_and_snapshots_map_them_to_changing_indexes()
    {
        MutableDocument d = Doc("<div id=a><p id=p>t</p></div>");
        MutableNode p = Find(d, "p");
        WorkingSnapshot s0 = d.Snapshot();
        Assert.Same(d.Snapshot(), s0);
        Assert.Equal("p", s0.ToNode(p).LocalName);
        int before = s0.ToNode(p).Index;
        Find(d, "a").PrependChild(d.CreateElement("h1"));
        DocumentCommit c = d.Commit();
        WorkingSnapshot s1 = c.Snapshot;
        Assert.NotSame(s0, s1);
        Assert.NotEqual(before, s1.ToNode(p).Index);
        Assert.Equal(p, s1.ToMutable(s1.ToNode(p)));
        Assert.Equal(p, s0.ToMutable(s0.ToNode(p)));
        Assert.True(s1.Contains(p));
        Assert.Equal(s1.ToNode(p).Index, s0.MapTo(s1)[before]);
        Span<int> buf = new int[s0.Document.NodeCount];
        s0.MapTo(s1, buf);
        Assert.Equal(s1.ToNode(p).Index, buf[before]);
        Assert.Equal(c.Changes, c.Changes);
    }

    [Fact]
    public void Released_handles_throw_and_a_reused_slot_is_not_the_old_node()
    {
        MutableDocument d = Doc("<div id=a><p id=p></p></div>");
        MutableNode p = Find(d, "p");
        ulong oldKey = p.Key;
        p.Remove();
        d.Commit();
        d.Release(p);
        Assert.True(p.IsStale);
        DomException ex = Assert.Throws<DomException>(() => p.SetAttribute("x", "y"));
        Assert.Equal(DomExceptionKind.StaleNode, ex.Kind);
        Assert.Throws<DomException>(() => Find(d, "a").AppendChild(p));
        d.Commit();
        MutableNode fresh = d.CreateElement("section");
        Assert.Equal(p.Slot, fresh.Slot);
        Assert.NotEqual(oldKey, fresh.Key);
        Assert.NotEqual(p, fresh);
        Assert.True(p.IsStale);
        Assert.False(fresh.IsStale);
    }

    [Fact]
    public void Release_needs_a_detached_root()
    {
        MutableDocument d = Doc("<div id=a><p id=p></p></div>");
        Assert.Throws<DomException>(() => d.Release(Find(d, "p")));
        Assert.Throws<DomException>(() => d.Release(d.Root));
        MutableNode other = MutableDocument.Parse("<p>").Root;
        // A document node of another document cannot be inserted (a node of another document that is not a document is adopted).
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => Find(d, "a").AppendChild(other)).Kind);
    }

    // ---- validity ----

    [Fact]
    public void Hierarchy_rules_follow_the_dom_standard_and_failed_edits_change_nothing()
    {
        MutableDocument d = Doc("<div id=a><p id=p></p></div>");
        MutableNode a = Find(d, "a");
        MutableNode p = Find(d, "p");
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => p.AppendChild(a)).Kind);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => a.AppendChild(a)).Kind);
        Assert.Equal(DomExceptionKind.NotFound, Assert.Throws<DomException>(() => a.InsertBefore(d.CreateElement("i"), Find(d, "a"))).Kind);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => d.Root.AppendChild(d.CreateTextNode("x"))).Kind);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => d.Root.AppendChild(d.CreateElement("html"))).Kind);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => d.CreateTextNode("t").AppendChild(d.CreateElement("i"))).Kind);
        Assert.Equal(DomExceptionKind.InvalidCharacter, Assert.Throws<DomException>(() => a.SetAttribute("a b", "x")).Kind);
        Assert.Equal(DomExceptionKind.InvalidCharacter, Assert.Throws<DomException>(() => a.AddClass("x y")).Kind);
        Assert.Equal(DomExceptionKind.InvalidCharacter, Assert.Throws<DomException>(() => d.CreateElement("")).Kind);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => a.SetData("x")).Kind);
        Assert.False(d.HasPendingChanges);
        Assert.Same(d.Commit(), d.Commit());
    }

    [Fact]
    public void A_fragment_inserts_its_children_and_is_emptied()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableNode f = d.CreateDocumentFragment();
        f.AppendChild(d.CreateElement("i"));
        f.AppendChild(d.CreateTextNode("t"));
        MutableNode a = Find(d, "a");
        a.AppendChild(f);
        Assert.True(f.FirstChild.IsNull);
        Assert.Equal("<i></i>t", d.SerializeChildren(a));
        Assert.Equal(2, d.Commit().Changes.Inserted.Count);
    }

    [Fact]
    public void Template_content_and_inner_html_work_and_serialize()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableNode a = Find(d, "a");
        a.SetInnerHtml("<template id=t><b>x</b></template><p>y");
        Assert.Equal("<template id=\"t\"><b>x</b></template><p>y</p>", d.SerializeChildren(a));
        MutableNode t = Find(d, "t");
        Assert.True(t.FirstChild.IsNull);
        Assert.Equal("b", t.TemplateContent.FirstChild.LocalName);
        t.SetInnerHtml("<i>z</i>");
        Assert.Equal("<template id=\"t\"><i>z</i></template>", d.SerializeNode(t));
        a.InsertAdjacentHtml(InsertPosition.AfterEnd, "<hr>");
        Assert.Equal("hr", a.NextSibling.LocalName);
        d.Commit();
        WorkingSnapshot s = d.Snapshot();
        Assert.Equal("<template id=\"t\"><i>z</i></template><p>y</p>", s.Document.SerializeChildren(s.ToNode(a)));
    }

    // ---- commit model ----

    [Fact]
    public void Reads_see_pending_edits_but_snapshots_only_committed_ones()
    {
        MutableDocument d = Doc("<p id=p></p>");
        MutableNode p = Find(d, "p");
        WorkingSnapshot s0 = d.Snapshot();
        p.SetAttribute("title", "t");
        Assert.True(d.HasPendingChanges);
        Assert.Equal("t", p.GetAttribute("title"));
        Assert.Null(s0.ToNode(p).GetAttribute("title"));
        Assert.Throws<InvalidOperationException>(() => d.ChangesSince(s0));
        DocumentCommit c = d.Commit();
        Assert.Equal(1, c.Version);
        Assert.Equal("t", c.Snapshot.ToNode(p).GetAttribute("title"));
        Assert.Equal(c.Snapshot, d.Snapshot());
    }

    [Fact]
    public void An_empty_commit_returns_the_same_commit_and_snapshot_and_runs_no_observer()
    {
        MutableDocument d = Doc("<p id=p></p>");
        int calls = 0;
        using IDisposable reg = d.Observe(_ => calls++);
        DocumentCommit e1 = d.Commit();
        Assert.True(e1.IsEmpty);
        Assert.Equal(0, e1.Version);
        Assert.Same(d.Snapshot(), e1.Snapshot);
        Assert.Equal(0, calls);
        Find(d, "p").SetAttribute("a", "b");
        DocumentCommit c = d.Commit();
        Assert.Equal(1, calls);
        DocumentCommit e2 = d.Commit();
        Assert.True(e2.IsEmpty);
        Assert.Same(c.Snapshot, e2.Snapshot);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void The_empty_commit_allocates_nothing()
    {
        MutableDocument d = Doc("<p id=p></p>");
        d.Commit();
        for (int i = 0; i < 3; i++)
        {
            d.Commit();
        }

        long sink = 0;

        // Measured in a fully optimized method so that tier-up of the loop does not count.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10_000; i++)
            {
                sink += d.Commit().Version;
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

                long bytes = AllocationProbe.Smallest(Pass);
        Assert.Equal(0, sink);
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void Maps_lookups_allocate_nothing()
    {
        MutableDocument d = Doc("<div id=a><p id=p>x</p></div>");
        MutableNode p = Find(d, "p");
        WorkingSnapshot s0 = d.Snapshot();
        Find(d, "a").AppendChild(d.CreateElement("i"));
        WorkingSnapshot s1 = d.Commit().Snapshot;
        Span<int> buf = new int[s0.Document.NodeCount];
        for (int w = 0; w < 3; w++)
        {
            Touch(s0, s1, p, buf);
        }

        long sink = 0;
        int[] buffer = new int[s0.Document.NodeCount];

        // Measured in a fully optimized method so that tier-up of the loop does not count.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                sink += Touch(s0, s1, p, buffer);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

                long bytes = AllocationProbe.Smallest(Pass);
        Assert.True(sink > 0);
        Assert.Equal(0, bytes);
    }

    private static long Touch(WorkingSnapshot a, WorkingSnapshot b, MutableNode n, Span<int> buf)
    {
        Node x = b.ToNode(n);
        MutableNode back = b.ToMutable(x);
        a.MapTo(b, buf);
        return x.Index + (b.Contains(n) ? 1 : 0) + (back == n ? 1 : 0) + buf[1];
    }

    [Fact]
    public void Observers_run_in_order_and_a_reentrant_commit_is_delivered_after_the_current_one()
    {
        MutableDocument d = Doc("<p id=p></p>");
        var log = new List<string>();
        MutableNode p = Find(d, "p");
        using IDisposable first = d.Observe(c =>
        {
            log.Add("A" + c.Version);
            if (c.Version == 1)
            {
                p.SetAttribute("second", "1");
                DocumentCommit inner = d.Commit();
                log.Add("inner" + inner.Version);
                Assert.False(inner.IsEmpty);
                Assert.True(d.Commit().IsEmpty);
            }
        });
        using IDisposable second = d.Observe(c => log.Add("B" + c.Version));
        p.SetAttribute("first", "1");
        d.Commit();
        Assert.Equal(["A1", "inner2", "B1", "A2", "B2"], log);
    }

    [Fact]
    public void Runaway_observers_are_cut_off_and_the_commit_stands()
    {
        MutableDocument d = Doc("<p id=p></p>", new MutableDocumentOptions { MaxObserverNesting = 5 });
        MutableNode p = Find(d, "p");
        int n = 0;
        using IDisposable reg = d.Observe(c =>
        {
            p.SetAttribute("n", (++n).ToString(System.Globalization.CultureInfo.InvariantCulture));
            d.Commit();
        });
        p.SetAttribute("start", "1");
        DomException ex = Assert.Throws<DomException>(() => d.Commit());
        Assert.Equal(DomExceptionKind.LimitExceeded, ex.Kind);
        Assert.True(d.Version >= 6);
    }

    [Fact]
    public void A_snapshot_of_an_older_version_cannot_be_built_late_and_pending_edits_block_a_first_snapshot()
    {
        MutableDocument d = Doc("<p id=p></p>");
        MutableNode p = Find(d, "p");
        p.SetAttribute("a", "1");
        DocumentCommit c1 = d.Commit();
        Assert.True(c1.IsSnapshotAvailable);
        p.SetAttribute("a", "2");
        Assert.Throws<InvalidOperationException>(() => d.Snapshot());
        DocumentCommit c2 = d.Commit();
        Assert.False(c1.IsSnapshotAvailable);
        Assert.Throws<InvalidOperationException>(() => c1.Snapshot);
        Assert.NotNull(c2.Snapshot);
        Assert.Same(c1.PreviousSnapshot, d.Snapshot().Version == 2 ? c1.PreviousSnapshot : null);
    }

    [Fact]
    public void Cancelled_snapshot_builds_leave_the_commit_standing_and_retry()
    {
        MutableDocument d = Doc(string.Concat(Enumerable.Range(0, 20000).Select(i => "<i>" + i + "</i>")));
        d.DocumentElement.SetAttribute("lang", "en");
        DocumentCommit c = d.Commit();
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => c.GetSnapshot(cts.Token));
        Assert.Equal(1, d.Version);
        Assert.Equal("en", c.Snapshot.Document.DocumentElement.GetAttribute("lang"));
    }

    [Fact]
    public void TextContentIsTheTextOfEveryDescendantInTreeOrder()
    {
        MutableDocument d = Doc("<div id=d>a<b>b<i></i><i>c<!--x-->d</i></b>e<p><span>f</span></p></div><p id=e><i></i></p><p id=o><i>only</i></p>");
        Assert.Equal("abcdef", Find(d, "d").TextContent);
        Assert.Equal(string.Empty, Find(d, "e").TextContent);
        Assert.Equal("only", Find(d, "o").TextContent);
    }
}
