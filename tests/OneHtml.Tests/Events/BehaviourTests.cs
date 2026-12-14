using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Activation behaviour (DOM 2.9, HTML 4.10, 4.11): what OneHtml does itself and what it hands to the host.</summary>
public class ActivationTests
{
    private sealed class Host : EventHostHooks
    {
        public List<string> Log { get; } = [];

        public override void FollowHyperlink(MutableNode element, DomEvent e) => Log.Add("follow:" + element.GetAttribute("id"));

        public override void SubmitForm(MutableNode form, MutableNode submitter) => Log.Add("submit:" + form.GetAttribute("id") + ":" + submitter.GetAttribute("id"));

        public override void ResetForm(MutableNode form) => Log.Add("reset:" + form.GetAttribute("id"));
    }

    private static MutableNode Click(MutableDocument d, string id, bool cancel = false)
    {
        MutableNode n = EV.In(d, id);
        n.DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true));
        return n;
    }

    [Fact] // legacy-pre-activation-behavior.window.js, Event-dispatch-click
    public void Checkbox_toggles_before_listeners_and_fires_input_and_change()
    {
        MutableDocument d = EV.Doc("<input id=c type=checkbox>");
        MutableNode c = EV.In(d, "c");
        var log = new List<string>();
        c.AddEventListener("click", e => log.Add("click:" + c.Checked));
        c.AddEventListener("input", e => log.Add("input:" + e.EventPhase));
        c.AddEventListener("change", _ => log.Add("change"));
        c.DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true));
        EV.Is(log, "click:True", "input:AtTarget", "change");
        Assert.True(c.Checked);
    }

    [Fact] // legacy-canceled-activation: canceling reverts
    public void Canceled_click_reverts_checkbox_and_radio()
    {
        MutableDocument d = EV.Doc("<input id=c type=checkbox><input id=r1 name=g type=radio checked><input id=r2 name=g type=radio>");
        EV.In(d, "c").AddEventListener("click", e => e.PreventDefault());
        EV.In(d, "r2").AddEventListener("click", e => e.PreventDefault());
        Click(d, "c");
        Assert.False(EV.In(d, "c").Checked);
        Click(d, "r2");
        Assert.True(EV.In(d, "r1").Checked);
        Assert.False(EV.In(d, "r2").Checked);
        EV.In(d, "r2").RemoveAllEventListeners();
        Click(d, "r2");
        Assert.False(EV.In(d, "r1").Checked);
        Assert.True(EV.In(d, "r2").Checked);
    }

    [Fact] // Event-dispatch-single-activation-behavior: only the innermost activation target runs
    public void Only_one_activation_behavior_runs()
    {
        var h = new Host();
        MutableDocument d = EV.Doc("<form id=f><a id=link href='#x'><button id=b type=button>x</button></a><button id=s>go</button></form>");
        d.EventHooks = h;
        Click(d, "b");
        Assert.Empty(h.Log);
        Click(d, "link");
        EV.Is(h.Log, "follow:link");
        h.Log.Clear();
        Click(d, "s");
        EV.Is(h.Log, "submit:f:s");
    }

    [Fact] // submit and reset events are cancelable; the host only hears of uncanceled ones
    public void Submit_and_reset_reach_the_form_owner()
    {
        var h = new Host();
        MutableDocument d = EV.Doc("<form id=f><input id=i type=submit><input id=r type=reset></form><input id=o type=submit form=f>");
        d.EventHooks = h;
        Click(d, "i");
        Click(d, "r");
        Click(d, "o");
        EV.Is(h.Log, "submit:f:i", "reset:f", "submit:f:o");
        h.Log.Clear();
        EV.In(d, "f").AddEventListener("submit", e => { e.PreventDefault(); Assert.IsType<SubmitEvent>(e); });
        EV.In(d, "f").AddEventListener("reset", e => e.PreventDefault());
        Click(d, "i");
        Click(d, "r");
        Assert.Empty(h.Log);
    }

    [Fact] // label-default-action: the label forwards a synthetic click to its control, interactive descendants do not
    public void Label_forwards_the_click()
    {
        MutableDocument d = EV.Doc("<label id=l><input id=c type=checkbox><span id=t>text</span><button id=b type=button>b</button></label><label id=l2 for=c2>x</label><input id=c2 type=checkbox>");
        int clicks = 0;
        EV.In(d, "c").AddEventListener("click", e => { clicks++; Assert.False(e.IsTrusted); });
        Click(d, "t");
        Assert.Equal(1, clicks);
        Assert.True(EV.In(d, "c").Checked);
        Click(d, "b");
        Click(d, "c"); // a click on the control itself is not forwarded again
        Assert.Equal(2, clicks);
        Click(d, "l2");
        Assert.True(EV.In(d, "c2").Checked);
    }

    [Fact] // summary activation toggles details
    public void Summary_toggles_details()
    {
        MutableDocument d = EV.Doc("<details id=dt><summary id=s>s</summary>body</details>");
        Click(d, "s");
        Assert.True(EV.In(d, "dt").HasAttribute("open"));
        Click(d, "s");
        Assert.False(EV.In(d, "dt").HasAttribute("open"));
    }

    private static bool Trusted(MutableDocument d, string id, string type, Action<MutableNode> activate, string[] types, out List<string> seen)
    {
        var log = new List<string>();
        MutableNode n = EV.In(d, id);
        foreach (string t in types)
        {
            MutableNode owner = t is "submit" or "reset" ? n.Closest("form") : n;
            owner.AddEventListener(t, e => log.Add(t + ":" + e.IsTrusted));
        }

        activate(n);
        seen = log;
        return true;
    }

    [Fact] // HTML 4.10.5.1.15/.16: input and change are trusted when the activating click was
    public void Checkbox_and_radio_events_follow_the_trust_of_the_click()
    {
        MutableDocument d = EV.Doc("<input id=c type=checkbox><input id=r name=g type=radio>");
        string[] types = ["input", "change"];
        foreach (string id in new[] { "c", "r" })
        {
            _ = Trusted(d, id, "click", n => n.DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true) { IsTrusted = true }), types, out List<string> seen);
            EV.Is(seen, "input:True", "change:True");
            MutableDocument d2 = EV.Doc("<input id=c type=checkbox><input id=r name=g type=radio>");
            _ = Trusted(d2, id, "click", n => n.DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true)), types, out seen);
            EV.Is(seen, "input:False", "change:False");
            MutableDocument d3 = EV.Doc("<input id=c type=checkbox><input id=r name=g type=radio>");
            _ = Trusted(d3, id, "click", n => n.Click(), types, out seen);
            EV.Is(seen, "input:False", "change:False");
        }
    }

    [Fact] // label forwarding is a synthetic click: untrusted even from a trusted click, so the control's events are too
    public void Label_forwarding_is_untrusted()
    {
        MutableDocument d = EV.Doc("<label id=l for=c>x</label><input id=c type=checkbox>");
        var log = new List<string>();
        EV.In(d, "c").AddEventListener("click", e => log.Add("click:" + e.IsTrusted));
        EV.In(d, "c").AddEventListener("input", e => log.Add("input:" + e.IsTrusted));
        EV.In(d, "c").AddEventListener("change", e => log.Add("change:" + e.IsTrusted));
        EV.In(d, "l").DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true) { IsTrusted = true });
        EV.Is(log, "click:False", "input:False", "change:False");
    }

    [Fact] // submit and reset events follow the trust of the click on the button
    public void Submit_and_reset_events_follow_the_trust_of_the_click()
    {
        foreach (bool trusted in new[] { true, false })
        {
            MutableDocument d = EV.Doc("<form id=f><input id=s type=submit><button id=r type=reset>r</button></form>");
            d.EventHooks = new Host();
            var log = new List<string>();
            EV.In(d, "f").AddEventListener("submit", e => { log.Add("submit:" + e.IsTrusted); e.PreventDefault(); });
            EV.In(d, "f").AddEventListener("reset", e => log.Add("reset:" + e.IsTrusted));
            EV.In(d, "s").DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true) { IsTrusted = trusted });
            EV.In(d, "r").DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true) { IsTrusted = trusted });
            string t = trusted ? "True" : "False";
            EV.Is(log, "submit:" + t, "reset:" + t);
        }
    }

    [Fact] // hosts register extra activation, and Click() skips disabled controls
    public void Registered_activation_and_click_method()
    {
        MutableDocument d = EV.Doc("<div id=x></div><button id=b disabled>b</button>");
        var log = new List<string>();
        EV.In(d, "x").SetActivationBehavior(new Probe(log));
        Click(d, "x");
        EV.Is(log, "pre", "activate");
        log.Clear();
        EV.In(d, "x").AddEventListener("click", e => e.PreventDefault());
        Click(d, "x");
        EV.Is(log, "pre", "canceled:state");
        int n = 0;
        EV.In(d, "b").AddEventListener("click", _ => n++);
        EV.In(d, "b").Click();
        Assert.Equal(0, n);
        EV.In(d, "b").DispatchEvent(new MouseEvent("click", bubbles: true));
        Assert.Equal(1, n);
    }

    private sealed class Probe(List<string> log) : ActivationBehavior
    {
        public override object? LegacyPreActivation(MutableNode element, DomEvent e)
        {
            log.Add("pre");
            return "state";
        }

        public override void LegacyCanceledActivation(MutableNode element, DomEvent e, object? state) => log.Add("canceled:" + state);

        public override void Activate(MutableNode element, DomEvent e) => log.Add("activate");
    }

    [Fact] // activation through a shadow boundary: the host's inner button is the target seen by the shadow-including path
    public void Activation_inside_a_shadow_tree()
    {
        var h = new Host();
        MutableDocument d = EV.Doc("<div id=host><template shadowrootmode=closed><form id=f><button id=s>go</button></form></template></div>");
        d.EventHooks = h;
        Click(d, "s");
        EV.Is(h.Log, "submit:f:s");
    }
}

/// <summary>HTML 6.6 focus helpers over declarative and imperative shadow roots.</summary>
public class FocusTests
{
    private static string Names(IEnumerable<MutableNode> nodes) => string.Join(",", nodes.Select(n => n.GetAttribute("id")));

    [Fact] // focus-navigation-with-delegatesFocus, ShadowRoot-delegatesFocus
    public void Focus_delegate_picks_the_first_focusable_in_the_root()
    {
        MutableDocument d = EV.Doc("<div id=h><template shadowrootmode=open shadowrootdelegatesfocus><span id=s>x</span><input id=i1><input id=i2></template></div><div id=plain><template shadowrootmode=open><input id=p></template></div>");
        Assert.Equal("i1", Focus.FocusDelegate(EV.In(d, "h")).GetAttribute("id"));
        Assert.True(Focus.FocusDelegate(EV.In(d, "plain")).IsNull);
        Assert.True(Focus.FocusElement(EV.In(d, "h")));
        Assert.Equal("i1", Focus.FocusedElement(d).GetAttribute("id"));
        Assert.Equal("h", Focus.ActiveElement(d.Root).GetAttribute("id"));
        Assert.Equal("i1", Focus.ActiveElement(EV.RootOf(d, "h")).GetAttribute("id"));
        // Focusing the host again keeps the focused descendant (HTML 6.6.4 get the focusable area).
        EV.In(d, "i2");
        Assert.True(Focus.FocusElement(EV.In(d, "h")));
        Assert.Equal("i1", Focus.FocusedElement(d).GetAttribute("id"));
        // A non-delegating host is not focusable by itself.
        Assert.False(Focus.FocusElement(EV.In(d, "plain")));
    }

    [Fact] // autofocus beats tree order in the delegate
    public void Autofocus_candidate_comes_first()
    {
        MutableDocument d = EV.Doc("<div id=h><template shadowrootmode=open shadowrootdelegatesfocus><input id=a><input id=b autofocus></template></div>");
        Assert.Equal("b", Focus.FocusDelegate(EV.In(d, "h")).GetAttribute("id"));
    }

    [Fact] // nested delegating hosts
    public void Delegation_looks_through_nested_hosts()
    {
        MutableDocument d = EV.Doc("<div id=o><template shadowrootmode=open shadowrootdelegatesfocus><div id=m><template shadowrootmode=open shadowrootdelegatesfocus><button id=deep>b</button></template></div></template></div>");
        Assert.Equal("deep", Focus.FocusDelegate(EV.In(d, "o")).GetAttribute("id"));
    }

    [Fact] // focus update steps: blur, focusout, focus, focusin, with related targets retargeted
    public void Focus_events_fire_in_order_with_retargeting()
    {
        MutableDocument d = EV.Doc("<input id=a><div id=h><template shadowrootmode=closed><input id=b></template></div>");
        var log = new List<string>();
        foreach (string type in new[] { "blur", "focusout", "focus", "focusin" })
        {
            string t = type;
            d.Root.AddEventListener(t, e => log.Add(t + ":" + EV.Name(e.Target) + ">" + (e.RelatedTarget.IsNull ? "null" : EV.Name(e.RelatedTarget))), ListenerOptions.ForCapture(true));
        }

        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        Assert.True(Focus.FocusElement(EV.In(d, "b")));
        Focus.Unfocus(EV.In(d, "b"));
        EV.Is(log, "focus:a>null", "focusin:a>null", "blur:a>h", "focusout:a>h", "focus:h>a", "focusin:h>a", "blur:h>null", "focusout:h>null");
        Assert.True(Focus.FocusedElement(d).IsNull);
        Assert.False(Focus.FocusElement(EV.Doc("<p id=q>x</p>").Root.FirstChild.IsNull ? default : EV.Doc("<p>x</p>").DocumentElement.LastChild.FirstChild));
    }

    [Fact] // the old focused area is gone (activeElement is the body) while blur and focusout run; the new one is designated right before focus
    public void Blur_and_focusout_see_no_focused_element()
    {
        MutableDocument d = EV.Doc("<div id=w><input id=a></div><div id=h><template shadowrootmode=open><input id=b></template></div>");
        MutableNode a = EV.In(d, "a");
        MutableNode w = EV.In(d, "w");
        MutableNode h = EV.In(d, "h");
        var log = new List<string>();
        foreach (string type in new[] { "blur", "focusout", "focus", "focusin" })
        {
            string t = type;
            d.Root.AddEventListener(t, e =>
            {
                MutableNode active = Focus.ActiveElement(d.Root);
                log.Add(t + ":" + (active.IsNull ? "none" : active.GetAttribute("id")) + ":" + (a.Matches(":focus") ? "F" : "-") + (w.Matches(":focus-within") ? "W" : "-"));
            }, ListenerOptions.ForCapture(true));
        }

        Assert.True(Focus.FocusElement(a));
        log.Clear();
        Focus.Unfocus(a);
        EV.Is(log, "blur:none:--", "focusout:none:--");

        log.Clear();
        Assert.True(Focus.FocusElement(a));
        Assert.True(Focus.FocusElement(EV.In(d, "b")));
        // Nothing is focused during blur and focusout; the new element (the host, retargeted) is active from focus on.
        EV.Is(log, "focus:a:FW", "focusin:a:FW", "blur:none:--", "focusout:none:--", "focus:h:--", "focusin:h:--");
        Assert.Equal("h", Focus.ActiveElement(d.Root).GetAttribute("id"));
        Assert.True(h.Matches(":focus-within"));
    }

    [Fact] // a host listener that only clears focus during blur must not cancel the pending focus
    public void A_blur_handler_that_only_clears_focus_does_not_cancel_the_pending_focus()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b>");
        var log = new List<string>();
        d.Root.AddEventListener("blur", e =>
        {
            MutableNode active = Focus.ActiveElement(d.Root);
            log.Add("blur:" + EV.Name(e.Target) + ":" + (active.IsNull ? "none" : active.GetAttribute("id")));
            Focus.Unfocus(EV.In(d, "b"));
            Focus.Update(d, default, default);
        }, ListenerOptions.ForCapture(true));
        d.Root.AddEventListener("focus", e => log.Add("focus:" + EV.Name(e.Target)), ListenerOptions.ForCapture(true));
        d.Root.AddEventListener("focusin", e => log.Add("focusin:" + EV.Name(e.Target)), ListenerOptions.ForCapture(true));
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        Assert.True(Focus.FocusElement(EV.In(d, "b")));
        EV.Is(log, "blur:a:none", "focus:b", "focusin:b");
        Assert.Equal("b", Focus.FocusedElement(d).GetAttribute("id"));
    }

    [Fact] // focus moves a to b: blur and focusout at a name b as related target; focus and focusin at b name a
    public void Focus_events_carry_related_targets_and_no_active_element_during_blur()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b>");
        var log = new List<string>();
        foreach (string type in new[] { "blur", "focusout", "focus", "focusin" })
        {
            string t = type;
            d.Root.AddEventListener(t, e =>
            {
                MutableNode active = Focus.ActiveElement(d.Root);
                log.Add(t + ":" + EV.Name(e.Target) + ">" + EV.Name(e.RelatedTarget) + ":" + (active.IsNull ? "none" : active.GetAttribute("id")));
            }, ListenerOptions.ForCapture(true));
        }

        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        Assert.True(Focus.FocusElement(EV.In(d, "b")));
        EV.Is(log, "blur:a>b:none", "focusout:a>b:none", "focus:b>a:b", "focusin:b>a:b");
    }

    [Fact] // FocusChanged follows the order: old focus cleared first, then the new one designated
    public void FocusChanged_reports_the_clear_then_the_designation()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b>");
        var log = new List<string>();
        d.EventHooks = new RecordingHooks(log, d);
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        Assert.True(Focus.FocusElement(EV.In(d, "b")));
        EV.Is(log, "changed:a>-:-", "changed:->b:b");
    }

    private sealed class RecordingHooks(List<string> log, MutableDocument d) : EventHostHooks
    {
        public override void FocusChanged(MutableNode oldFocus, MutableNode newFocus) =>
            log.Add("changed:" + (oldFocus.IsNull ? "-" : oldFocus.GetAttribute("id")) + ">" + (newFocus.IsNull ? "-" : newFocus.GetAttribute("id")) + ":" +
                (Focus.FocusedElement(d) is { IsNull: false } f ? f.GetAttribute("id") : "-"));
    }

    [Fact] // a blur handler that moves focus elsewhere stops the original update
    public void A_blur_handler_that_refocuses_cancels_the_pending_focus()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b><input id=c>");
        var log = new List<string>();
        d.Root.AddEventListener("focus", e => log.Add("focus:" + EV.Name(e.Target)), ListenerOptions.ForCapture(true));
        d.Root.AddEventListener("blur", e =>
        {
            if (EV.Name(e.Target) == "a")
            {
                Focus.FocusElement(EV.In(d, "c"));
            }
        }, ListenerOptions.ForCapture(true));
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        Focus.FocusElement(EV.In(d, "b"));
        EV.Is(log, "focus:a", "focus:c");
        Assert.Equal("c", Focus.FocusedElement(d).GetAttribute("id"));
    }

    [Fact] // focus-tabindex-order-shadow-*: positive tabindex first, then tree order; hosts and slots own scopes
    public void Sequential_order_follows_tabindex_and_scopes()
    {
        MutableDocument d = EV.Doc(
            "<input id=a tabindex=2><input id=b><div id=h><template shadowrootmode=open><input id=s1 tabindex=3><input id=s2><slot id=sl></slot></template>" +
            "<input id=l1><input id=l2 tabindex=-1></div><input id=c tabindex=1><input id=n tabindex=-1>");
        var order = new List<MutableNode>();
        Focus.SequentialOrder(d.Root, order);
        Assert.Equal("c,a,b,s1,s2,l1", Names(order)); // the positive ones first; host scope in place; slotted l1 after s2
        var snapshotOrder = new List<Node>();
        WorkingSnapshot snap = d.Snapshot();
        ShadowDom.SequentialFocusOrder(snap.Document.Root, snapshotOrder);
        Assert.Equal("c,a,b,s1,s2,l1", string.Join(",", snapshotOrder.Select(n => n.GetAttribute("id"))));
    }

    [Fact] // delegating host with a tabindex is replaced by its contents; a negative host drops them
    public void Hosts_in_the_order()
    {
        MutableDocument d = EV.Doc(
            "<div id=h1 tabindex=0><template shadowrootmode=open shadowrootdelegatesfocus><input id=x></template></div>" +
            "<div id=h2 tabindex=0><template shadowrootmode=open><input id=y></template></div>" +
            "<div id=h3 tabindex=-1><template shadowrootmode=open><input id=z></template></div>");
        var order = new List<MutableNode>();
        Focus.SequentialOrder(d.Root, order);
        Assert.Equal("x,h2,y", Names(order));
    }
}

/// <summary>slotchange, fired from the notify step of the working layer.</summary>
public class SlotChangeTests
{
    [Fact] // slotchange.html (the part not needing script)
    public void Slotchange_fires_once_per_slot_at_the_notify_step_and_bubbles_inside_the_tree()
    {
        MutableDocument d = EV.Doc("<div id=h><template shadowrootmode=open><div id=wrap><slot id=s></slot></div></template></div>");
        MutableNode host = EV.In(d, "h"), slot = EV.In(d, "s");
        var log = new List<string>();
        slot.AddEventListener("slotchange", e => log.Add("slot:" + e.EventPhase));
        EV.In(d, "wrap").AddEventListener("slotchange", e => log.Add("wrap:" + EV.Name(e.Target)));
        d.Root.AddEventListener("slotchange", _ => log.Add("doc"));
        MutableNode a = d.CreateElement("span"), b = d.CreateElement("span");
        host.AppendChild(a);
        host.AppendChild(b);
        Assert.Empty(log);
        d.NotifyMutationObservers();
        EV.Is(log, "slot:AtTarget", "wrap:s");
        d.NotifyMutationObservers();
        Assert.Equal(2, log.Count);
    }

    [Fact] // imperative-slot-api-slotchange: manual assignment signals too
    public void Manual_assignment_signals()
    {
        MutableDocument d = EV.Doc("<div id=h></div>");
        MutableNode host = EV.In(d, "h");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode slot = d.CreateElement("slot");
        root.AppendChild(slot);
        MutableNode child = d.CreateElement("p");
        host.AppendChild(child);
        d.NotifyMutationObservers();
        int n = 0;
        slot.AddEventListener("slotchange", _ => n++);
        slot.Assign(child);
        d.NotifyMutationObservers();
        Assert.Equal(1, n);
    }
}

/// <summary>The allocation promises of the dispatcher.</summary>
[Collection(SerialRun.Name)]
public class EventAllocationTests
{
    [Fact]
    public void No_listener_checks_and_reused_event_dispatch_allocate_nothing()
    {
        MutableDocument d = EV.Doc("<div id=a><div id=b><span id=c>x</span></div></div><div id=h><template shadowrootmode=closed><i id=in></i></template></div>");
        MutableNode a = EV.In(d, "a"), c = EV.In(d, "c"), inner = EV.In(d, "in");
        int n = 0;
        a.AddEventListener("mousemove", _ => n++);
        d.Root.AddEventListener("wheel", e => e.PreventDefault(), new ListenerOptions { Passive = true });
        EV.In(d, "h").AddEventListener("mousemove", _ => n++);
        var e = new MouseEvent("mousemove", bubbles: true, composed: true);
        var related = new MouseEvent("mouseover", bubbles: true, composed: true);

        for (int i = 0; i < 200; i++)
        {
            e.Reset("mousemove", true, false, true);
            c.DispatchEvent(e);
            e.Reset("mousemove", true, false, true);
            e.RelatedTarget = c;
            inner.DispatchEvent(e);
            _ = EventDispatcher.HasListeners(c, "mouseout");
        }

        int passes = 0;
        long Dispatching()
        {
            passes++;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                e.Reset("mousemove", true, false, true);
                c.DispatchEvent(e);
                e.Reset("mousemove", true, false, true);
                e.RelatedTarget = c;
                inner.DispatchEvent(e);
                if (EventDispatcher.HasListeners(c, "mouseout"))
                {
                    related.Reset("mouseout");
                }
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.Equal(0, AllocationProbe.Smallest(Dispatching));
        Assert.Equal(2 * (200 + 1000 * passes), n);

        bool any = false;
        long Checking()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                any |= EventDispatcher.HasListeners(c, "pointermove");
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.Equal(0, AllocationProbe.Smallest(Checking));
        Assert.False(any);
    }

    [Fact] // the path lives only during a dispatch, so an event costs its own object and nothing for the path
    public void A_new_event_allocates_no_path_whether_or_not_it_is_dispatched()
    {
        MutableDocument d = EV.Doc("<div id=a><div id=b><span id=c>x</span></div></div>");
        MutableNode a = EV.In(d, "a"), c = EV.In(d, "c");
        int n = 0;
        a.AddEventListener("click", _ => n++);
        for (int i = 0; i < 100; i++)
        {
            c.DispatchEvent(new DomEvent("click", bubbles: true));
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        DomEvent last = null!;
        for (int i = 0; i < 1000; i++)
        {
            last = new DomEvent("click", bubbles: true);
        }

        long constructed = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            c.DispatchEvent(new DomEvent("click", bubbles: true));
        }

        long dispatched = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1100, n);
        Assert.NotNull(last);
        Assert.True(constructed < 1000 * 300, "constructing allocated " + constructed / 1000 + " bytes per event");
        Assert.True(dispatched - constructed < 4000, "dispatching allocated " + (dispatched - constructed) / 1000 + " more bytes per event");
    }

    [Fact] // wrapping a parsed document in a mutable one, and snapshot node mapping, are cheap
    public void Wrapping_and_mapping_costs_are_small()
    {
        string html = "<!doctype html><html><body>" + string.Concat(Enumerable.Range(0, 2000).Select(i => "<div id=d" + i + "><p>t</p></div>")) + "</body></html>";
        Document doc = Document.Parse(html);
        _ = MutableDocument.Create(doc);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++)
        {
            _ = MutableDocument.Create(doc);
        }

        sw.Stop();
        MutableDocument m = MutableDocument.Create(doc);
        WorkingSnapshot s = m.Snapshot();
        Node n = s.Document.GetElementById("d1000");
        MutableNode mn = default;
        Assert.Equal(0, AllocationProbe.Smallest(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                mn = s.ToMutable(n);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }));
        Assert.Equal("d1000", mn.GetAttribute("id"));
        Assert.True(sw.Elapsed.TotalMilliseconds / 20 < 20, "Create took " + sw.Elapsed.TotalMilliseconds / 20 + " ms for 6000 nodes");
    }
}
