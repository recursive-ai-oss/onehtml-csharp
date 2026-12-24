using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>
/// DOM 2.2 to 2.9 behaviour, translated from web-platform-tests dom/events. Each test names the WPT file it follows. Assertions that
/// test JavaScript itself (handleEvent lookup on objects, realms, getters on prototypes) have no counterpart here; the script
/// runtime wraps those over this dispatcher.
/// </summary>
public class EventDispatchTests
{
    private static MutableDocument D() => EV.Doc("<div id=a><div id=b><div id=c><span id=d>x</span></div></div></div>");

    [Fact] // Event-constructors, Event-type, Event-type-empty, Event-constants
    public void Constructors_set_the_initial_state()
    {
        var e = new DomEvent("x", bubbles: true, cancelable: true, composed: true);
        Assert.Equal("x", e.Type);
        Assert.True(e.Bubbles && e.Cancelable && e.Composed);
        Assert.False(e.IsTrusted);
        Assert.True(e.Target.IsNull && e.CurrentTarget.IsNull);
        Assert.Equal(EventPhase.None, e.EventPhase);
        Assert.False(e.DefaultPrevented);
        Assert.Equal("", new DomEvent("").Type);
        Assert.Equal(0, (int)EventPhase.None);
        Assert.Equal(1, (int)EventPhase.Capturing);
        Assert.Equal(2, (int)EventPhase.AtTarget);
        Assert.Equal(3, (int)EventPhase.Bubbling);
    }

    [Fact] // Event-dispatch-bubbles-true, Event-dispatch-bubbles-false, Event-dispatch-order
    public void Capture_then_target_then_bubble_in_path_order()
    {
        MutableDocument d = D();
        var log = new List<string>();
        foreach (string id in new[] { "a", "b", "c", "d" })
        {
            MutableNode n = EV.In(d, id);
            n.AddEventListener("t", EV.Log(log, "cap"), ListenerOptions.ForCapture(true));
            n.AddEventListener("t", EV.Log(log, "bub"));
        }

        EV.In(d, "d").DispatchEvent(new DomEvent("t", bubbles: true));
        EV.Is(log, "cap@a:Capturing", "cap@b:Capturing", "cap@c:Capturing", "cap@d:AtTarget",
            "bub@d:AtTarget", "bub@c:Bubbling", "bub@b:Bubbling", "bub@a:Bubbling");
        log.Clear();
        EV.In(d, "d").DispatchEvent(new DomEvent("t", bubbles: false));
        EV.Is(log, "cap@a:Capturing", "cap@b:Capturing", "cap@c:Capturing", "cap@d:AtTarget", "bub@d:AtTarget");
    }

    [Fact] // Event-dispatch-order-at-target
    public void At_target_runs_capture_listeners_first()
    {
        MutableDocument d = D();
        var log = new List<string>();
        MutableNode t = EV.In(d, "d");
        t.AddEventListener("t", EV.Log(log, "bub"));
        t.AddEventListener("t", EV.Log(log, "cap"), ListenerOptions.ForCapture(true));
        t.DispatchEvent(new DomEvent("t", bubbles: true));
        EV.Is(log, "cap@d:AtTarget", "bub@d:AtTarget");
    }

    [Fact] // Event-dispatch-omitted-capture, EventListenerOptions-capture
    public void Capture_flag_decides_listener_identity()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        int n = 0;
        EventCallback cb = _ => n++;
        Assert.True(t.AddEventListener("t", cb, ListenerOptions.ForCapture(true)).IsValid);
        Assert.True(t.AddEventListener("t", cb).IsValid);
        Assert.False(t.AddEventListener("t", cb).IsValid);
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(2, n);
        Assert.True(t.RemoveEventListener("t", cb, capture: true));
        Assert.False(t.RemoveEventListener("t", cb, capture: true));
        n = 0;
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(1, n);
    }

    [Fact] // Event-dispatch-handlers-changed, EventTarget-removeEventListener
    public void Listeners_added_during_dispatch_do_not_run_and_removed_ones_are_skipped()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        var log = new List<string>();
        EventCallback late = _ => log.Add("late");
        EventCallback victim = _ => log.Add("victim");
        t.AddEventListener("t", _ =>
        {
            log.Add("first");
            t.AddEventListener("t", late);
            t.RemoveEventListener("t", victim);
        });
        t.AddEventListener("t", victim);
        t.AddEventListener("t", _ => log.Add("last"));
        t.DispatchEvent(new DomEvent("t"));
        EV.Is(log, "first", "last");
        log.Clear();
        t.DispatchEvent(new DomEvent("t"));
        EV.Is(log, "first", "last", "late");
    }

    [Fact] // Event-dispatch-multiple-stopPropagation, Event-stopPropagation-cancel-bubbling, Event-propagation, Event-cancelBubble
    public void Stop_propagation_and_cancel_bubble()
    {
        MutableDocument d = D();
        var log = new List<string>();
        EV.In(d, "a").AddEventListener("t", EV.Log(log, "a"));
        EV.In(d, "b").AddEventListener("t", e => { log.Add("b"); e.StopPropagation(); });
        EV.In(d, "b").AddEventListener("t", EV.Log(log, "b2"));
        EV.In(d, "c").AddEventListener("t", e => { log.Add("c"); e.CancelBubble = true; });
        EV.In(d, "c").AddEventListener("t", e => Assert.True(e.CancelBubble));
        EV.In(d, "d").DispatchEvent(new DomEvent("t", bubbles: true));
        EV.Is(log, "c");
        var e2 = new DomEvent("t");
        e2.CancelBubble = false;
        Assert.False(e2.CancelBubble);
        e2.CancelBubble = true;
        e2.CancelBubble = false;
        Assert.True(e2.CancelBubble);
    }

    [Fact] // Event-stopImmediatePropagation, Event-dispatch-propagation-stopped
    public void Stop_immediate_propagation_skips_the_rest_of_the_target()
    {
        MutableDocument d = D();
        var log = new List<string>();
        MutableNode t = EV.In(d, "d");
        t.AddEventListener("t", e => { log.Add("1"); e.StopImmediatePropagation(); });
        t.AddEventListener("t", _ => log.Add("2"));
        EV.In(d, "c").AddEventListener("t", _ => log.Add("c"));
        t.DispatchEvent(new DomEvent("t", bubbles: true));
        EV.Is(log, "1");
        log.Clear();
        var e = new DomEvent("t", bubbles: true);
        e.StopPropagation();
        t.DispatchEvent(e);
        Assert.Empty(log);
        Assert.False(e.CancelBubble);
    }

    [Fact] // Event-defaultPrevented, Event-defaultPrevented-after-dispatch, Event-returnValue
    public void Cancelation_rules()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        var e = new DomEvent("t", cancelable: false);
        t.AddEventListener("t", x => x.PreventDefault());
        Assert.True(t.DispatchEvent(e));
        Assert.False(e.DefaultPrevented);
        var c = new DomEvent("t", cancelable: true);
        Assert.False(t.DispatchEvent(c));
        Assert.True(c.DefaultPrevented);
        Assert.False(c.ReturnValue);
        var r = new DomEvent("t", cancelable: true);
        r.ReturnValue = true;
        Assert.False(r.DefaultPrevented);
        r.ReturnValue = false;
        Assert.True(r.DefaultPrevented);
    }

    [Fact] // AddEventListenerOptions-passive, passive-by-default, non-cancelable-when-passive
    public void Passive_listeners_cannot_cancel_and_defaults_apply()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        t.AddEventListener("t", x => { x.PreventDefault(); Assert.False(x.DefaultPrevented); Assert.True(x.InPassiveListener); }, new ListenerOptions { Passive = true });
        var e = new DomEvent("t", cancelable: true);
        Assert.True(t.DispatchEvent(e));
        Assert.False(e.DefaultPrevented);
        Assert.False(e.NonPassiveListenerInvoked);

        MutableNode body = d.DocumentElement.LastChild;
        body.AddEventListener("wheel", x => x.PreventDefault());
        t.AddEventListener("wheel", x => x.PreventDefault());
        var w = new DomEvent("wheel", bubbles: true, cancelable: true);
        Assert.False(t.DispatchEvent(w));
        var w2 = new DomEvent("wheel", bubbles: true, cancelable: true);
        EV.In(d, "a").DispatchEvent(w2);
        Assert.False(w2.DefaultPrevented);
        d.Root.AddEventListener("touchmove", x => x.PreventDefault(), new ListenerOptions { Passive = false });
        var tm = new DomEvent("touchmove", bubbles: true, cancelable: true);
        t.DispatchEvent(tm);
        Assert.True(tm.DefaultPrevented);
        Assert.True(EventDispatcher.HasNonPassiveListeners(t, new DomEvent("touchmove", bubbles: true)));
        Assert.False(EventDispatcher.HasNonPassiveListeners(t, new DomEvent("touchstart", bubbles: true)));
    }

    [Fact] // AddEventListenerOptions-once
    public void Once_removes_before_the_call()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        int n = 0;
        t.AddEventListener("t", _ => { n++; t.DispatchEvent(new DomEvent("t")); }, new ListenerOptions { Once = true });
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(1, n);
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(1, n);
    }

    [Fact] // AddEventListenerOptions-signal
    public void Abort_signal_removes_and_blocks_adding()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        var cts = new CancellationTokenSource();
        int n = 0;
        t.AddEventListener("t", _ => n++, new ListenerOptions { Signal = cts.Token });
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(1, n);
        cts.Cancel();
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(1, n);
        Assert.False(t.AddEventListener("t", _ => n++, new ListenerOptions { Signal = cts.Token }).IsValid);
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(1, n);
        ListenerToken tok = t.AddEventListener("t", _ => n += 10);
        tok.Remove();
        Assert.False(tok.IsActive);
        t.DispatchEvent(new DomEvent("t"));
        Assert.Equal(1, n);
    }

    [Fact] // Event-dispatch-redispatch, Event-dispatch-reenter, Event-init-while-dispatching, Event-initEvent
    public void Redispatch_while_dispatching_throws_and_init_is_ignored()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        DomException? seen = null;
        t.AddEventListener("t", e =>
        {
            seen = Assert.Throws<DomException>(() => t.DispatchEvent(e));
            e.InitEvent("other", true, true);
            Assert.Equal("t", e.Type);
        });
        var ev = new DomEvent("t");
        t.DispatchEvent(ev);
        Assert.Equal(DomExceptionKind.InvalidStateError, seen!.Kind);
        Assert.Throws<DomException>(() => t.DispatchEvent(new DomEvent()));
        ev.InitEvent("u", true, true);
        Assert.Equal("u", ev.Type);
        Assert.True(ev.Bubbles && ev.Cancelable);
        t.DispatchEvent(ev);
        ev.PreventDefault();
        ev.InitEvent("v");
        Assert.False(ev.DefaultPrevented);
    }

    [Fact] // Event-dispatch-throwing, Event-dispatch-throwing-multiple-globals
    public void A_throwing_listener_is_reported_and_dispatch_continues()
    {
        MutableDocument d = D();
        var reports = new List<string>();
        d.EventHooks = new Reporter(reports);
        MutableNode t = EV.In(d, "d");
        var log = new List<string>();
        t.AddEventListener("t", _ => throw new InvalidOperationException("boom"));
        t.AddEventListener("t", _ => log.Add("after"));
        EV.In(d, "c").AddEventListener("t", _ => log.Add("c"));
        Assert.True(t.DispatchEvent(new DomEvent("t", bubbles: true)));
        EV.Is(log, "after", "c");
        EV.Is(reports, "boom@d");
    }

    private sealed class Reporter(List<string> reports) : EventHostHooks
    {
        public override void ReportException(Exception exception, DomEvent e, EventTargetRef currentTarget) => reports.Add(exception.Message + "@" + EV.Name(currentTarget));
    }

    [Fact] // Event-dispatch-target-moved, Event-dispatch-target-removed: the path is fixed up front
    public void The_path_is_computed_before_listeners_run()
    {
        MutableDocument d = D();
        var log = new List<string>();
        MutableNode a = EV.In(d, "a"), b = EV.In(d, "b"), c = EV.In(d, "c"), t = EV.In(d, "d");
        a.AddEventListener("t", EV.Log(log, "a"));
        b.AddEventListener("t", EV.Log(log, "b"));
        c.AddEventListener("t", _ => { log.Add("c"); d.Root.AppendChild(t); c.Remove(); });
        t.DispatchEvent(new DomEvent("t", bubbles: true));
        EV.Is(log, "c", "b@b:Bubbling", "a@a:Bubbling");
    }

    [Fact] // Event-dispatch-detached-click: a detached tree has no window or document above it
    public void Detached_trees_end_at_their_root()
    {
        MutableDocument d = D();
        MutableNode p = d.CreateElement("div");
        MutableNode c = d.CreateElement("span");
        p.AppendChild(c);
        var log = new List<string>();
        p.AddEventListener("t", EV.Log(log, "p"));
        d.Root.AddEventListener("t", EV.Log(log, "doc"));
        c.DispatchEvent(new DomEvent("t", bubbles: true));
        EV.Is(log, "p@div:Bubbling");
    }

    [Fact] // Event-isTrusted, Event-timestamp: the host supplies both
    public void Trusted_and_timestamp_are_caller_supplied()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        bool? trusted = null;
        double ts = -1;
        t.AddEventListener("t", e => { trusted = e.IsTrusted; ts = e.TimeStamp; });
        t.DispatchEvent(new DomEvent("t") { IsTrusted = true, TimeStamp = 12.5 });
        Assert.True(trusted);
        Assert.Equal(12.5, ts);
        var e2 = new DomEvent("t") { IsTrusted = true, TimeStamp = 3 };
        e2.Reset("t");
        Assert.False(e2.IsTrusted);
        Assert.Equal(0, e2.TimeStamp);
    }

    [Fact] // DOM 2.9 inner invoke: trusted animation events reach webkit-prefixed listeners
    public void Trusted_animation_events_reach_prefixed_listeners()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        int n = 0;
        t.AddEventListener("webkitAnimationEnd", e => { n++; Assert.Equal("webkitAnimationEnd", e.Type); });
        t.DispatchEvent(new DomEvent("animationend") { IsTrusted = false });
        Assert.Equal(0, n);
        var ev = new DomEvent("animationend") { IsTrusted = true };
        t.DispatchEvent(ev);
        Assert.Equal(1, n);
        Assert.Equal("animationend", ev.Type);
    }

    [Theory] // Not in DOM 2.9; browsers try a wheel event again as mousewheel, trusted or not
    [InlineData(true)]
    [InlineData(false)]
    public void Wheel_events_reach_mousewheel_listeners(bool trusted)
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        var log = new List<string>();
        t.AddEventListener("mousewheel", e => { log.Add(e.Type); e.PreventDefault(); });
        var wheel = new DomEvent("wheel", bubbles: true, cancelable: true) { IsTrusted = trusted };
        Assert.True(EventDispatcher.HasListeners(t, "wheel"));
        Assert.True(EventDispatcher.HasNonPassiveListeners(t, wheel));

        t.DispatchEvent(wheel);
        Assert.Equal(["mousewheel"], log);
        Assert.Equal("wheel", wheel.Type);
        Assert.True(wheel.DefaultPrevented);

        // With both kinds on the target only the wheel listener runs, and the mousewheel one cannot cancel.
        log.Clear();
        t.AddEventListener("wheel", e => log.Add(e.Type), new ListenerOptions { Passive = true });
        var both = new DomEvent("wheel", bubbles: true, cancelable: true) { IsTrusted = trusted };
        Assert.False(EventDispatcher.HasNonPassiveListeners(t, both));
        t.DispatchEvent(both);
        Assert.Equal(["wheel"], log);
        Assert.False(both.DefaultPrevented);
    }

    [Fact] // DOM 2.7 default passive value: mousewheel on a global object, the document, its element and body
    public void Mousewheel_listeners_are_passive_by_default_where_wheel_ones_are()
    {
        MutableDocument d = D();
        d.DocumentElement.LastChild.AddEventListener("mousewheel", e => e.PreventDefault());
        var wheel = new DomEvent("wheel", bubbles: true, cancelable: true);
        EV.In(d, "d").DispatchEvent(wheel);
        Assert.False(wheel.DefaultPrevented);
    }

    [Fact] // HTML 8.1.8.1 event handler order and deactivation
    public void Event_handlers_keep_their_position()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "d");
        var log = new List<string>();
        t.AddEventListener("click", _ => log.Add("ONE"));
        t.SetEventHandler("click", _ => log.Add("NOT CALLED"));
        t.AddEventListener("click", _ => log.Add("THREE"));
        t.SetEventHandler("click", _ => log.Add("TWO"));
        t.AddEventListener("click", _ => log.Add("FOUR"));
        t.DispatchEvent(new DomEvent("click"));
        EV.Is(log, "ONE", "TWO", "THREE", "FOUR");
        log.Clear();
        t.SetEventHandler("click", null);
        t.AddEventListener("click", _ => log.Add("FIVE"));
        t.SetEventHandler("click", _ => log.Add("SIX"));
        t.DispatchEvent(new DomEvent("click"));
        EV.Is(log, "ONE", "THREE", "FOUR", "FIVE", "SIX");
        Assert.NotNull(t.GetEventHandler("click"));
    }

    [Fact] // event-handler-attribute-replace-preserves-passive, remove-all-listeners
    public void Handler_replacement_and_removing_everything()
    {
        MutableDocument d = D();
        d.Root.SetEventHandler("wheel", x => x.PreventDefault());
        d.Root.SetEventHandler("wheel", x => x.PreventDefault());
        var e = new DomEvent("wheel", bubbles: true, cancelable: true);
        EV.In(d, "d").DispatchEvent(e);
        Assert.False(e.DefaultPrevented);
        MutableNode t = EV.In(d, "d");
        t.AddEventListener("t", _ => Assert.Fail("removed"));
        t.SetEventHandler("t", _ => Assert.Fail("removed"));
        t.RemoveAllEventListeners();
        Assert.False(t.HasEventListeners("t"));
        t.DispatchEvent(new DomEvent("t"));
    }

    [Fact] // EventTarget-constructible, EventTarget-dispatchEvent*: host targets with parents
    public void Host_targets_dispatch_and_have_parents()
    {
        var root = new HostEventTarget();
        var child = new ChildTarget(root);
        var log = new List<string>();
        root.AddEventListener("t", e => log.Add("root:" + e.EventPhase + ":" + (e.Target.Host == child)), ListenerOptions.ForCapture(true));
        root.AddEventListener("t", e => log.Add("rootb:" + e.EventPhase));
        child.AddEventListener("t", e => log.Add("child:" + e.EventPhase));
        Assert.True(child.DispatchEvent(new DomEvent("t", bubbles: true)));
        EV.Is(log, "root:Capturing:True", "child:AtTarget", "rootb:Bubbling");
        log.Clear();
        root.DispatchEvent(new DomEvent("t"));
        EV.Is(log, "root:AtTarget:False", "rootb:AtTarget");
        Assert.True(EventDispatcher.HasListeners(child, "t"));
        Assert.False(EventDispatcher.HasListeners(child, "zz"));
    }

    private sealed class ChildTarget(HostEventTarget parent) : HostEventTarget
    {
        public override EventTargetRef GetTheParent(DomEvent e) => parent;
    }

    [Fact] // the window is the document's parent except for load
    public void Window_sits_above_the_document_except_for_load()
    {
        MutableDocument d = D();
        var win = new HostEventTarget();
        d.EventWindow = win;
        var log = new List<string>();
        win.AddEventListener("t", EV.Log(log, "w"), ListenerOptions.ForCapture(true));
        win.AddEventListener("load", EV.Log(log, "wl"), ListenerOptions.ForCapture(true));
        d.Root.AddEventListener("t", EV.Log(log, "doc"));
        EV.In(d, "d").DispatchEvent(new DomEvent("t", bubbles: true));
        EV.Is(log, "w@window:Capturing", "doc@#document:Bubbling");
        log.Clear();
        EV.In(d, "d").DispatchEvent(new DomEvent("load", bubbles: true));
        Assert.Empty(log);
        Assert.True(EventDispatcher.HasListeners(EV.In(d, "d"), "t"));
    }

    [Fact]
    public void Typed_payloads_survive_dispatch_and_reset()
    {
        var m = new MouseEvent("mousemove", true, true, true) { ClientX = 3, Buttons = 1, Modifiers = EventModifiers.Shift };
        MutableDocument d = D();
        double x = 0;
        EV.In(d, "d").AddEventListener("mousemove", e => x = ((MouseEvent)e).ClientX);
        EV.In(d, "d").DispatchEvent(m);
        Assert.Equal(3, x);
        m.Reset("mousemove", true, true, true);
        Assert.Equal(0, m.ClientX);
        Assert.Equal(EventModifiers.None, m.Modifiers);
        Assert.Equal("touch", new PointerEvent("pointerdown") { PointerType = "touch" }.PointerType);
        Assert.Equal("a", new KeyboardEvent("keydown") { Key = "a" }.Key);
        Assert.Equal(1, new WheelEvent("wheel") { DeltaY = 1 }.DeltaY);
        Assert.Equal("a", new InputEvent("input") { Data = "a" }.Data);
        Assert.Equal("a", new CompositionEvent("compositionend") { Data = "a" }.Data);
        Assert.Equal(5, (int)new CustomEvent("c") { Detail = 5 }.Detail!);
    }

    [Fact] // Event-dispatch-listener-order.window.js
    public void Capturing_and_bubbling_order_through_a_closed_shadow_tree()
    {
        MutableDocument d = EV.Doc(string.Empty);
        MutableNode hostParent = d.CreateElement("section"), host = d.CreateElement("div");
        hostParent.AppendChild(host);
        MutableNode shadowRoot = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        MutableNode targetParent = d.CreateElement("p"), target = d.CreateElement("span");
        shadowRoot.AppendChild(targetParent);
        targetParent.AppendChild(target);
        MutableNode[] path = [hostParent, host, shadowRoot, targetParent, target];
        var expected = new List<string>();
        var result = new List<string>();
        for (int i = 0; i < path.Length; i++)
        {
            string name = path[i].Kind == NodeKind.ShadowRoot ? "#document-fragment" : path[i].LocalName.ToUpperInvariant();
            expected.Insert(i, "capturing " + name);
            expected.Insert(i + 1, "bubbling " + name);
            path[i].AddEventListener("test", _ => result.Add("bubbling " + name));
            path[i].AddEventListener("test", _ => result.Add("capturing " + name), ListenerOptions.ForCapture(true));
        }

        target.DispatchEvent(new CustomEvent("test", bubbles: true, composed: true) { Detail = new object() });
        Assert.Equal(expected, result);
    }

    [Fact] // EventTarget-add-remove-listener.any.js, passive-by-default-non-node.html
    public void Host_targets_removal_without_capture_and_no_passive_default()
    {
        var et = new HostEventTarget();
        EventCallback listener = e => e.PreventDefault();
        et.AddEventListener("x", listener, ListenerOptions.ForCapture(false));
        var ev = new DomEvent("x", cancelable: true);
        Assert.False(et.DispatchEvent(ev));
        et.RemoveEventListener("x", listener);
        Assert.True(et.DispatchEvent(new DomEvent("x", cancelable: true)));
        et.AddEventListener("wheel", listener);
        var w = new DomEvent("wheel", cancelable: true);
        Assert.False(et.DispatchEvent(w));
        Assert.True(w.DefaultPrevented);
    }

    [Fact] // event-handler-attribute-replace-preserves-passive.html for the document element
    public void Document_element_handlers_for_wheel_are_passive()
    {
        MutableDocument d = D();
        for (int i = 0; i < 2; i++)
        {
            d.DocumentElement.SetEventHandler("wheel", x => x.PreventDefault());
            var e = new DomEvent("wheel", cancelable: true);
            d.DocumentElement.DispatchEvent(e);
            Assert.False(e.DefaultPrevented);
        }
    }
}
