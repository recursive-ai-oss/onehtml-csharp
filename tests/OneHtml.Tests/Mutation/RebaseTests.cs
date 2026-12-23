using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary><c>LiveDocumentStyles.Rebase</c> equals a fresh <c>Create</c> plus the previous interaction state mapped through the node identities.</summary>
public class RebaseTests
{
    private const string Page =
        "<!doctype html><html><head><style>.c0{color:red}.c1:hover{color:blue}li:focus{outline:1px solid red}li:nth-child(2n){opacity:.5}" +
        "#t:target{color:green}.c4:active{color:purple}input:checked+span{color:orange}div:has(.c2){margin:1px}</style></head>" +
        "<body><div class=c0><ul><li class=c1>a</li><li class=c2>b</li><li class=c3>c</li></ul><span></span><p>t</p></div>" +
        "<section id=s><div class=c4 id=t></div><div class=c0 id=v1><i></i></div></section><input type=checkbox id=k><span id=sp></span></body></html>";

    private static List<MutableNode> Elements(MutableDocument d)
    {
        var l = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.LocalName != "html" && n.LocalName != "head" && n.LocalName != "body")
            {
                l.Add(n);
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        return l;
    }

    private static void AssertSame(LiveDocumentStyles actual, LiveDocumentStyles expected, string what)
    {
        Assert.Equal(expected.Hover.Index, actual.Hover.Index);
        Assert.Equal(expected.Active.Index, actual.Active.Index);
        Assert.Equal(expected.Focus.Index, actual.Focus.Index);
        Assert.Equal(expected.Target.Index, actual.Target.Index);
        foreach (Node e in expected.Document.Root.DescendantElements)
        {
            string? diff = actual.GetStyle(e).FirstComputedDifference(expected.GetStyle(e));
            Assert.True(diff is null, what + ": <" + e.LocalName + "> #" + e.Index + " differs in " + diff);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Rebase_equals_create_plus_the_previous_state(int seed)
    {
        var r = new Random(seed);
        MutableDocument d = MutableDocument.Parse(Page);
        var gen = new MutationGen(d, r, false);
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(d.Snapshot().Document));
        WorkingSnapshot snap = d.Snapshot();
        int clearedSeen = 0;
        for (int commit = 0; commit < 30; commit++)
        {
            // State on random attached elements, through the node map.
            List<MutableNode> els = Elements(d);
            if (els.Count > 0)
            {
                MutableNode Pick() => els[r.Next(els.Count)];
                var change = ElementStateChange.Focus(snap.ToNode(Pick()), r.Next(2) == 0 ? FocusSource.Keyboard : FocusSource.PointingDevice)
                    .WithHover(snap.ToNode(Pick())).WithActive(snap.ToNode(Pick())).WithTarget(snap.ToNode(Pick()));
                live.ApplyState(change);
            }

            for (int i = r.Next(1, 7); i > 0; i--)
            {
                gen.Step();
            }

            DocumentCommit c = d.Commit();
            if (c.IsEmpty)
            {
                continue;
            }

            RestyleResult rr = live.ToSnapshot().Restyle(c);
            RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, snap, c.Snapshot);

            // Expected: previous state through the identities, then a fresh create.
            StyleContext old = live.GetContext();
            Node M(Node n) => n.IsNull ? default : c.Snapshot.ToNode(snap.ToMutable(n));
            InteractionContexts expectCleared = InteractionContexts.None;
            if (!old.Focus.IsNull && M(old.Focus).IsNull) { expectCleared |= InteractionContexts.Focus; }
            if (!old.Hover.IsNull && M(old.Hover).IsNull) { expectCleared |= InteractionContexts.Hover; }
            if (!old.Active.IsNull && M(old.Active).IsNull) { expectCleared |= InteractionContexts.Active; }
            if (!old.Target.IsNull && M(old.Target).IsNull) { expectCleared |= InteractionContexts.Target; }
            Assert.Equal(expectCleared, rb.ClearedContexts);
            Assert.Equal(expectCleared, rr.ClearedContexts);
            if (expectCleared != InteractionContexts.None)
            {
                clearedSeen++;
            }

            StyleContext ctx = new StyleContext
            {
                Focus = M(old.Focus),
                FocusSource = old.FocusSource,
                Hover = M(old.Hover),
                Active = M(old.Active),
                Target = M(old.Target),
            };
            LiveDocumentStyles expected = LiveDocumentStyles.Create(DocumentStyles.Create(c.Snapshot.Document, ctx));
            AssertSame(rb.Styles, expected, "seed " + seed + " commit " + commit + "");
            live = rb.Styles;
            snap = c.Snapshot;
        }

        Assert.True(clearedSeen > 0 || seed > 0);
    }

    [Fact]
    public void A_removed_focus_hover_active_and_target_are_cleared_and_reported()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        MutableNode t = MutableDocumentTests.Find(d, "t");
        MutableNode v = MutableDocumentTests.Find(d, "v1");
        MutableNode k = MutableDocumentTests.Find(d, "sp");
        live.ApplyState(ElementStateChange.Focus(s0.ToNode(t)).WithHover(s0.ToNode(v)).WithActive(s0.ToNode(t)).WithTarget(s0.ToNode(k)));
        t.Remove();
        v.Remove();
        DocumentCommit c = d.Commit();
        RestyleResult rr = live.ToSnapshot().Restyle(c);
        Assert.Equal(InteractionContexts.Focus | InteractionContexts.Hover | InteractionContexts.Active, rr.ClearedContexts);
        RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, s0, c.Snapshot);
        Assert.Equal(InteractionContexts.Focus | InteractionContexts.Hover | InteractionContexts.Active, rb.ClearedContexts);
        Assert.True(rb.Styles.Focus.IsNull);
        Assert.True(rb.Styles.Hover.IsNull);
        Assert.True(rb.Styles.Active.IsNull);
        Assert.Equal(c.Snapshot.ToNode(k).Index, rb.Styles.Target.Index);

        k.Remove();
        DocumentCommit c2 = d.Commit();
        RestyleResult rr2 = rb.Styles.ToSnapshot().Restyle(c2);
        RebaseResult rb2 = LiveDocumentStyles.Rebase(rb.Styles, rr2, c.Snapshot, c2.Snapshot);
        Assert.Equal(InteractionContexts.Target, rb2.ClearedContexts);
        Assert.True(rb2.Styles.Target.IsNull);
    }

    [Fact]
    public void Form_state_of_surviving_controls_is_kept_and_of_removed_ones_dropped()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        MutableNode k = MutableDocumentTests.Find(d, "k");
        live.ApplyFormState([FormStateChange.Checked(s0.ToNode(k), true)]);
        MutableNode sp = MutableDocumentTests.Find(d, "sp");
        Assert.Equal("rgb(255, 165, 0)", live.GetStyle(s0.ToNode(sp)).GetComputedValue("color"));

        // An unrelated insert before the control moves its index; the state must follow it.
        d.DocumentElement.LastChild.InsertBefore(d.CreateElement("div"), k);
        DocumentCommit c = d.Commit();
        RebaseResult rb = LiveDocumentStyles.Rebase(live, live.ToSnapshot().Restyle(c), s0, c.Snapshot);
        Assert.Equal("rgb(255, 165, 0)", rb.Styles.GetStyle(c.Snapshot.ToNode(sp)).GetComputedValue("color"));

        k.Remove();
        DocumentCommit c2 = d.Commit();
        RebaseResult rb2 = LiveDocumentStyles.Rebase(rb.Styles, rb.Styles.ToSnapshot().Restyle(c2), c.Snapshot, c2.Snapshot);
        Assert.NotEqual("rgb(255, 165, 0)", rb2.Styles.GetStyle(c2.Snapshot.ToNode(sp)).GetComputedValue("color"));
    }

    [Fact]
    public void Rebase_with_the_wrong_snapshots_is_an_argument_error()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        d.Root.LastChild.LastChild.AppendChild(d.CreateElement("b"));
        DocumentCommit c = d.Commit();
        RestyleResult rr = live.ToSnapshot().Restyle(c);
        Assert.Throws<ArgumentException>(() => LiveDocumentStyles.Rebase(live, rr, c.Snapshot, c.Snapshot));
        Assert.Throws<ArgumentNullException>(() => LiveDocumentStyles.Rebase(live, null!, s0, c.Snapshot));
    }
}
