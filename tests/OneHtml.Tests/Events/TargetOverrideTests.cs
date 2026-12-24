using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>
/// The legacy target override flag of DOM 2.9 "dispatch", which HTML sets for <c>load</c> and <c>pageshow</c> fired at a window.
/// The first tests follow web-platform-tests html/syntax/parsing/the-end.html, with the test firing the events as a host does.
/// </summary>
public class TargetOverrideTests
{
    private static (MutableDocument Doc, HostEventTarget Window) Page(string body = "<div id=a><span id=b>x</span></div>")
    {
        MutableDocument d = EV.Doc(body);
        var window = new HostEventTarget();
        d.EventWindow = window;
        return (d, window);
    }

    private static bool Fire(HostEventTarget window, DomEvent e, MutableDocument d) => EventDispatcher.Dispatch(window, e, null, d.Root);

    [Fact] // the-end.html: "DOMContentLoaded", "load", "pageshow", "order"
    public void Window_load_and_pageshow_have_the_document_as_target()
    {
        (MutableDocument d, HostEventTarget window) = Page();
        var seen = new List<string>();
        void Record(DomEvent e)
        {
            Assert.True(e.Target == d.Root && e.SrcElement == d.Root && e.IsTrusted);
            seen.Add(e.Type + ":" + e.Bubbles + ":" + e.Cancelable);
        }

        d.Root.AddEventListener("DOMContentLoaded", Record);
        window.AddEventListener("load", Record);
        window.AddEventListener("pageshow", Record);
        d.Root.DispatchEvent(new DomEvent("DOMContentLoaded", bubbles: true) { IsTrusted = true });
        Fire(window, new DomEvent("load") { IsTrusted = true }, d);
        Fire(window, new DomEvent("pageshow", bubbles: true, cancelable: true) { IsTrusted = true }, d);
        EV.Is(seen, "DOMContentLoaded:True:False", "load:False:False", "pageshow:True:True");
    }

    [Fact]
    public void The_path_the_current_target_and_the_phase_stay_the_windows()
    {
        (MutableDocument d, HostEventTarget window) = Page();
        var e = new DomEvent("load");
        int calls = 0;
        EventCallback check = ev =>
        {
            calls++;
            Assert.True(ev.Target == d.Root);
            Assert.True(ev.CurrentTarget == window);
            Assert.Equal(EventPhase.AtTarget, ev.EventPhase);
            Assert.Equal(new EventTargetRef[] { window }, ev.ComposedPath());
        };
        window.AddEventListener("load", check, ListenerOptions.ForCapture(true));
        window.AddEventListener("load", check);
        d.Root.AddEventListener("load", _ => Assert.Fail("the document is not on the path"));
        Assert.True(Fire(window, e, d));
        Assert.Equal(2, calls);
        Assert.True(e.Target == d.Root && e.SrcElement == d.Root && e.CurrentTarget.IsNull);
        Assert.Equal(EventPhase.None, e.EventPhase);
        Assert.Empty(e.ComposedPath());
    }

    [Fact]
    public void The_override_does_not_stick_to_the_event()
    {
        (MutableDocument d, HostEventTarget window) = Page();
        var e = new DomEvent("x");
        var targets = new List<string>();
        bool nested = false;
        window.AddEventListener("x", ev =>
        {
            targets.Add(EV.Name(ev.Target));
            DomException ex = Assert.Throws<DomException>(() => Fire(window, ev, d));
            Assert.Equal("InvalidStateError", ex.Name);
            if (!nested)
            {
                // Another event dispatched at the same window from a listener has its own target.
                nested = true;
                window.DispatchEvent(new DomEvent("x"));
                Assert.True(ev.Target == d.Root);
            }
        });
        Fire(window, e, d);
        window.DispatchEvent(e);
        Assert.True(e.Target == window);
        EventDispatcher.Dispatch(window, e, null, default);
        EV.Is(targets, "#document", "window", "window", "window");
        MutableNode a = EV.In(d, "a");
        a.DispatchEvent(e);
        Assert.True(e.Target == a);
    }

    [Fact]
    public void Handlers_once_passive_and_cancellation_are_as_without_it()
    {
        (MutableDocument d, HostEventTarget window) = Page();
        var log = new List<string>();
        var hooks = new CollectingHooks();
        window.SetEventHandler("load", _ => throw new InvalidOperationException("handler"));
        window.AddEventListener("load", e => log.Add("once:" + EV.Name(e.Target)), new ListenerOptions { Once = true });
        window.AddEventListener("load", e =>
        {
            e.PreventDefault();
            log.Add("passive:" + e.DefaultPrevented);
        }, new ListenerOptions { Passive = true });
        var ev = new DomEvent("load", cancelable: true);
        Assert.True(EventDispatcher.Dispatch(window, ev, hooks, d.Root));
        window.AddEventListener("load", e => e.PreventDefault());
        ev.Reset("load", cancelable: true);
        Assert.False(EventDispatcher.Dispatch(window, ev, hooks, d.Root));
        Assert.True(ev.Target == d.Root);
        EV.Is(log, "once:#document", "passive:False", "passive:False");
        Assert.Equal(2, hooks.Errors);
    }

    [Fact]
    public void The_related_target_is_retargeted_against_the_window_and_not_cleared()
    {
        (MutableDocument d, HostEventTarget window) = Page("<div id=host><template shadowrootmode=open><i id=inner></i></template></div>");
        MutableNode inner = EV.In(d, "inner");
        MutableNode host = EV.In(d, "host");
        EventTargetRef related = default;
        window.AddEventListener("load", e => related = e.RelatedTarget);
        var ev = new DomEvent("load") { RelatedTarget = inner };
        Fire(window, ev, d);
        Assert.True(related == host);
        Assert.True(ev.Target == d.Root && ev.RelatedTarget == host);
    }

    [Fact]
    public void An_override_inside_a_shadow_tree_is_cleared_after_dispatch()
    {
        (MutableDocument d, HostEventTarget window) = Page("<div id=host><template shadowrootmode=open><i id=inner></i></template></div>");
        MutableNode inner = EV.In(d, "inner");
        EventTargetRef during = default;
        window.AddEventListener("x", e => during = e.Target);
        var ev = new DomEvent("x") { RelatedTarget = d.Root };
        EventDispatcher.Dispatch(window, ev, null, inner);
        Assert.True(during == inner);
        Assert.True(ev.Target.IsNull && ev.RelatedTarget.IsNull);
    }

    [Fact]
    public void On_a_node_it_replaces_only_the_first_target_of_the_path()
    {
        (MutableDocument d, HostEventTarget window) = Page("<div id=host><template shadowrootmode=open><i id=inner></i></template></div>");
        MutableNode inner = EV.In(d, "inner");
        var log = new List<string>();
        EventCallback log1 = e => log.Add(EV.Name(e.CurrentTarget) + ">" + EV.Name(e.Target));
        inner.AddEventListener("x", log1);
        EV.In(d, "host").AddEventListener("x", log1);
        window.AddEventListener("x", log1);
        var ev = new DomEvent("x", bubbles: true, composed: true);

        // The related target equals the override, not the target, so the dispatch is not skipped.
        ev.RelatedTarget = d.Root;
        EventDispatcher.Dispatch(inner, ev, null, d.Root);
        EV.Is(log, "inner>#document", "host>host", "window>host");
    }

    [Fact]
    public void A_reused_event_dispatches_at_a_window_without_allocating()
    {
        (MutableDocument d, HostEventTarget window) = Page();
        int calls = 0;
        window.AddEventListener("load", _ => calls++);
        var e = new DomEvent("load");
        EventTargetRef root = d.Root;
        foreach (EventTargetRef over in new[] { default, root })
        {
            Assert.Equal(0, AllocationProbe.Smallest(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    EventDispatcher.Dispatch(window, e, null, over);
                }

                return GC.GetAllocatedBytesForCurrentThread() - before;
            }));
        }

        Assert.True(calls > 0);
    }

    private sealed class CollectingHooks : EventHostHooks
    {
        public int Errors;

        public override void ReportException(Exception exception, DomEvent e, EventTargetRef currentTarget) => Errors++;
    }
}
