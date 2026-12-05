using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Event tests from the remaining pages of the Shadow DOM suite's events list, built with the imperative shadow API.</summary>
public class ShadowEventPageTests
{
    private static List<(MutableNode Listener, MutableNode Target)> LogPath(MutableNode target, DomEvent e)
    {
        var log = new List<(MutableNode, MutableNode)>();
        for (MutableNode n = target; !n.IsNull; n = !n.Parent.IsNull ? n.Parent : n.IsShadowRoot ? n.Host : default)
        {
            MutableNode node = n;
            node.AddEventListener(e.Type, ev => log.Add((node, ev.Target.Node)));
        }

        target.DispatchEvent(e);
        return log;
    }

    private static (MutableNode Target, MutableNode Parent, MutableNode Root, MutableNode Host) Simple(MutableDocument d, ShadowRootMode mode)
    {
        MutableNode host = d.CreateElement("div");
        MutableNode root = host.AttachShadow(new ShadowRootInit(mode));
        MutableNode parent = d.CreateElement("span");
        root.AppendChild(parent);
        MutableNode target = d.CreateElement("b");
        parent.AppendChild(target);
        return (target, parent, root, host);
    }

    [Theory, InlineData(ShadowRootMode.Open), InlineData(ShadowRootMode.Closed)] // event-inside-shadow-tree.html
    public void Event_inside_a_grandchild_of_a_shadow_tree(ShadowRootMode mode)
    {
        MutableDocument d = EV.Doc(string.Empty);
        var s = Simple(d, mode);
        var log = LogPath(s.Target, new DomEvent("foo", bubbles: true, composed: true));
        Assert.Equal([(s.Target, s.Target), (s.Parent, s.Target), (s.Root, s.Target), (s.Host, s.Host)], log);

        d = EV.Doc(string.Empty);
        s = Simple(d, mode);
        MutableNode body = d.DocumentElement.LastChild;
        body.AppendChild(s.Host);
        log = LogPath(s.Target, new DomEvent("foo", bubbles: true, composed: true));
        Assert.Equal(
            [(s.Target, s.Target), (s.Parent, s.Target), (s.Root, s.Target), (s.Host, s.Host), (body, s.Host), (d.DocumentElement, s.Host), (d.Root, s.Host)],
            log);
    }

    [Theory, InlineData(ShadowRootMode.Open, ShadowRootMode.Open), InlineData(ShadowRootMode.Open, ShadowRootMode.Closed),
        InlineData(ShadowRootMode.Closed, ShadowRootMode.Open), InlineData(ShadowRootMode.Closed, ShadowRootMode.Closed)]
    public void Event_inside_nested_shadow_trees(ShadowRootMode inner, ShadowRootMode outer)
    {
        MutableDocument d = EV.Doc(string.Empty);
        MutableNode outerHost = d.CreateElement("div");
        MutableNode outerRoot = outerHost.AttachShadow(new ShadowRootInit(outer));
        MutableNode outerChild = d.CreateElement("p");
        outerRoot.AppendChild(outerChild);
        MutableNode innerHost = d.CreateElement("span");
        outerChild.AppendChild(innerHost);
        MutableNode innerRoot = innerHost.AttachShadow(new ShadowRootInit(inner));
        MutableNode target = d.CreateElement("span");
        innerRoot.AppendChild(target);

        var log = LogPath(target, new DomEvent("bar", bubbles: true, composed: true));
        Assert.Equal(
            [(target, target), (innerRoot, target), (innerHost, innerHost), (outerChild, innerHost), (outerRoot, innerHost), (outerHost, outerHost)],
            log);

        MutableNode body = d.DocumentElement.LastChild;
        body.AppendChild(outerHost);
        log = LogPath(target, new DomEvent("baz", bubbles: true, composed: true));
        Assert.Equal(9, log.Count);
        Assert.Equal((body, outerHost), log[6]);
        Assert.Equal((d.Root, outerHost), log[8]);
    }

    [Theory, InlineData(ShadowRootMode.Open), InlineData(ShadowRootMode.Closed)] // event-post-dispatch-no-listeners.html
    public void Post_dispatch_with_no_listeners_anywhere(ShadowRootMode mode)
    {
        MutableDocument d = EV.Doc(string.Empty);
        var s = Simple(d, mode);
        d.DocumentElement.LastChild.AppendChild(s.Host);
        var composed = new DomEvent("unheard-event", bubbles: true, composed: true);
        s.Target.DispatchEvent(composed);
        Assert.Equal(s.Host, composed.Target.Node);
        Assert.Equal(EventPhase.None, composed.EventPhase);
        Assert.True(composed.CurrentTarget.IsNull);
        Assert.Empty(composed.ComposedPath());
        var inner = new DomEvent("unheard-event-2", bubbles: true, composed: false);
        s.Target.DispatchEvent(inner);
        Assert.True(inner.Target.IsNull);
        Assert.Empty(inner.ComposedPath());
    }

    [Fact] // event-post-dispatch-listenerless.html
    public void Post_dispatch_without_listeners_keeps_retargeted_values()
    {
        MutableDocument d = EV.Doc(string.Empty);
        MutableNode body = d.DocumentElement.LastChild;
        var first = Simple(d, ShadowRootMode.Open);
        var second = Simple(d, ShadowRootMode.Open);
        body.AppendChild(first.Host);
        body.AppendChild(second.Host);
        var nb = new DomEvent("test", bubbles: false, composed: true);
        first.Target.DispatchEvent(nb);
        Assert.Equal(first.Host, nb.Target.Node);
        Assert.True(nb.CurrentTarget.IsNull);
        Assert.Equal(EventPhase.None, nb.EventPhase);

        MutableNode outside = d.CreateElement("div");
        body.AppendChild(outside);
        var m = new MouseEvent("test", bubbles: true, composed: true) { RelatedTarget = outside };
        first.Target.DispatchEvent(m);
        Assert.Equal(first.Host, m.Target.Node);
        Assert.Equal(outside, m.RelatedTarget.Node);

        var e = new MouseEvent("test", bubbles: true, composed: true) { RelatedTarget = second.Target };
        first.Target.DispatchEvent(e);
        Assert.Equal(second.Host, e.RelatedTarget.Node);
        var reached = new List<MutableNode>();
        second.Target.AddEventListener("test", ev => reached.Add(ev.CurrentTarget.Node));
        second.Host.AddEventListener("test", ev => reached.Add(ev.CurrentTarget.Node));
        d.Root.AddEventListener("test", ev => reached.Add(ev.CurrentTarget.Node));
        second.Target.DispatchEvent(e);
        Assert.Equal([second.Target], reached);
        Assert.True(e.Target.IsNull);
        Assert.True(e.RelatedTarget.IsNull);
    }

    [Fact] // untriaged/events/event-dispatch/test-003.html: focusin paths, and the trimmed path when related retargets to the target
    public void Focusin_paths()
    {
        MutableDocument d = EV.Doc(string.Empty);
        MutableNode host = d.CreateElement("div");
        host.SetAttribute("id", "host");
        d.DocumentElement.LastChild.AppendChild(host);
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode in1 = d.CreateElement("input"), in2 = d.CreateElement("input");
        in1.SetAttribute("id", "input1");
        in2.SetAttribute("id", "input2");
        root.AppendChild(in1);
        root.AppendChild(in2);
        var paths = new List<int>();
        var out1 = new List<bool>();
        in1.AddEventListener("focusin", e => { paths.Add(e.ComposedPath().Length); out1.Add(e.Composed); });
        in1.AddEventListener("focusout", e => out1.Add(e.Composed));
        in2.AddEventListener("focusin", e => paths.Add(e.ComposedPath().Length));
        Assert.True(Focus.FocusElement(in1));
        Assert.Equal(6, paths[0]); // input, shadow root, host, body, html, document (no window set)
        Assert.True(Focus.FocusElement(in2));
        Assert.Equal(2, paths[1]); // input2, shadow root: related target input1 retargets to the target's tree
        Assert.Equal([true, true], out1);
    }

    [Fact] // dragenter-related-target.html, dragleave-related-target.html: the related target is the host, not a node in a closed tree
    public void Drag_related_target_is_retargeted()
    {
        MutableDocument d = EV.Doc("<div id=target1></div><div id=host><template shadowrootmode=closed><div id=secret draggable=true></div></template></div>");
        MutableNode secret = EV.In(d, "secret"), target1 = EV.In(d, "target1"), host = EV.In(d, "host");
        MutableNode? seen = null;
        target1.AddEventListener("dragenter", e => seen = e.RelatedTarget.Node);
        target1.DispatchEvent(new DragEvent("dragenter", bubbles: true, cancelable: true, composed: true) { RelatedTarget = secret });
        Assert.Equal(host, seen);
        seen = null;
        host.AddEventListener("dragleave", e => seen = e.RelatedTarget.Node);
        host.DispatchEvent(new DragEvent("dragleave", bubbles: true, cancelable: true, composed: true) { RelatedTarget = target1 });
        Assert.Equal(target1, seen);
    }

    // dom/events/relatedTarget.window.js. The target is a shadow root or a slot in a closed tree of a host; the related
    // target may be a host object (a request, the window) or the host element.
    [Fact]
    public void Related_target_rules_of_dispatch()
    {
        MutableDocument d = EV.Doc("<div id=host><p id=child></p><template shadowrootmode=closed><slot id=slot></slot></template></div>");
        MutableNode host = EV.In(d, "host"), slot = EV.In(d, "slot"), root = EV.RootOf(d, "host");
        var xhr = new HostEventTarget();

        // "Reset if target pointed to a shadow tree"
        foreach (MutableNode target in new[] { root, slot })
        {
            foreach (EventTargetRef rel in new EventTargetRef[] { xhr, host, new HostEventTarget() })
            {
                var e = new FocusEvent("demo") { RelatedTarget = rel };
                target.DispatchEvent(e);
                Assert.True(e.Target.IsNull);
                Assert.True(e.RelatedTarget.IsNull);
            }
        }

        // "Retarget a shadow-tree relatedTarget", for host objects as the target.
        foreach (MutableNode rel in new[] { root, slot })
        {
            var e = new FocusEvent("demo") { RelatedTarget = rel };
            xhr.DispatchEvent(e);
            Assert.Equal(xhr, e.Target.Host);
            Assert.Equal(host, e.RelatedTarget.Node);
        }

        // "Reset if target pointed to a shadow tree pre-dispatch": a listener moves the target out of the shadow tree. The path was fixed
        // before, so the target is still in the shadow tree for clearTargets.
        MutableNode shadowChild = d.CreateElement("div");
        root.AppendChild(shadowChild);
        shadowChild.AddEventListener("demo", _ => d.DocumentElement.LastChild.AppendChild(shadowChild));
        var moved = new FocusEvent("demo") { RelatedTarget = xhr };
        shadowChild.DispatchEvent(moved);
        Assert.Equal(d.DocumentElement.LastChild, shadowChild.Parent);
        Assert.True(moved.Target.IsNull);
        Assert.True(moved.RelatedTarget.IsNull);
        shadowChild.Remove();

        // "Reset targets before activation behavior": the activation runs after the dispatch flag and the path are cleared. The page also
        // expects the target and related target to be null there, which DOM 2.9 and its sibling test (a related shadow root retargets to the
        // host and is kept) do not give; the targets keep their last values here (docs/events.md).
        MutableNode input = d.CreateElement("input");
        input.SetAttribute("type", "checkbox");
        d.DocumentElement.LastChild.AppendChild(input);
        var click = new MouseEvent("click") { RelatedTarget = root };
        bool seen = false;
        input.AddEventListener("input", _ =>
        {
            Assert.Equal(input, click.Target.Node);
            Assert.Equal(host, click.RelatedTarget.Node);
            Assert.False(click.IsDispatching);
            Assert.Empty(click.ComposedPath());
            seen = true;
        });
        Assert.True(input.DispatchEvent(click));
        Assert.True(seen);
    }

    // The case the two halves of that WPT file disagree on: a node target whose related target (a shadow root of the same host)
    // retargets to the target itself. DOM 2.9 skips the dispatch. Chrome 157 (black box) also calls nothing, leaves the target null and
    // the related target untouched; this library clears a related target that is in a shadow tree. See docs/events.md.
    [Fact]
    public void Skipped_dispatch_calls_nothing()
    {
        MutableDocument d = EV.Doc("<div id=host><template shadowrootmode=closed><slot></slot></template></div>");
        MutableNode host = EV.In(d, "host"), root = EV.RootOf(d, "host");
        int called = 0;
        host.AddEventListener("heya", _ => called++);
        var e = new FocusEvent("heya", cancelable: true) { RelatedTarget = root };
        e.PreventDefault();
        Assert.False(host.DispatchEvent(e));
        Assert.Equal(0, called);
        Assert.True(e.Target.IsNull);
        e.InitEvent("x");
        Assert.Equal("x", e.Type);
    }

    [Fact] // event-composed.html: events are scoped unless composed; a UA click is composed
    public void Composed_defaults_for_the_event_classes()
    {
        MutableDocument d = EV.Doc("<div id=host><template shadowrootmode=open><div id=target></div></template></div>");
        MutableNode host = EV.In(d, "host"), target = EV.In(d, "target"), root = EV.RootOf(d, "host");
        List<string> Run(DomEvent e)
        {
            var seen = new List<string>();
            foreach (MutableNode n in new[] { target, root, host })
            {
                MutableNode node = n;
                node.AddEventListener(e.Type, _ => seen.Add(EV.Name(node)));
            }

            target.DispatchEvent(e);
            return seen;
        }

        Assert.Equal(["target", "#shadow-root"], Run(new DomEvent("a", bubbles: true)));
        Assert.Equal(["target", "#shadow-root", "host"], Run(new DomEvent("b", bubbles: true, composed: true)));
        Assert.Equal(["target", "#shadow-root"], Run(new MouseEvent("click", bubbles: true)));
        Assert.Equal(["target", "#shadow-root", "host"], Run(new MouseEvent("c", bubbles: true, composed: true)));
        Assert.Equal(["target", "#shadow-root"], Run(new FocusEvent("focus", bubbles: true)));
        Assert.Equal(["target", "#shadow-root", "host"], Run(new FocusEvent("d", bubbles: true, composed: true)));
        var uaClick = new List<string>();
        foreach (MutableNode n in new[] { target, root, host })
        {
            MutableNode node = n;
            node.AddEventListener("click", _ => uaClick.Add(EV.Name(node)));
        }

        target.Click();
        Assert.Equal(["target", "#shadow-root", "host"], uaClick.Skip(0).ToList());
    }
}
