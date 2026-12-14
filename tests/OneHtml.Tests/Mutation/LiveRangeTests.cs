using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The registry's own behaviour: validation, limits, shadow trees, replace-all paths, release, and the cost of registered ranges.</summary>
public class LiveRangeTests
{
    private static MutableDocument Doc(string body, MutableDocumentOptions? options = null) =>
        MutableDocument.Parse("<!doctype html><html><head></head><body>" + body + "</body></html>", null, options);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    [Fact]
    public void Register_validates_nodes_and_offsets()
    {
        MutableDocument d = Doc("<p id=p>abc<b></b></p>");
        MutableNode p = Find(d, "p");
        Assert.Equal(DomExceptionKind.IndexSizeError, Assert.Throws<DomException>(() => d.LiveRanges.Register(new BoundaryPoint(p, 3))).Kind);
        Assert.Equal(DomExceptionKind.IndexSizeError, Assert.Throws<DomException>(() => d.LiveRanges.Register(new BoundaryPoint(p.FirstChild, 4))).Kind);
        Assert.Equal(DomExceptionKind.IndexSizeError, Assert.Throws<DomException>(() => d.LiveRanges.Register(new BoundaryPoint(p, -1))).Kind);
        Assert.Throws<ArgumentException>(() => d.LiveRanges.Register(new BoundaryPoint(default, 0)));
        MutableDocument other = Doc("<p id=q></p>");
        Assert.Equal(DomExceptionKind.WrongDocument, Assert.Throws<DomException>(() => d.LiveRanges.Register(new BoundaryPoint(Find(other, "q"), 0))).Kind);
        Assert.Equal(0, d.LiveRanges.RangeCount);
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(p.FirstChild, 1), new BoundaryPoint(p, 2));
        Assert.Equal(1, d.LiveRanges.RangeCount);
        Assert.True(r.IsRegistered);
        Assert.Equal(new BoundaryPoint(p.FirstChild, 1), r.Start);
        Assert.Equal(new BoundaryPoint(p, 2), r.End);
        // Set is all or nothing
        Assert.Throws<DomException>(() => r.Set(new BoundaryPoint(p, 0), new BoundaryPoint(p, 9)));
        Assert.Equal(1, r.StartOffset);
        r.SetStart(new BoundaryPoint(p, 0));
        r.SetEnd(new BoundaryPoint(p, 1));
        Assert.True(r.StartNode == p && r.StartOffset == 0 && r.EndNode == p && r.EndOffset == 1);
        r.Unregister();
        r.Unregister();
        Assert.False(r.IsRegistered);
        Assert.Equal(0, d.LiveRanges.RangeCount);
        // an unregistered range keeps its last points and is no longer adjusted
        p.AppendChild(d.CreateElement("x"));
        p.FirstChild.Remove();
        Assert.Equal(1, r.EndOffset);
    }

    [Fact]
    public void Stale_nodes_are_refused()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("i");
        d.Release(e);
        Assert.Equal(DomExceptionKind.StaleNode, Assert.Throws<DomException>(() => d.LiveRanges.Register(new BoundaryPoint(e, 0))).Kind);
    }

    [Fact]
    public void The_limit_is_checked_before_registering()
    {
        MutableDocument d = Doc("<p id=p></p>", new MutableDocumentOptions { MaxLiveRanges = 3 });
        MutableNode p = Find(d, "p");
        d.LiveRanges.Register(new BoundaryPoint(p, 0));
        d.LiveRanges.Register(new BoundaryPoint(p, 0));
        d.LiveRanges.RegisterIterator(p, p, true);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => d.LiveRanges.Register(new BoundaryPoint(p, 0))).Kind);
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => d.LiveRanges.RegisterIterator(p, p, true)).Kind);
        Assert.Equal(2, d.LiveRanges.RangeCount);
        Assert.Equal(1, d.LiveRanges.IteratorCount);
    }

    [Fact]
    public void A_fragment_shifts_points_after_the_reference_by_its_child_count()
    {
        MutableDocument d = Doc("<div id=p><i></i><i></i><i></i></div>");
        MutableNode p = Find(d, "p");
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(p, 1), new BoundaryPoint(p, 3));
        MutableNode f = d.CreateDocumentFragment();
        f.AppendChild(d.CreateElement("a"));
        f.AppendChild(d.CreateElement("b"));
        f.AppendChild(d.CreateElement("c"));
        // before the second child: offset 1 is not after it, offset 3 is
        p.InsertBefore(f, p.FirstChild.NextSibling);
        Assert.Equal(1, r.StartOffset);
        Assert.Equal(6, r.EndOffset);
        // appending at the end moves nothing
        MutableNode g = d.CreateDocumentFragment();
        g.AppendChild(d.CreateElement("z"));
        p.AppendChild(g);
        Assert.Equal(6, r.EndOffset);
    }

    [Fact]
    public void Points_in_a_detached_tree_follow_edits_there()
    {
        MutableDocument d = Doc("");
        MutableNode root = d.CreateElement("div");
        MutableNode a = root.AppendChild(d.CreateElement("a"));
        MutableNode t = root.AppendChild(d.CreateTextNode("hello"));
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(t, 3), new BoundaryPoint(root, 2));
        a.Remove();
        Assert.Equal(new BoundaryPoint(t, 3), r.Start);
        Assert.Equal(new BoundaryPoint(root, 1), r.End);
        t.Remove();
        // the text node left its parent: points inside it move to where it was
        Assert.Equal(new BoundaryPoint(root, 0), r.Start);
        Assert.Equal(new BoundaryPoint(root, 0), r.End);
    }

    [Fact]
    public void Shadow_trees_are_trees_of_their_own()
    {
        MutableDocument d = Doc("<div id=h></div>");
        MutableNode host = Find(d, "h");
        MutableNode sr = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode x = sr.AppendChild(d.CreateElement("x"));
        MutableNode y = sr.AppendChild(d.CreateElement("y"));
        LiveRange inShadow = d.LiveRanges.Register(new BoundaryPoint(sr, 2), new BoundaryPoint(y, 0));
        MutableNode body = host.Parent;
        LiveRange inLight = d.LiveRanges.Register(new BoundaryPoint(body, 1));
        // removing the host does not move points inside its shadow root: a shadow root is not a descendant of its host
        host.Remove();
        Assert.Equal(new BoundaryPoint(sr, 2), inShadow.Start);
        Assert.Equal(new BoundaryPoint(y, 0), inShadow.End);
        Assert.Equal(0, inLight.StartOffset);
        // edits inside the shadow tree move its points
        x.Remove();
        Assert.Equal(new BoundaryPoint(sr, 1), inShadow.Start);
        y.Remove();
        Assert.Equal(new BoundaryPoint(sr, 0), inShadow.Start);
        Assert.Equal(new BoundaryPoint(sr, 0), inShadow.End);
    }

    [Fact]
    public void Replace_all_paths_collapse_points_inside_the_old_children()
    {
        MutableDocument d = Doc("<div id=p>one<b>two</b>three</div>");
        MutableNode p = Find(d, "p");
        MutableNode two = p.FirstChild.NextSibling.FirstChild;
        LiveRange inside = d.LiveRanges.Register(new BoundaryPoint(two, 1), new BoundaryPoint(p, 3));
        p.SetTextContent("new");
        Assert.Equal(new BoundaryPoint(p, 0), inside.Start);
        Assert.Equal(new BoundaryPoint(p, 0), inside.End);

        MutableNode q = d.CreateElement("div");
        q.SetInnerHtml("<i>a</i><i>b</i>");
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(q.LastChild.FirstChild, 1), new BoundaryPoint(q, 2));
        q.SetInnerHtml("<u></u>");
        Assert.Equal(new BoundaryPoint(q, 0), r.Start);
        Assert.Equal(new BoundaryPoint(q, 0), r.End);
    }

    [Fact]
    public void Setting_data_collapses_points_even_when_the_data_is_equal()
    {
        MutableDocument d = Doc("<p id=p>abc</p>");
        MutableNode t = Find(d, "p").FirstChild;
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(t, 2), new BoundaryPoint(t, 3));
        t.SetData("abc");
        Assert.Equal(0, r.StartOffset);
        Assert.Equal(0, r.EndOffset);
    }

    [Fact]
    public void Offsets_count_UTF16_code_units()
    {
        MutableDocument d = Doc("<p id=p>a\U0001F600b</p>");
        MutableNode t = Find(d, "p").FirstChild;
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(t, 4));
        t.InsertData(1, "xy");
        Assert.Equal(6, r.StartOffset);
        t.DeleteData(1, 4);
        Assert.Equal(2, r.StartOffset);
    }

    [Fact]
    public void SplitText_moves_points_to_the_new_node_and_past_it_in_the_parent()
    {
        MutableDocument d = Doc("<p id=p>hello<i></i></p>");
        MutableNode p = Find(d, "p");
        MutableNode t = p.FirstChild;
        LiveRange a = d.LiveRanges.Register(new BoundaryPoint(t, 4), new BoundaryPoint(t, 2));
        LiveRange b = d.LiveRanges.Register(new BoundaryPoint(p, 1), new BoundaryPoint(p, 2));
        MutableNode tail = t.SplitText(2);
        Assert.Equal("llo", tail.Data);
        Assert.Equal(new BoundaryPoint(tail, 2), a.Start);
        Assert.Equal(new BoundaryPoint(t, 2), a.End);
        // (p,1) was right after the text node: it follows the split; (p,2) was after the element
        Assert.Equal(new BoundaryPoint(p, 2), b.Start);
        Assert.Equal(new BoundaryPoint(p, 3), b.End);
        Assert.Equal(DomExceptionKind.IndexSizeError, Assert.Throws<DomException>(() => t.SplitText(3)).Kind);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => p.SplitText(0)).Kind);
    }

    [Fact]
    public void Releasing_a_node_resets_points_in_it_and_stops_its_iterators()
    {
        MutableDocument d = Doc("");
        MutableNode root = d.CreateElement("div");
        MutableNode kid = root.AppendChild(d.CreateElement("i"));
        MutableNode keep = d.CreateElement("section");
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(kid, 0), new BoundaryPoint(keep, 0));
        LiveNodeIterator it = d.LiveRanges.RegisterIterator(root, kid, true);
        LiveNodeIterator other = d.LiveRanges.RegisterIterator(keep, keep, true);
        d.Release(root);
        Assert.Equal(new BoundaryPoint(d.Root, 0), r.Start);
        Assert.Equal(new BoundaryPoint(keep, 0), r.End);
        Assert.False(it.IsRegistered);
        Assert.True(other.IsRegistered);
        Assert.Equal(1, d.LiveRanges.IteratorCount);
    }

    [Fact]
    public void Iterator_candidate_reference_is_adjusted_too()
    {
        MutableDocument d = Doc("<div id=p><a id=a><i id=i></i></a><b id=b></b></div>");
        MutableNode p = Find(d, "p");
        LiveNodeIterator it = d.LiveRanges.RegisterIterator(p, Find(d, "i"), false);
        it.SetCandidate(Find(d, "b"), true);
        Find(d, "a").Remove();
        Assert.True(it.Reference == p && !it.PointerBeforeReference);
        Assert.True(it.CandidateReference == Find(d, "b") && it.CandidatePointerBeforeReference);
        Find(d, "b").Remove();
        Assert.True(it.CandidateReference == p && !it.CandidatePointerBeforeReference);
        it.ClearCandidate();
        Assert.True(it.CandidateReference.IsNull);
    }

    [Fact]
    public void A_removed_ancestor_of_the_root_leaves_the_iterator_alone()
    {
        MutableDocument d = Doc("<div id=p><a id=a><i id=i></i></a></div>");
        MutableNode a = Find(d, "a");
        MutableNode i = Find(d, "i");
        LiveNodeIterator it = d.LiveRanges.RegisterIterator(a, i, false);
        Find(d, "p").Remove();
        Assert.True(it.Reference == i);
        a.Remove();
        Assert.True(it.Reference == i);
    }

    [Fact]
    public void Registered_ranges_cost_no_allocation_beyond_the_edit_itself()
    {
        // The same edits, measured with nothing registered and with many ranges and iterators registered: the adjustment allocates nothing.
        long bare = Measure(register: false);
        long registered = Measure(register: true);
        Assert.Equal(bare, registered);
    }

    private static long Measure(bool register)
    {
        MutableDocument d = Doc("<div id=p><i></i><b></b><u></u>text</div>");
        MutableNode p = Find(d, "p");
        MutableNode text = p.LastChild;
        MutableNode i = p.FirstChild;
        if (register)
        {
            for (int k = 0; k < 40; k++)
            {
                d.LiveRanges.Register(new BoundaryPoint(p, k % 4), new BoundaryPoint(text, k % 5));
            }

            d.LiveRanges.RegisterIterator(p, text, true);
        }

        void Edit()
        {
            i.Remove();
            p.AppendChild(i);
            p.InsertBefore(i, p.FirstChild);
            text.InsertData(1, "x");
            text.DeleteData(1, 1);
            text.ReplaceData(0, 2, "te");
        }

        for (int k = 0; k < 50; k++)
        {
            Edit();
        }

        return AllocationProbe.Smallest(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 200; k++)
            {
                Edit();
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }

    [Fact]
    public void Edits_with_a_mutation_observer_and_hooks_move_points_the_same_way()
    {
        foreach (int mode in new[] { 0, 1, 2, 3 })
        {
            MutableDocument d = Doc("<div id=p><i id=i></i><b id=b></b><u id=u></u></div>");
            if ((mode & 1) != 0)
            {
                new MutationObserver((_, _) => { }).Observe(d.Root, new MutationObserverInit { ChildList = true, Subtree = true });
            }

            if ((mode & 2) != 0)
            {
                d.AddMutationHooks(new MutationHooks());
            }

            MutableNode p = Find(d, "p");
            LiveRange r = d.LiveRanges.Register(new BoundaryPoint(p, 2), new BoundaryPoint(p, 3));
            // move the last child to the front: the removal comes first, then the insertion before the old first child
            p.InsertBefore(Find(d, "u"), Find(d, "i"));
            Assert.True(r.StartOffset == 3 && r.EndOffset == 3, "mode " + mode + ": " + r.StartOffset + "," + r.EndOffset);
            p.ReplaceChild(Find(d, "u"), Find(d, "b"));
            Assert.True(r.StartOffset == 1 && r.EndOffset == 1, "mode " + mode + " replace: " + r.StartOffset + "," + r.EndOffset);
        }
    }
}
