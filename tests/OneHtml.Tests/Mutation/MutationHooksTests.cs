using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The synchronous mutation hooks, the tree-version counters and the Release guarantee of the mutable layer.</summary>
public class MutationHooksTests
{
    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static string Name(MutableNode n) => n.IsNull ? "-" : n.Kind == NodeKind.Element ? (n.GetAttribute("id") ?? n.LocalName) : "#" + n.Kind.ToString().ToLowerInvariant();

    // Records every step as text, in the order they ran.
    private sealed class Log : MutationHooks
    {
        public List<string> Lines { get; } = [];
        public Action<string, MutableNode>? Reenter { get; set; }

        public override void InsertionSteps(MutableNode inserted)
        {
            Lines.Add("insert " + Name(inserted));
            Reenter?.Invoke("insert", inserted);
        }

        public override void PostConnectionSteps(MutableNode connected)
        {
            Lines.Add("post " + Name(connected));
            Reenter?.Invoke("post", connected);
        }

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent)
        {
            Lines.Add("remove " + Name(removed) + " from " + Name(oldParent));
            Reenter?.Invoke("remove", removed);
        }

        public override void ChildrenChangedSteps(MutableNode parent) => Lines.Add("children " + Name(parent));

        public override void CloningSteps(MutableNode copy, MutableNode source, bool subtree) => Lines.Add("clone " + Name(copy) + " of " + Name(source) + (subtree ? " deep" : string.Empty));

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) =>
            Lines.Add("attr " + Name(element) + " " + localName + " " + (oldValue ?? "null") + "->" + (value ?? "null"));
    }

    // ---- B: hooks in spec order ----

    [Fact]
    public void Insertion_runs_insertion_steps_in_tree_order_then_children_changed_then_post_connection()
    {
        MutableDocument d = Doc("<div id=p></div>");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode a = d.CreateElement("section");
        a.SetAttribute("id", "a");
        MutableNode b = a.AppendChild(d.CreateElement("b"));
        b.SetAttribute("id", "b");
        log.Lines.Clear();
        Find(d, "p").AppendChild(a);
        Assert.Equal(["insert a", "insert b", "children p", "post a", "post b"], log.Lines);
    }

    [Fact]
    public void Insertion_of_a_fragment_inserts_node_by_node_and_posts_after_all_of_them()
    {
        MutableDocument d = Doc("<div id=p><i id=ref></i></div>");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode f = d.CreateDocumentFragment();
        MutableNode x = f.AppendChild(d.CreateElement("x"));
        x.SetAttribute("id", "x");
        MutableNode y = f.AppendChild(d.CreateElement("y"));
        y.SetAttribute("id", "y");
        log.Lines.Clear();
        Find(d, "p").InsertBefore(f, Find(d, "ref"));
        Assert.Equal(["remove x from #documentfragment", "children #documentfragment", "remove y from #documentfragment", "children #documentfragment", "insert x", "insert y", "children p", "post x", "post y"], log.Lines.Where(l => !l.StartsWith("attr", StringComparison.Ordinal)).ToList());
    }

    [Fact]
    public void Insertion_into_a_detached_tree_has_no_post_connection_steps()
    {
        MutableDocument d = Doc("");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode a = d.CreateElement("a");
        MutableNode b = d.CreateElement("b");
        a.AppendChild(b);
        Assert.Equal(["insert b", "children a"], log.Lines);
    }

    [Fact]
    public void Removal_runs_removing_steps_for_the_node_and_its_descendants_then_children_changed()
    {
        MutableDocument d = Doc("<div id=p><section id=a><b id=b></b></section></div>");
        var log = new Log();
        d.AddMutationHooks(log);
        Find(d, "a").Remove();
        Assert.Equal(["remove a from p", "remove b from -", "children p"], log.Lines);
    }

    [Fact]
    public void Replace_runs_the_removal_then_the_insertion()
    {
        MutableDocument d = Doc("<div id=p><i id=old></i></div>");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode n = d.CreateElement("u");
        n.SetAttribute("id", "new");
        log.Lines.Clear();
        Find(d, "p").ReplaceChild(n, Find(d, "old"));
        Assert.Equal(["remove old from p", "children p", "insert new", "children p", "post new"], log.Lines);
    }

    [Fact]
    public void Replace_all_removes_each_child_then_inserts_once()
    {
        MutableDocument d = Doc("<div id=p><i id=i1></i><i id=i2></i></div>");
        var log = new Log();
        d.AddMutationHooks(log);
        Find(d, "p").SetInnerHtml("<b id=nb></b>");
        Assert.Equal(["remove i1 from p", "children p", "remove i2 from p", "children p", "remove nb from #documentfragment", "children #documentfragment", "insert nb", "children p", "post nb"], log.Lines.Where(l => !l.StartsWith("attr", StringComparison.Ordinal)).ToList());
    }

    [Fact]
    public void Attribute_change_steps_run_after_the_change_for_add_change_same_value_and_remove()
    {
        MutableDocument d = Doc("<p id=p></p>");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode p = Find(d, "p");
        p.SetAttribute("a", "1");
        p.SetAttribute("a", "2");
        p.SetAttribute("a", "2");
        p.RemoveAttribute("a");
        p.AddClass("k");
        Assert.Equal(["attr p a null->1", "attr p a 1->2", "attr p a 2->2", "attr p a 2->null", "attr p class null->k"], log.Lines);
    }

    [Fact]
    public void Attribute_change_steps_see_the_new_value_when_they_run()
    {
        MutableDocument d = Doc("<p id=p></p>");
        string? seen = null;
        d.AddMutationHooks(new Probe(a => seen = a));
        Find(d, "p").SetAttribute("title", "now");
        Assert.Equal("now", seen);
    }

    private sealed class Probe(Action<string?> onAttr) : MutationHooks
    {
        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) => onAttr(element.GetAttribute(localName));
    }

    [Fact]
    public void Cloning_steps_run_for_each_copied_node_in_tree_order()
    {
        MutableDocument d = Doc("<div id=p><b id=b>x</b><i id=i></i></div>");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode copy = d.CloneNode(Find(d, "p"), deep: true);
        Assert.Equal(["attr p id null->p", "clone p of p deep", "attr b id null->b", "clone b of b deep", "clone #text of #text deep", "attr i id null->i", "clone i of i deep"], log.Lines);
        log.Lines.Clear();
        d.CloneNode(Find(d, "p"));
        Assert.Equal(["attr p id null->p", "clone p of p"], log.Lines);
        Assert.False(copy.IsNull);
    }

    [Fact]
    public void Hooks_filter_by_element_local_name_and_namespace()
    {
        MutableDocument d = Doc("<div id=p></div>");
        var forImg = new Log();
        var forSvgA = new Log();
        var forAll = new Log();
        d.AddMutationHooks(forImg, "img");
        d.AddMutationHooks(forSvgA, "a", ElementNamespace.Svg);
        d.AddMutationHooks(forAll);
        MutableNode p = Find(d, "p");
        MutableNode img = p.AppendChild(d.CreateElement("img"));
        MutableNode a = p.AppendChild(d.CreateElement("a"));
        MutableNode svgA = p.AppendChild(d.CreateElement("a", ElementNamespace.Svg));
        p.AppendChild(d.CreateTextNode("t"));
        img.SetAttribute("src", "x");
        Assert.Equal(["insert img", "post img", "attr img src null->x"], forImg.Lines.Where(l => !l.StartsWith("children", StringComparison.Ordinal)).ToList());
        Assert.Equal(["insert a", "post a"], forSvgA.Lines);
        Assert.Contains("insert #text", forAll.Lines);
        Assert.Contains("insert a", forAll.Lines);
        Assert.False(a.IsNull || svgA.IsNull);
    }

    [Fact]
    public void Children_changed_steps_are_filtered_by_the_parent()
    {
        MutableDocument d = Doc("<ul id=u></ul><div id=p></div>");
        var forUl = new Log();
        d.AddMutationHooks(forUl, "ul");
        Find(d, "u").AppendChild(d.CreateElement("li"));
        Find(d, "p").AppendChild(d.CreateElement("li"));
        Assert.Equal(["children u"], forUl.Lines);
    }

    [Fact]
    public void Disposing_a_registration_removes_it_and_a_step_may_register_or_remove_hooks()
    {
        MutableDocument d = Doc("<div id=p></div>");
        var log = new Log();
        IDisposable reg = d.AddMutationHooks(log);
        Find(d, "p").SetAttribute("a", "1");
        reg.Dispose();
        reg.Dispose();
        Find(d, "p").SetAttribute("a", "2");
        Assert.Single(log.Lines);

        var late = new Log();
        IDisposable? self = null;
        self = d.AddMutationHooks(new Reg(() =>
        {
            d.AddMutationHooks(late);
            self!.Dispose();
        }));
        Find(d, "p").SetAttribute("a", "3");
        Find(d, "p").SetAttribute("a", "4");
        Assert.Equal(["attr p a 3->4"], late.Lines);
    }

    private sealed class Reg(Action act) : MutationHooks
    {
        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) => act();
    }

    [Fact]
    public void A_step_may_edit_the_tree_post_connection_steps_run_after_the_whole_insert()
    {
        MutableDocument d = Doc("<div id=p></div>");
        var log = new Log();
        // When the first element of a two-element fragment is inserted, the step adds an attribute to the other one, still in the fragment.
        MutableNode f = d.CreateDocumentFragment();
        MutableNode x = f.AppendChild(d.CreateElement("x"));
        x.SetAttribute("id", "x");
        MutableNode y = f.AppendChild(d.CreateElement("y"));
        y.SetAttribute("id", "y");
        bool yConnectedDuringX = true;
        bool yConnectedAtPost = false;
        log.Reenter = (kind, n) =>
        {
            if (kind == "insert" && n == x)
            {
                yConnectedDuringX = y.IsConnected;
            }

            if (kind == "post" && n == x)
            {
                yConnectedAtPost = y.IsConnected;
            }
        };
        d.AddMutationHooks(log);
        Find(d, "p").AppendChild(f);
        Assert.False(yConnectedDuringX);
        Assert.True(yConnectedAtPost);
    }

    [Fact]
    public void A_step_that_moves_a_not_yet_inserted_node_keeps_the_tree_consistent()
    {
        MutableDocument d = Doc("<div id=p></div><div id=q></div>");
        MutableNode f = d.CreateDocumentFragment();
        MutableNode x = f.AppendChild(d.CreateElement("x"));
        MutableNode y = f.AppendChild(d.CreateElement("y"));
        var log = new Log();
        log.Reenter = (kind, n) =>
        {
            if (kind == "insert" && n == x)
            {
                Find(d, "q").AppendChild(y);
            }
        };
        d.AddMutationHooks(log, "x");
        Find(d, "p").AppendChild(f);
        // y was taken by q during x's insertion; inserting it afterwards takes it back out of q, as the DOM's insert does.
        Assert.Equal("<x></x><y></y>", d.SerializeChildren(Find(d, "p")));
        Assert.Equal(string.Empty, d.SerializeChildren(Find(d, "q")));
    }

    [Fact]
    public void A_removing_step_that_releases_the_removed_node_leaves_the_record_with_a_matching_handle()
    {
        MutableDocument d = Doc("<div id=p><i id=gone></i></div>");
        MutableNode gone = Find(d, "gone");
        var records = new List<MutationRecord>();
        var mo = new MutationObserver((r, _) => records.AddRange(r));
        mo.Observe(Find(d, "p"), new() { ChildList = true });
        d.AddMutationHooks(new Releaser(d), "i");
        Find(d, "p").RemoveChild(gone);
        d.NotifyMutationObservers();
        Assert.True(gone.IsStale);
        Assert.Equal(gone, Assert.Single(Assert.Single(records).RemovedNodes));
    }

    private sealed class Releaser(MutableDocument d) : MutationHooks
    {
        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => d.Release(removed);
    }

    [Fact]
    public void Hooks_fire_for_every_kind_of_edit_of_the_layer()
    {
        MutableDocument d = Doc("<div id=p>text</div>");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode p = Find(d, "p");
        p.SetTextContent("new");
        p.SetInnerHtml("<b id=b></b>");
        p.InsertAdjacentHtml(InsertPosition.BeforeEnd, "<i id=i></i>");
        p.ReplaceChildren([d.CreateElement("u")]);
        p.PrependChild(d.CreateTextNode("a"));
        p.FirstChild.Normalize();
        Assert.Contains(log.Lines, l => l.StartsWith("insert", StringComparison.Ordinal));
        Assert.Contains(log.Lines, l => l.StartsWith("remove", StringComparison.Ordinal));
        Assert.Equal("a<u></u>", d.SerializeChildren(p));
    }

    [Fact]
    public void A_document_with_no_hooks_pays_nothing_and_a_disposed_registration_leaves_nothing_behind()
    {
        MutableDocument d = Doc("<div id=a><p id=p>text</p><i id=i></i></div>");
        MutableNode a = Find(d, "a"), p = Find(d, "p"), i = Find(d, "i");
        MutableNode text = p.FirstChild;
        d.AddMutationHooks(new Log()).Dispose();
        for (int w = 0; w < 5; w++)
        {
            Churn(a, p, i, text);
        }

        long sink = 0;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 1000; k++)
            {
                sink += Churn(a, p, i, text);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

                Assert.Equal(0, AllocationProbe.Smallest(Pass));
        Assert.True(sink > 0);
    }

    private static int Churn(MutableNode a, MutableNode p, MutableNode i, MutableNode text)
    {
        a.InsertBefore(i, p);
        a.AppendChild(i);
        p.SetAttribute("id", "p");
        text.SetData("text");
        p.RemoveAttribute("missing");
        long v = a.Document!.TreeVersion + a.Document.GetAttributeVersion("id");
        int n = 0;
        foreach (MutableNode c in a.Children)
        {
            n += c.IsNull ? 0 : 1;
        }

        return n + (v > 0 ? 0 : 1);
    }

    [Fact]
    public void A_parser_that_builds_through_the_layer_fires_the_same_hooks()
    {
        // The seam for a parser: it builds with CreateElement/AppendChild/InsertBefore like any caller, so every insertion is seen.
        MutableDocument d = Doc("<div id=p></div>");
        var log = new Log();
        d.AddMutationHooks(log);
        MutableNode p = Find(d, "p");
        MutableNode cur = p;
        foreach (string tag in new[] { "section", "span" })
        {
            MutableNode e = d.CreateElement(tag);
            cur.AppendChild(e);
            cur = e;
        }

        cur.AppendChild(d.CreateTextNode("hi"));
        Assert.Equal(["insert section", "children p", "post section", "insert span", "children section", "post span", "insert #text", "children span", "post #text"], log.Lines);
    }

    // ---- C: tree version ----

    [Fact]
    public void Tree_version_increases_with_every_change_and_is_readable_mid_transaction()
    {
        MutableDocument d = Doc("<div id=a><p id=p>t</p></div>");
        MutableNode a = Find(d, "a"), p = Find(d, "p");
        long v0 = d.TreeVersion;
        MutableNode e = d.CreateElement("i");
        Assert.Equal(v0, d.TreeVersion);
        a.AppendChild(e);
        long v1 = d.TreeVersion;
        Assert.True(v1 > v0);
        e.SetAttribute("x", "1");
        long v2 = d.TreeVersion;
        Assert.True(v2 > v1);
        e.SetAttribute("x", "1");
        Assert.True(d.TreeVersion > v2);
        p.FirstChild.SetData("u");
        long v3 = d.TreeVersion;
        Assert.True(v3 > v2);
        e.Remove();
        Assert.True(d.TreeVersion > v3);
        long before = d.TreeVersion;
        d.Commit();
        Assert.Equal(before, d.TreeVersion);
        a.RemoveAttribute("nothing");
        Assert.Equal(before, d.TreeVersion);
    }

    [Fact]
    public void Tree_version_is_monotonic_across_random_edits_and_reads_inside_steps_are_current()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableNode a = Find(d, "a");
        long last = d.TreeVersion;
        var seenInStep = new List<long>();
        d.AddMutationHooks(new Probe(_ => seenInStep.Add(d.TreeVersion)));
        for (int k = 0; k < 50; k++)
        {
            if (k % 3 == 0)
            {
                a.AppendChild(d.CreateElement("p"));
            }
            else if (k % 3 == 1)
            {
                a.SetAttribute("n", k.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            else
            {
                a.LastChild.Remove();
            }

            Assert.True(d.TreeVersion > last);
            last = d.TreeVersion;
            if (k % 7 == 0)
            {
                d.Commit();
            }
        }

        Assert.Equal(seenInStep.OrderBy(x => x).ToList(), seenInStep);
    }

    [Fact]
    public void Attribute_versions_count_changes_of_one_attribute_name()
    {
        MutableDocument d = Doc("<div id=a class=x></div>");
        MutableNode a = Find(d, "a");
        Assert.Equal(0, d.GetAttributeVersion("never-seen"));
        long idv = d.GetAttributeVersion("id");
        long classv = d.GetAttributeVersion("class");
        a.AddClass("y");
        Assert.Equal(classv + 1, d.GetAttributeVersion("class"));
        Assert.Equal(idv, d.GetAttributeVersion("id"));
        a.AppendChild(d.CreateElement("b"));
        Assert.Equal(classv + 1, d.GetAttributeVersion("class"));
        a.SetAttribute("id", "a");
        a.RemoveAttribute("id");
        Assert.Equal(idv + 2, d.GetAttributeVersion("id"));
    }

    // ---- D: Release on the writer thread at any time for a detached root ----

    [Fact]
    public void Release_is_legal_mid_transaction_and_after_the_nodes_were_touched()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableNode a = Find(d, "a");
        MutableNode e = d.CreateElement("p");
        e.SetAttribute("x", "1");
        e.AppendChild(d.CreateTextNode("t"));
        a.AppendChild(e);
        a.RemoveChild(e);
        d.Release(e);
        Assert.True(e.IsStale);
        Assert.True(d.HasPendingChanges);
        DocumentCommit c = d.Commit();
        Assert.Equal("<div id=\"a\"></div>", d.SerializeNode(a));
        Assert.NotNull(c.Snapshot);
        MutableNode again = d.CreateElement("q");
        Assert.False(again.IsStale);
        Assert.Throws<DomException>(() => e.AppendChild(d.CreateElement("z")));
    }

    [Fact]
    public void Release_is_legal_from_observers_commit_observers_and_hooks()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableNode a = Find(d, "a");
        var detached = new List<MutableNode>();
        for (int k = 0; k < 3; k++)
        {
            detached.Add(d.CreateElement("p"));
        }

        var mo = new MutationObserver((_, _) => d.Release(detached[0]));
        mo.Observe(a, new() { Attributes = true });
        bool once = false;
        d.Observe(_ =>
        {
            if (!once)
            {
                once = true;
                d.Release(detached[1]);
            }
        });
        d.AddMutationHooks(new HookRelease(() => d.Release(detached[2])), "div");
        a.SetAttribute("x", "1");
        d.NotifyMutationObservers();
        Assert.True(detached[0].IsStale);
        Assert.True(detached[2].IsStale);
        d.Commit();
        Assert.True(detached[1].IsStale);
        a.AppendChild(d.CreateElement("ok"));
        d.Commit();
    }

    private sealed class HookRelease(Action act) : MutationHooks
    {
        private bool _done;

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value)
        {
            if (!_done)
            {
                _done = true;
                act();
            }
        }
    }

    [Fact]
    public void Release_of_an_attached_node_or_the_root_is_still_refused()
    {
        MutableDocument d = Doc("<div id=a></div>");
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => d.Release(Find(d, "a"))).Kind);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => d.Release(d.Root)).Kind);
    }
}
