using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>DOM "move" (<c>MoveBefore</c>): state that survives it, what observers and the commit report, and every refusal.</summary>
public class MoveBeforeTests
{
    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static DomExceptionKind Refused(Action move) => Assert.Throws<DomException>(move).Kind;

    [Fact]
    public void Every_refusal_leaves_the_tree_alone()
    {
        MutableDocument d = Doc("<div id=a><p id=p>t</p></div><div id=b></div><template id=t><i></i></template>");
        MutableNode a = Find(d, "a"), b = Find(d, "b"), p = Find(d, "p");
        MutableNode loose = d.CreateElement("div");
        long version = d.TreeVersion;

        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => b.MoveBefore(loose, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => loose.MoveBefore(p, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => b.MoveBefore(Doc("<i id=i></i>").DocumentElement, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => b.MoveBefore(Find(d, "t").TemplateContent.FirstChild, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => a.MoveBefore(a, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => p.MoveBefore(a, default)));
        Assert.Equal(DomExceptionKind.NotFoundError, Refused(() => b.MoveBefore(p, a)));
        Assert.Equal(DomExceptionKind.NotFoundError, Refused(() => b.MoveBefore(p, Doc("<i></i>").DocumentElement)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => b.MoveBefore(d.Root.FirstChild, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => p.FirstChild.MoveBefore(b, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => d.Root.MoveBefore(p.FirstChild, default)));
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => d.Root.MoveBefore(p, default)));
        Assert.Throws<ArgumentException>(() => b.MoveBefore(default, default));
        MutableNode released = d.CreateElement("i");
        d.Release(released);
        Assert.Equal(DomExceptionKind.StaleNode, Refused(() => b.MoveBefore(released, default)));

        Assert.Equal(version, d.TreeVersion);
        Assert.Equal(a, p.Parent);
    }

    [Fact]
    public void The_depth_limit_is_checked_before_the_move()
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=a><div></div></div><div id=b><div id=c></div></div>", new MutableDocumentOptions { MaxDepth = 4 });
        Assert.Equal(DomExceptionKind.LimitExceeded, Refused(() => Find(d, "c").MoveBefore(Find(d, "a"), default)));
    }

    [Fact]
    public void A_comment_can_move_around_in_the_document_and_an_element_cannot_join_the_document_element()
    {
        MutableDocument d = Doc("<!--c--><p id=p></p>");
        MutableNode body = Find(d, "p").Parent, comment = body.FirstChild;
        d.Root.MoveBefore(comment, d.Root.FirstChild);
        Assert.Equal(comment, d.Root.FirstChild);
        d.Root.MoveBefore(comment, default);
        Assert.Equal(comment, d.Root.LastChild);
        Assert.Equal(DomExceptionKind.HierarchyRequestError, Refused(() => d.Root.MoveBefore(d.DocumentElement, default)));
    }

    [Theory]
    [InlineData("p", "p")]
    [InlineData("p", "q")]
    [InlineData("q", null)]
    public void A_move_to_where_the_node_already_is_reports_both_records_and_no_change(string node, string? before)
    {
        MutableDocument d = Doc("<div id=a><p id=p></p><p id=q></p></div>");
        MutableNode a = Find(d, "a");
        var records = new List<MutationRecord>();
        new MutationObserver((r, _) => records.AddRange(r)).Observe(a, new() { ChildList = true });
        MutableNode n = Find(d, node);
        Assert.Equal(n, a.MoveBefore(n, before is null ? default : Find(d, before)));
        d.NotifyMutationObservers();

        Assert.Equal(2, records.Count);
        Assert.Equal([Find(d, "p"), Find(d, "q")], a.Children.ToArray());
        DocumentChanges changes = d.Commit().Changes;
        Assert.Empty(changes.Moved);
        Assert.Empty(changes.Inserted);
        Assert.Empty(changes.Removed);
    }

    [Fact]
    public void The_commit_lists_a_moved_node_as_moved_only()
    {
        MutableDocument d = Doc("<div id=a><p id=p><b></b></p><p id=q></p></div><div id=b></div>");
        MutableNode a = Find(d, "a"), b = Find(d, "b"), p = Find(d, "p"), q = Find(d, "q");
        d.Snapshot();
        b.MoveBefore(p, default);
        DocumentChanges changes = d.Commit().Changes;
        MovedNode moved = Assert.Single(changes.Moved);
        Assert.Equal((p, a, b, q), (moved.Node, moved.OldParent, moved.NewParent, moved.OldNextSibling));
        Assert.Empty(changes.Inserted);
        Assert.Empty(changes.Removed);
        Assert.Equal(p, d.Snapshot().ToMutable(d.Snapshot().ToNode(p)));

        // Within one parent, the node that was moved is the one named.
        b.MoveBefore(q, default);
        d.Commit();
        b.MoveBefore(q, p);
        Assert.Equal(q, Assert.Single(d.Commit().Changes.Moved).Node);
    }

    [Fact]
    public void Focus_stays_without_events_and_focus_within_follows_after_a_rebase()
    {
        MutableDocument d = Doc("<style>div:focus-within{color:red}</style><div id=a><span><input id=i value=v></span></div><div id=b></div>");
        MutableNode input = Find(d, "i");
        input.Value = "typed";
        Assert.True(Focus.FocusElement(input));
        var events = new List<string>();
        foreach (string type in (string[])["blur", "focusout", "focus", "focusin"])
        {
            d.Root.AddEventListener(type, e => events.Add(e.Type), new ListenerOptions { Capture = true });
        }

        WorkingSnapshot from = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(from.Document));
        live.ApplyState(d.GetElementStateChange(from));
        Find(d, "b").MoveBefore(input.Parent, default);
        Assert.Equal(input, Focus.FocusedElement(d));
        Assert.Empty(events);
        Assert.Equal("typed", input.Value);
        Assert.True(input.ValueIsDirty);

        DocumentCommit commit = d.Commit();
        RebaseResult rebased = LiveDocumentStyles.Rebase(live, live.ToSnapshot().Restyle(commit), from, commit.Snapshot);
        Assert.Equal(InteractionContexts.None, rebased.ClearedContexts);
        Assert.Equal("rgb(255, 0, 0)", rebased.Styles.GetStyle(commit.Snapshot.ToNode(Find(d, "b"))).GetComputedValue("color"));
        Assert.NotEqual("rgb(255, 0, 0)", rebased.Styles.GetStyle(commit.Snapshot.ToNode(Find(d, "a"))).GetComputedValue("color"));
    }

    [Fact]
    public void An_open_popover_and_a_modal_dialog_keep_their_state_and_run_no_removing_steps()
    {
        MutableDocument d = Doc("<div id=a><div popover id=pop></div><dialog open id=dlg></dialog></div><div id=b></div>");
        MutableNode pop = Find(d, "pop"), dlg = Find(d, "dlg"), b = Find(d, "b");
        d.SetFormState(pop, FormStateKind.PopoverOpen, true);
        d.SetFormState(dlg, FormStateKind.Modal, true);
        var hooks = new Recorder();
        d.AddMutationHooks(hooks);
        b.MoveBefore(pop, default);
        b.MoveBefore(dlg, default);

        Assert.True(pop.Matches(":popover-open"));
        Assert.True(dlg.Matches(":modal"));
        Assert.True(dlg.HasAttribute("open"));
        Assert.Equal(["moving pop from a", "moving dlg from a"], hooks.Log);
    }

    private sealed class Recorder : MutationHooks
    {
        public List<string> Log { get; } = [];

        private static string Name(MutableNode n) => n.Kind == NodeKind.Element ? n.GetAttribute("id") ?? n.LocalName : "#";

        public override void InsertionSteps(MutableNode inserted) => Log.Add("insertion " + Name(inserted));

        public override void PostConnectionSteps(MutableNode connected) => Log.Add("connected " + Name(connected));

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => Log.Add("removing " + Name(removed));

        public override void ChildrenChangedSteps(MutableNode parent) => Log.Add("children " + Name(parent));

        public override void MovingSteps(MutableNode moved, MutableNode oldParent) => Log.Add("moving " + Name(moved) + " from " + Name(oldParent));
    }

    [Fact]
    public void Moving_steps_run_in_shadow_including_tree_order_and_can_be_filtered()
    {
        MutableDocument d = Doc("<div id=a><div id=host><b id=light></b></div></div><div id=b></div>");
        MutableNode host = Find(d, "host");
        MutableNode inner = d.CreateElement("img");
        inner.SetAttribute("id", "inner");
        host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).AppendChild(inner);
        var all = new Recorder();
        var images = new Recorder();
        d.AddMutationHooks(all);
        d.AddMutationHooks(images, "img");
        Find(d, "b").MoveBefore(host, default);

        Assert.Equal("moving host from a", all.Log[0]);
        Assert.Equal("moving inner from a", all.Log[2]);
        Assert.Equal("moving light from a", all.Log[^1]);
        Assert.All(all.Log, l => Assert.StartsWith("moving ", l, StringComparison.Ordinal));
        Assert.Equal(["moving inner from a"], images.Log);
    }

    private sealed class Element(string name, CustomElementCallbacks callbacks, List<string> log) : CustomElementDefinition(name)
    {
        public override CustomElementCallbacks Callbacks => callbacks;

        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

        public override void Connected(MutableNode element) => log.Add("connected");

        public override void Disconnected(MutableNode element) => log.Add("disconnected");

        public override void ConnectedMove(MutableNode element) => log.Add("connectedMove");
    }

    [Theory]
    [InlineData(CustomElementCallbacks.Connected | CustomElementCallbacks.Disconnected | CustomElementCallbacks.ConnectedMove, "connectedMove")]
    [InlineData(CustomElementCallbacks.ConnectedMove, "connectedMove")]
    [InlineData(CustomElementCallbacks.Connected | CustomElementCallbacks.Disconnected, "disconnected connected")]
    [InlineData(CustomElementCallbacks.Connected, "connected")]
    [InlineData(CustomElementCallbacks.Disconnected, "disconnected")]
    [InlineData(CustomElementCallbacks.None, "")]
    public void A_custom_element_gets_connected_move_or_disconnected_then_connected(CustomElementCallbacks callbacks, string expected)
    {
        MutableDocument d = Doc("<div id=a></div><div id=b></div>");
        var log = new List<string>();
        d.CustomElements.Define(new Element("x-a", callbacks, log));
        MutableNode e = d.CreateElement("x-a");
        Find(d, "a").AppendChild(e);
        log.Clear();
        Find(d, "b").MoveBefore(e, default);
        Assert.Equal(expected, string.Join(' ', log));
    }

    [Fact]
    public void Live_ranges_collapse_out_of_the_moved_node_and_shift_in_the_new_parent()
    {
        MutableDocument d = Doc("<div id=a><p id=p>text</p></div><div id=b><i></i><i id=last></i></div>");
        MutableNode a = Find(d, "a"), b = Find(d, "b"), p = Find(d, "p");
        LiveRange inside = d.LiveRanges.Register(new BoundaryPoint(p.FirstChild, 1), new BoundaryPoint(p.FirstChild, 3));
        LiveRange after = d.LiveRanges.Register(new BoundaryPoint(b, 2));
        b.MoveBefore(p, Find(d, "last"));
        Assert.Equal(new BoundaryPoint(a, 0), inside.Start);
        Assert.Equal(new BoundaryPoint(a, 0), inside.End);
        Assert.Equal(new BoundaryPoint(b, 3), after.Start);
    }

    [Fact]
    public void A_disconnected_tree_moves_with_records_and_no_custom_element_reactions()
    {
        MutableDocument d = Doc(string.Empty);
        var log = new List<string>();
        d.CustomElements.Define(new Element("x-a", (CustomElementCallbacks)511, log));
        MutableNode root = d.CreateElement("div"), a = d.CreateElement("div"), b = d.CreateElement("div"), e = d.CreateElement("x-a");
        root.AppendChild(a);
        root.AppendChild(b);
        a.AppendChild(e);
        var records = new List<MutationRecord>();
        new MutationObserver((r, _) => records.AddRange(r)).Observe(root, new() { ChildList = true, Subtree = true });
        d.Commit();
        b.MoveBefore(e, default);
        d.NotifyMutationObservers();

        Assert.Equal(b, e.Parent);
        Assert.Equal([a, b], records.Select(r => r.Target).ToArray());
        Assert.Empty(log);
        Assert.Empty(d.Commit().Changes.Moved);
    }

    [Fact]
    public void A_checked_radio_that_changes_form_unchecks_the_others_of_its_new_group()
    {
        MutableDocument d = Doc("<form id=f><input type=radio name=r id=a checked></form><form id=g><input type=radio name=r id=b checked></form>");
        Find(d, "g").MoveBefore(Find(d, "a"), default);
        Assert.True(Find(d, "a").Checked);
        Assert.False(Find(d, "b").Checked);
    }

    [Fact]
    public void Styles_and_snapshots_equal_fresh_ones_after_random_moves()
    {
        const string Css = "<style>div>p:first-child{color:red} p+p{color:blue} div:has(> .m){color:green} div:empty{color:gray} p:nth-last-child(2){color:pink}</style>";
        MutableDocument d = Doc(Css + "<div id=a><p class=m>1</p><p>2</p></div><div id=b><p>3</p></div><div id=c></div>");
        MutableNode[] parents = [Find(d, "a"), Find(d, "b"), Find(d, "c")];
        MutableNode[] nodes = [.. parents.SelectMany(p => p.Children.ToArray())];
        var random = new Random(7);
        WorkingSnapshot from = d.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(from.Document);
        for (int round = 0; round < 200; round++)
        {
            MutableNode node = nodes[random.Next(nodes.Length)];
            MutableNode parent = parents[random.Next(parents.Length)];
            MutableNode[] kids = [.. parent.Children.ToArray()];
            int at = random.Next(kids.Length + 1);
            parent.MoveBefore(node, at == kids.Length ? default : kids[at]);
            DocumentCommit commit = d.Commit();
            styles = styles.Restyle(commit).Styles;
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
            foreach (MutableNode n in nodes.Concat(parents))
            {
                Node s = commit.Snapshot.ToNode(n);
                Assert.Null(styles.GetStyle(s).FirstComputedDifference(fresh.GetStyle(s)));
            }
        }
    }
}
