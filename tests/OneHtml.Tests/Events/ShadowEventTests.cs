using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>
/// Event paths through shadow trees (DOM 2.5, 2.9, 4.8), translated from shadow-dom/Extensions-to-Event-Interface.html and its
/// siblings. The fixed tree of resources/event-path-test-helpers.js is built with declarative shadow roots.
/// </summary>
public class ShadowEventTests
{
    // -SR: ShadowRoot  -S: Slot. Light children of a host are slotted into the first slot of its root.
    private static string TreeHtml(string mode) =>
        "<div id=A>" +
        "<template shadowrootmode=" + mode + "><div id=A1><template shadowrootmode=" + mode + "><div id=A1a></div></template></div><slot id=A2-S></slot></template>" +
        "<div id=B><template shadowrootmode=" + mode + "><div id=B1>" +
        "<template shadowrootmode=" + mode + "><div id=B1b><template shadowrootmode=" + mode + "><div id=B1b1></div><div id=B1b2></div></template></div><slot id=B1c-S></slot></template>" +
        "<div id=B1a></div></div></template>" +
        "<div id=C></div><div id=D><template shadowrootmode=" + mode + "><div id=D1></div></template></div></div></div>";

    private sealed class Tree
    {
        public readonly MutableDocument Doc;
        public readonly Dictionary<string, MutableNode> Nodes = [];
        public readonly Dictionary<ulong, string> Labels = [];

        public Tree(string mode)
        {
            Doc = EV.Doc(TreeHtml(mode));
            foreach (string id in new[] { "A", "A1", "A1a", "A2-S", "B", "B1", "B1a", "B1b", "B1b1", "B1b2", "B1c-S", "C", "D", "D1" })
            {
                MutableNode n = EV.In(Doc, id);
                Nodes[id] = n;
                Labels[n.Key] = id;
            }

            foreach (string host in new[] { "A", "A1", "B", "B1", "B1b", "D" })
            {
                MutableNode r = EV.RootOf(Doc, host);
                Nodes[host + "-SR"] = r;
                Labels[r.Key] = host + "-SR";
            }
        }

        public string L(EventTargetRef t) => t.IsNull ? "null" : Labels.TryGetValue(t.Node.Key, out string? s) ? s : EV.Name(t);

        public (List<string> Path, List<List<string>> AtTargets, List<string> Related) Run(string target, DomEvent e)
        {
            var path = new List<string>();
            var at = new List<List<string>>();
            var rel = new List<string>();
            foreach (MutableNode n in Nodes.Values)
            {
                n.AddEventListener(e.Type, ev =>
                {
                    path.Add(L(ev.CurrentTarget));
                    rel.Add(ev.RelatedTarget.IsNull ? "null" : L(ev.RelatedTarget));
                    at.Add(ev.ComposedPath().Where(x => x.IsNode && Labels.ContainsKey(x.Node.Key)).Select(L).ToList());
                });
            }

            Nodes[target].DispatchEvent(e);
            return (path, at, rel);
        }
    }

    public static IEnumerable<object[]> Modes() => [["open"], ["closed"]];

    private static List<string> P(params string[] s) => [.. s];

    [Fact]
    public void Composed_path_is_empty_outside_dispatch()
    {
        var e = new DomEvent("my-event");
        Assert.Empty(e.ComposedPath());
        MutableDocument d = EV.Doc("");
        d.DocumentElement.LastChild.DispatchEvent(e);
        Assert.Empty(e.ComposedPath());
        Assert.False(e.Composed);
        Assert.True(new DomEvent("my-event", composed: true).Composed);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Composed_event_leaves_shadow_trees(string mode)
    {
        var t = new Tree(mode);
        var r = t.Run("A1a", new DomEvent("my-event", composed: true, bubbles: true));
        List<string> expected = P("A1a", "A1-SR", "A1", "A-SR", "A");
        Assert.Equal(expected, r.Path);
        Assert.Equal(expected, r.AtTargets[0]);
        Assert.Equal(expected, r.AtTargets[1]);
        Assert.Equal(mode == "open" ? expected : P("A1", "A-SR", "A"), r.AtTargets[2]);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Non_composed_event_stays_in_its_tree(string mode)
    {
        var t = new Tree(mode);
        var r = t.Run("A1a", new DomEvent("my-event", composed: false, bubbles: true));
        Assert.Equal(P("A1a", "A1-SR"), r.Path);
        Assert.Equal(P("A1a", "A1-SR"), r.AtTargets[0]);
        Assert.Equal(P("A1a", "A1-SR"), r.AtTargets[1]);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Non_composed_event_with_related_target(string mode)
    {
        var t = new Tree(mode);
        var e = new MouseEvent("foo", composed: false, bubbles: true) { RelatedTarget = t.Nodes["A2-S"] };
        var r = t.Run("A1a", e);
        Assert.Equal(P("A1a", "A1-SR"), r.Path);
        Assert.Equal(P("A2-S", "A2-S"), r.Related);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Non_composed_event_through_a_slot_with_related_target(string mode)
    {
        var t = new Tree(mode);
        var e = new MouseEvent("foo", bubbles: true) { RelatedTarget = t.Nodes["B1b2"] };
        var r = t.Run("B1a", e);
        List<string> expected = P("B1a", "B1c-S", "B1-SR", "B1", "B-SR");
        List<string> exposed = P("B1a", "B1", "B-SR");
        Assert.Equal(expected, r.Path);
        Assert.Equal(mode == "open" ? expected : exposed, r.AtTargets[0]);
        Assert.Equal(expected, r.AtTargets[1]);
        Assert.Equal(expected, r.AtTargets[2]);
        Assert.Equal(mode == "open" ? expected : exposed, r.AtTargets[3]);
        Assert.Equal(mode == "open" ? expected : exposed, r.AtTargets[4]);
        Assert.Equal(P("B1", "B1b", "B1b", "B1", "B1"), r.Related);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Composed_event_with_related_target_inside_the_path(string mode)
    {
        var t = new Tree(mode);
        var e = new MouseEvent("foo", composed: true, bubbles: true) { RelatedTarget = t.Nodes["A2-S"] };
        var r = t.Run("A1a", e);
        List<string> expected = P("A1a", "A1-SR", "A1", "A-SR");
        List<string> exposed = P("A1", "A-SR");
        Assert.Equal(expected, r.Path);
        Assert.Equal(expected, r.AtTargets[0]);
        Assert.Equal(expected, r.AtTargets[1]);
        Assert.Equal(mode == "open" ? expected : exposed, r.AtTargets[2]);
        Assert.Equal(mode == "open" ? expected : exposed, r.AtTargets[3]);
        Assert.Equal(P("A2-S", "A2-S", "A2-S", "A2-S"), r.Related);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Composed_event_with_related_target_in_another_tree(string mode)
    {
        var t = new Tree(mode);
        var e = new MouseEvent("foo", composed: true, bubbles: true) { RelatedTarget = t.Nodes["A1a"] };
        var r = t.Run("B1a", e);
        List<string> expected = P("B1a", "B1c-S", "B1-SR", "B1", "B-SR", "B", "A2-S", "A-SR", "A");
        List<string> exposedToB1a = P("B1a", "B1", "B-SR", "B", "A");
        List<string> exposedToB1cS = P("B1a", "B1c-S", "B1-SR", "B1", "B-SR", "B", "A");
        List<string> exposedToB = P("B", "A");
        List<string> exposedToA1 = P("B", "A2-S", "A-SR", "A");
        Assert.Equal(expected, r.Path);
        Assert.Equal(mode == "open" ? expected : exposedToB1a, r.AtTargets[0]);
        Assert.Equal(mode == "open" ? expected : exposedToB1cS, r.AtTargets[1]);
        Assert.Equal(mode == "open" ? expected : exposedToB1cS, r.AtTargets[2]);
        Assert.Equal(mode == "open" ? expected : exposedToB1a, r.AtTargets[3]);
        Assert.Equal(mode == "open" ? expected : exposedToB1a, r.AtTargets[4]);
        Assert.Equal(mode == "open" ? expected : exposedToB, r.AtTargets[5]);
        Assert.Equal(mode == "open" ? expected : exposedToA1, r.AtTargets[6]);
        Assert.Equal(mode == "open" ? expected : exposedToA1, r.AtTargets[7]);
        Assert.Equal(mode == "open" ? expected : exposedToB, r.AtTargets[8]);
        Assert.Equal(P("A", "A", "A", "A", "A", "A", "A1", "A1", "A"), r.Related);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Snapshot_helpers_match_the_dispatcher(string mode)
    {
        var t = new Tree(mode);
        WorkingSnapshot s = t.Doc.Snapshot();
        Node b1a = s.ToNode(t.Nodes["B1a"]);
        var items = new EventPathItem[16];
        int n = ShadowDom.ComposedPath(b1a, composed: true, items);
        IEnumerable<string> names = items.Take(n).Select(i => i.InvocationTarget.Kind == NodeKind.Document ? "#document" : t.L(s.ToMutable(i.InvocationTarget))).ToArray();
        Assert.Equal(12, n);
        Assert.Equal(["B1a", "B1c-S", "B1-SR", "B1", "B-SR", "B", "A2-S", "A-SR", "A"], names.Take(9));
        Assert.Equal("A", t.L(s.ToMutable(ShadowDom.Retarget(s.ToNode(t.Nodes["A1a"]), s.ToNode(t.Nodes["B1a"])))));
        Node a1sr = s.ToNode(t.Nodes["A1-SR"]);
        Assert.True(ShadowDom.GetTheParent(a1sr, false).IsNull);
        Assert.Equal("A1", t.L(s.ToMutable(ShadowDom.GetTheParent(a1sr, true))));
        Assert.Equal("B1c-S", t.L(s.ToMutable(ShadowDom.GetTheParent(s.ToNode(t.Nodes["B1a"]), false))));
    }

    [Theory, MemberData(nameof(Modes))]
    public void Capture_and_bubble_listeners_across_shadow_trees(string mode)
    {
        var t = new Tree(mode);
        var log = new List<string>();
        foreach (string id in new[] { "A", "A-SR", "A1", "A1-SR", "A1a" })
        {
            string label = id;
            t.Nodes[id].AddEventListener("e", ev => log.Add("c:" + label + ":" + ev.EventPhase + ":" + t.L(ev.Target)), ListenerOptions.ForCapture(true));
            t.Nodes[id].AddEventListener("e", ev => log.Add("b:" + label + ":" + ev.EventPhase + ":" + t.L(ev.Target)));
        }

        t.Nodes["A1a"].DispatchEvent(new DomEvent("e", bubbles: true, composed: true));
        Assert.Equal(
            [
                "c:A:AtTarget:A", "c:A-SR:Capturing:A1", "c:A1:AtTarget:A1", "c:A1-SR:Capturing:A1a", "c:A1a:AtTarget:A1a",
                "b:A1a:AtTarget:A1a", "b:A1-SR:Bubbling:A1a", "b:A1:AtTarget:A1", "b:A-SR:Bubbling:A1", "b:A:AtTarget:A",
            ],
            log);
    }

    [Theory, MemberData(nameof(Modes))]
    public void After_dispatch_targets_are_reset(string mode)
    {
        var t = new Tree(mode);
        var e = new DomEvent("e", bubbles: true, composed: true);
        t.Nodes["A1a"].DispatchEvent(e);
        Assert.Empty(e.ComposedPath());
        Assert.Equal("A", t.L(e.Target)); // the last listener saw the host; nothing in a shadow tree is left on the event
        var inShadow = new DomEvent("e");
        t.Nodes["A1a"].DispatchEvent(inShadow);
        Assert.True(inShadow.Target.IsNull);
        Assert.True(e.CurrentTarget.IsNull);
        Assert.Equal(EventPhase.None, e.EventPhase);
        var e2 = new DomEvent("e", bubbles: true, composed: true);
        t.Nodes["A"].DispatchEvent(e2);
        Assert.Equal("A", t.L(e2.Target));
        var e3 = new FocusEvent("demo") { RelatedTarget = t.Nodes["A"] };
        t.Nodes["A1-SR"].DispatchEvent(e3);
        Assert.True(e3.Target.IsNull);
        Assert.True(e3.RelatedTarget.IsNull);
        var host = new HostEventTarget();
        var e4 = new FocusEvent("demo") { RelatedTarget = t.Nodes["A1-SR"] };
        host.DispatchEvent(e4);
        Assert.Equal(host, e4.Target.Host);
        Assert.Equal("A", t.L(e4.RelatedTarget));
    }

    [Theory, MemberData(nameof(Modes))]
    public void Related_target_that_retargets_to_the_target_skips_the_dispatch(string mode)
    {
        var t = new Tree(mode);
        int n = 0;
        t.Nodes["A"].AddEventListener("e", _ => n++);
        var skip = new MouseEvent("e", bubbles: true, composed: true) { RelatedTarget = t.Nodes["A1a"] };
        t.Nodes["A"].DispatchEvent(skip);
        Assert.Equal(0, n);
        var go = new MouseEvent("e", bubbles: true, composed: true) { RelatedTarget = t.Nodes["B"] };
        t.Nodes["A"].DispatchEvent(go);
        Assert.Equal(1, n);
    }

    [Theory, MemberData(nameof(Modes))]
    public void Composed_path_survives_mutation(string mode)
    {
        var t = new Tree(mode);
        var inside = new List<string>();
        t.Nodes["A1a"].AddEventListener("e", ev =>
        {
            t.Nodes["A1a"].Remove();
            inside.AddRange(ev.ComposedPath().Where(x => x.IsNode && t.Labels.ContainsKey(x.Node.Key)).Select(t.L));
        });
        t.Nodes["A1a"].DispatchEvent(new DomEvent("e", composed: true, bubbles: true));
        Assert.Equal(["A1a", "A1-SR", "A1", "A-SR", "A"], inside);
    }

    [Fact]
    public void Touch_targets_are_retargeted_per_listener()
    {
        var t = new Tree("closed");
        var inner = new TouchPoint { Target = t.Nodes["A1a"] };
        var te = new TouchEvent("touchstart", bubbles: true, composed: true) { Touches = [inner] };
        var seen = new List<string>();
        foreach (string id in new[] { "A1a", "A1", "A" })
        {
            string label = id;
            t.Nodes[id].AddEventListener("touchstart", _ => seen.Add(label + "=" + t.L(inner.Target)));
        }

        t.Nodes["A1a"].DispatchEvent(te);
        Assert.Equal(["A1a=A1a", "A1=A1", "A=A"], seen);
        Assert.Equal("A", t.L(inner.Target));
    }

    [Fact]
    public void A_reused_event_dispatches_the_same_each_time()
    {
        var t = new Tree("open");
        int n = 0;
        t.Nodes["A"].AddEventListener("m", _ => n++);
        var e = new MouseEvent("m", bubbles: true, composed: true);
        for (int i = 0; i < 5; i++)
        {
            e.Reset("m", bubbles: true, composed: true);
            t.Nodes["A1a"].DispatchEvent(e);
        }

        Assert.Equal(5, n);
    }

    [Theory]
    [InlineData("open", true, "host")]
    [InlineData("closed", true, "host")]
    [InlineData("open", false, "null")]
    [InlineData("closed", false, "null")]
    public void Post_dispatch_properties(string mode, bool composed, string expectedTarget)
    {
        MutableDocument d = EV.Doc("<div id=host><template shadowrootmode=" + mode + "><div id=target></div></template></div>");
        var e = new DomEvent("my-event", bubbles: true, composed: composed);
        EV.In(d, "target").AddEventListener("my-event", _ => { });
        EV.In(d, "target").DispatchEvent(e);
        Assert.Equal(expectedTarget, expectedTarget == "null" ? (e.Target.IsNull ? "null" : "set") : EV.Name(e.Target));
        Assert.Equal(EventPhase.None, e.EventPhase);
        Assert.True(e.CurrentTarget.IsNull);
        Assert.Empty(e.ComposedPath());
    }

    [Fact] // event-dispatch-order.tentative: at a shadow host, capture listeners run in the capture pass and the others in the bubble pass
    public void Host_capture_listeners_run_in_the_capturing_pass()
    {
        MutableDocument d = EV.Doc("<div id=host><template shadowrootmode=open><div id=target></div></template></div>");
        MutableNode host = EV.In(d, "host"), target = EV.In(d, "target"), root = EV.RootOf(d, "host");
        var log = new List<string>();
        foreach (MutableNode n in new[] { host, root, target })
        {
            n.AddEventListener("my-event", e => log.Add(EV.Name(e.CurrentTarget) + "/" + EV.Name(e.Target) + "/cap"), ListenerOptions.ForCapture(true));
            n.AddEventListener("my-event", e => log.Add(EV.Name(e.CurrentTarget) + "/" + EV.Name(e.Target) + "/bub"));
        }

        target.DispatchEvent(new DomEvent("my-event", bubbles: true, composed: true));
        EV.Is(log, "host/host/cap", "#shadow-root/target/cap", "target/target/cap", "target/target/bub", "#shadow-root/target/bub", "host/host/bub");
    }

    [Theory] // the path and related-target expectations of these pages, parsed from the vendored files and run in both modes
    [InlineData("event-with-related-target.html")]
    [InlineData("event-composed-path-with-related-target.html")]
    [InlineData("event-composed-path.html")]
    [InlineData("event-composed.html")]
    public void Event_path_expectations_of_the_pages(string file)
    {
        string text = System.IO.File.ReadAllText(System.IO.Path.Combine(TestPaths.TestData, "wpt", "shadow", "shadow-dom", file));
        int checkedCount = 0;
        foreach (string mode in new[] { "open", "closed" })
        {
            foreach (string chunk in System.Text.RegularExpressions.Regex.Split(text, @"createFixedTestTree\(mode\)").Skip(1))
            {
                var call = System.Text.RegularExpressions.Regex.Match(chunk, @"dispatchEventWithEventLog\(nodes,\s*nodes(?:\.(\w+)|\['([\w-]+)'\]),\s*new (\w+)\('(\w+)',\s*\{([^}]*)\}\)\)");
                if (!call.Success)
                {
                    continue;
                }

                string target = call.Groups[1].Success ? call.Groups[1].Value : call.Groups[2].Value;
                string init = call.Groups[5].Value;
                bool composed = System.Text.RegularExpressions.Regex.IsMatch(init, @"composed:\s*true");
                bool bubbles = System.Text.RegularExpressions.Regex.IsMatch(init, @"bubbles:\s*true");
                System.Text.RegularExpressions.Match rel = System.Text.RegularExpressions.Regex.Match(init, @"relatedTarget:\s*nodes(?:\.(\w+)|\['([\w-]+)'\])");
                var t = new Tree(mode);
                foreach (System.Text.RegularExpressions.Match rm in System.Text.RegularExpressions.Regex.Matches(chunk.Substring(0, call.Index), @"nodes\['([\w-]+)'\]\.removeChild\(nodes\.(\w+)\)"))
                {
                    t.Nodes[rm.Groups[2].Value].Remove();
                }

                DomEvent e = call.Groups[3].Value == "Event" ? new DomEvent(call.Groups[4].Value, bubbles, false, composed) : new MouseEvent(call.Groups[4].Value, bubbles, false, composed);
                if (rel.Success)
                {
                    e.RelatedTarget = t.Nodes[rel.Groups[1].Success ? rel.Groups[1].Value : rel.Groups[2].Value];
                }

                var r = t.Run(target, e);
                // Only this call's assertions: up to the next dispatch call.
                foreach (System.Text.RegularExpressions.Match a in System.Text.RegularExpressions.Regex.Matches(chunk, @"assert_array_equals\(log\.(eventPath|relatedTargets),\s*\[([^\]]*)\]"))
                {
                    List<string> expected = System.Text.RegularExpressions.Regex.Matches(a.Groups[2].Value, @"'([\w-]+)'").Select(m => m.Groups[1].Value).ToList();
                    List<string> got = a.Groups[1].Value == "eventPath" ? r.Path : r.Related;
                    Assert.True(expected.SequenceEqual(got), $"{file} {mode} at {target} rel {rel.Value} {a.Groups[1].Value}: expected {string.Join(',', expected)} got {string.Join(',', got)}");
                    checkedCount++;
                }
            }
        }

        Assert.True(checkedCount >= 8, file + ": " + checkedCount);
    }
}
