using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Labels without a control, and elements that listeners or hooks remove or release while a click activates them.</summary>
public class ActivationRemovalTests
{
    private sealed class Host : EventHostHooks
    {
        public List<string> Log { get; } = [];

        public Action? OnBeforeSubmit { get; set; }

        public Action? OnFocusControl { get; set; }

        public Action? OnFollow { get; set; }

        public Action<MutableNode, MutableNode>? OnFocusChanged { get; set; }

        public override void FocusChanged(MutableNode oldFocus, MutableNode newFocus)
        {
            Assert.False(!oldFocus.IsNull && oldFocus.IsStale);
            Assert.False(!newFocus.IsNull && newFocus.IsStale);
            OnFocusChanged?.Invoke(oldFocus, newFocus);
        }

        public List<Exception> Errors { get; } = [];

        // A listener's exception is reported, not thrown; one raised by activation itself comes out of Dispatch.
        public override void ReportException(Exception exception, DomEvent e, EventTargetRef currentTarget) => Errors.Add(exception);

        public override void FollowHyperlink(MutableNode element, DomEvent e)
        {
            Log.Add("follow:" + element.GetAttribute("id"));
            OnFollow?.Invoke();
        }

        public override bool BeforeSubmit(MutableNode form, MutableNode submitter)
        {
            Log.Add("before-submit");
            OnBeforeSubmit?.Invoke();
            return true;
        }

        public override void SubmitForm(MutableNode form, MutableNode submitter) => Log.Add("submit:" + form.GetAttribute("id") + ":" + submitter.GetAttribute("id"));

        public override void ResetForm(MutableNode form) => Log.Add("reset:" + form.GetAttribute("id"));

        public override void FocusLabeledControl(MutableNode label, MutableNode control)
        {
            Log.Add("focus:" + control.GetAttribute("id"));
            OnFocusControl?.Invoke();
        }
    }

    private static void Click(MutableNode n, Host host) =>
        EventDispatcher.Dispatch(n, new MouseEvent("click", bubbles: true, cancelable: true, composed: true), host);

    private static void Take(MutableNode n, bool release)
    {
        n.Remove();
        if (release)
        {
            n.Document!.Release(n);
        }
    }

    [Theory]
    [InlineData("<label id=l for=nothing>d</label>")]
    [InlineData("<label id=l for=''>d</label><input id=c type=checkbox>")]
    [InlineData("<label id=l for=''><input id=c type=checkbox></label>")]
    [InlineData("<label id=l for=c><input type=checkbox></label><div id=c></div>")]
    [InlineData("<label id=l for=c>d</label><input id=c type=hidden>")]
    [InlineData("<label id=l for=c>d</label><div id=c></div><input id=c type=checkbox>")]
    [InlineData("<label id=l><span>d</span></label><input id=c type=checkbox>")]
    public void A_label_without_a_labeled_control_does_nothing_more(string html)
    {
        MutableDocument d = EV.Doc(html);
        var host = new Host();
        int clicks = 0;
        d.Root.AddEventListener("click", _ => clicks++);
        Click(EV.In(d, "l"), host);
        Assert.Equal(1, clicks);
        Assert.Empty(host.Log);
    }

    [Fact]
    public void A_label_in_a_shadow_tree_looks_only_in_its_tree()
    {
        MutableDocument d = EV.Doc("<input id=outer type=checkbox><div id=host><template shadowrootmode=open>"
            + "<label id=a for=outer>a</label><label id=b for=inner>b</label><input id=inner type=checkbox></template></div>");
        var host = new Host();
        Click(EV.In(d, "a"), host);
        Assert.Empty(host.Log);
        Assert.False(EV.In(d, "outer").Checked);
        Click(EV.In(d, "b"), host);
        EV.Is(host.Log, "focus:inner");
        Assert.True(EV.In(d, "inner").Checked);
    }

    [Fact]
    public void A_label_in_a_detached_subtree_looks_only_in_its_subtree()
    {
        MutableDocument d = EV.Doc("<input id=outer type=checkbox><div id=box><label id=a for=outer>a</label><label id=b for=inner>b</label><input id=inner type=checkbox></div>");
        MutableNode a = EV.In(d, "a"), b = EV.In(d, "b"), inner = EV.In(d, "inner"), outer = EV.In(d, "outer");
        EV.In(d, "box").Remove();
        var host = new Host();
        Click(a, host);
        Assert.Empty(host.Log);
        Assert.False(outer.Checked);
        Click(b, host);
        EV.Is(host.Log, "focus:inner");
        Assert.True(inner.Checked);
    }

    // The clicked element, the element the listener takes out, and the markup.
    public static TheoryData<string, string, string> Cases => new()
    {
        { "<form id=f><input id=s type=submit></form>", "s", "s" },
        { "<form id=f><input id=s type=image></form>", "s", "f" },
        { "<form id=f><button id=s><i id=i>x</i></button></form>", "i", "s" },
        { "<form id=f><button id=s>x</button></form>", "s", "f" },
        { "<form id=f></form><button id=s form=f>x</button>", "s", "f" },
        { "<form id=f><button id=s type=reset>x</button></form>", "s", "s" },
        { "<form id=f><input id=s type=reset></form>", "s", "f" },
        { "<input id=c type=checkbox>", "c", "c" },
        { "<input id=r name=g type=radio>", "r", "r" },
        { "<input id=o name=g type=radio checked><input id=r name=g type=radio>", "r", "o" },
        { "<input id=o name=g type=radio checked><input id=r name=g type=radio>", "r", "r" },
        { "<details id=d><summary id=s>x</summary></details>", "s", "s" },
        { "<details id=d><summary id=s>x</summary></details>", "s", "d" },
        { "<a id=a href=#x>x</a>", "a", "a" },
        { "<label id=l><input id=c type=checkbox><span id=t>x</span></label>", "t", "l" },
        { "<label id=l><input id=c type=checkbox><span id=t>x</span></label>", "t", "c" },
        { "<label id=l><input id=c type=checkbox><span id=t>x</span></label>", "t", "t" },
        { "<label id=l for=c>x</label><input id=c type=checkbox>", "l", "l" },
        { "<label id=l for=c>x</label><input id=c type=checkbox>", "l", "c" },
        { "<div id=w><label id=l for=c><span id=t>x</span></label><input id=c type=checkbox></div>", "t", "w" },
        { "<button id=s popovertarget=p>x</button><div id=p popover></div>", "s", "p" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_listener_may_remove_or_release_what_the_activation_needs(string html, string click, string victim)
    {
        foreach (bool release in new[] { false, true })
        {
            foreach (bool cancel in new[] { false, true })
            {
                MutableDocument d = EV.Doc(html);
                var host = new Host();
                MutableNode target = EV.In(d, click);
                MutableNode taken = EV.In(d, victim);
                target.AddEventListener("click", e =>
                {
                    if (cancel)
                    {
                        e.PreventDefault();
                    }

                    Take(taken, release);
                }, new ListenerOptions { Once = true });
                Click(target, host);
                Assert.Empty(host.Errors);
            }
        }
    }

    [Fact]
    public void A_released_control_form_or_link_reaches_no_hook()
    {
        foreach ((string html, string click, string victim) in new[]
        {
            ("<form id=f><button id=s>x</button></form>", "s", "s"),
            ("<form id=f></form><button id=s form=f>x</button>", "s", "f"),
            ("<a id=a href=#x>x</a>", "a", "a"),
            ("<label id=l for=c>x</label><input id=c type=checkbox>", "l", "c"),
            ("<label id=l for=c>x</label><input id=c type=checkbox>", "l", "l"),
        })
        {
            MutableDocument d = EV.Doc(html);
            var host = new Host();
            MutableNode target = EV.In(d, click);
            MutableNode taken = EV.In(d, victim);
            target.AddEventListener("click", _ => Take(taken, release: true));
            Click(target, host);
            Assert.Empty(host.Errors);
            Assert.Empty(host.Log);
        }
    }

    [Fact]
    public void A_released_click_target_inside_a_label_still_forwards()
    {
        MutableDocument d = EV.Doc("<label id=l><input id=c type=checkbox><span id=t>x</span></label>");
        MutableNode t = EV.In(d, "t");
        var host = new Host();
        t.AddEventListener("click", _ => Take(t, release: true));
        Click(t, host);
        EV.Is(host.Log, "focus:c");
        Assert.True(EV.In(d, "c").Checked);
    }

    // The events and hooks an activation runs after the click: each may release what the next step needs.
    [Theory]
    [InlineData("<form id=f><button id=s>x</button></form>", "submit", "f")]
    [InlineData("<form id=f></form><button id=s form=f>x</button>", "submit", "s")]
    [InlineData("<form id=f><button id=s type=reset>x</button></form>", "reset", "f")]
    [InlineData("<input id=s type=checkbox>", "input", "s")]
    [InlineData("<input id=s name=g type=radio>", "input", "s")]
    public void An_activation_event_listener_may_release(string html, string type, string victim)
    {
        MutableDocument d = EV.Doc(html);
        var host = new Host();
        MutableNode s = EV.In(d, "s");
        MutableNode taken = EV.In(d, victim);
        int ran = 0, changes = 0;
        d.Root.AddEventListener(type, _ =>
        {
            ran++;
            Take(taken, release: true);
        });
        d.Root.AddEventListener("change", _ => changes++);
        Click(s, host);
        Assert.Equal(1, ran);
        Assert.Equal(0, changes);
        Assert.Empty(host.Errors);
        Assert.DoesNotContain(host.Log, x => x != "before-submit");
    }

    [Theory]
    [InlineData("f")]
    [InlineData("s")]
    public void Before_submit_may_release_the_form_or_submitter(string victim)
    {
        MutableDocument d = EV.Doc("<form id=f></form><button id=s form=f>x</button>");
        MutableNode taken = EV.In(d, victim);
        var host = new Host { OnBeforeSubmit = () => Take(taken, release: true) };
        int submits = 0;
        d.Root.AddEventListener("submit", _ => submits++);
        Click(EV.In(d, "s"), host);
        Assert.Equal(0, submits);
        EV.Is(host.Log, "before-submit");
    }

    [Theory]
    [InlineData("c")]
    [InlineData("l")]
    public void Focusing_the_labeled_control_may_release(string victim)
    {
        MutableDocument d = EV.Doc("<label id=l for=c>x</label><input id=c type=checkbox>");
        MutableNode taken = EV.In(d, victim);
        MutableNode c = EV.In(d, "c");
        var host = new Host { OnFocusControl = () => Take(taken, release: true) };
        Click(EV.In(d, "l"), host);
        EV.Is(host.Log, "focus:c");
        if (victim == "l")
        {
            Assert.True(c.Checked);
        }
    }

    [Theory]
    [InlineData("<form id=f><button id=s>x</button></form>")]
    [InlineData("<form id=f><input id=s type=submit></form>")]
    [InlineData("<form id=f method=dialog><input id=s type=image></form>")]
    public void A_form_outside_the_document_is_not_submitted(string html)
    {
        MutableDocument d = EV.Doc(html);
        MutableNode form = EV.In(d, "f"), s = EV.In(d, "s");
        var host = new Host();
        int submits = 0;
        form.AddEventListener("submit", _ => submits++);
        form.Remove();
        Click(s, host);
        Assert.Equal(0, submits);
        Assert.Empty(host.Log);
    }

    [Theory]
    [InlineData("before-submit", 1)]
    [InlineData("submit", 1)]
    public void A_form_removed_during_the_submission_is_not_submitted(string when, int expectedEvents)
    {
        MutableDocument d = EV.Doc("<form id=f><button id=s>x</button></form>");
        MutableNode form = EV.In(d, "f");
        var host = new Host();
        int submits = 0;
        if (when == "before-submit")
        {
            host.OnBeforeSubmit = () => form.Remove();
        }

        form.AddEventListener("submit", _ =>
        {
            submits++;
            if (when == "submit")
            {
                form.Remove();
            }
        });
        Click(EV.In(d, "s"), host);
        Assert.Equal(expectedEvents, submits);
        EV.Is(host.Log, "before-submit");
    }

    [Fact]
    public void A_form_outside_the_document_is_still_reset()
    {
        MutableDocument d = EV.Doc("<form id=f><button id=s type=reset>x</button></form>");
        MutableNode s = EV.In(d, "s");
        var host = new Host();
        EV.In(d, "f").Remove();
        Click(s, host);
        EV.Is(host.Log, "reset:f");
    }

    // Who releases the element that is about to get focus: the hook for the old element, or one of its listeners.
    [Theory]
    [InlineData("hook", FocusEventOrder.Standard)]
    [InlineData("blur", FocusEventOrder.Standard)]
    [InlineData("focusout", FocusEventOrder.Standard)]
    [InlineData("hook", FocusEventOrder.FocusInOutAfter)]
    [InlineData("blur", FocusEventOrder.FocusInOutAfter)]
    public void A_focus_update_stops_when_the_new_element_is_released(string when, FocusEventOrder order)
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b>");
        MutableNode a = EV.In(d, "a"), b = EV.In(d, "b");
        var host = new Host();
        Assert.True(Focus.FocusElement(a, hooks: host));
        var seen = new List<string>();
        foreach (string type in new[] { "blur", "focusout" })
        {
            a.AddEventListener(type, e =>
            {
                seen.Add(e.Type);
                if (e.Type == when)
                {
                    Take(b, release: true);
                }
            });
        }

        host.OnFocusChanged = (old, _) =>
        {
            if (when == "hook" && !old.IsNull)
            {
                Take(b, release: true);
            }
        };

        Assert.False(Focus.FocusElementInOrder(b, order, hooks: host));
        Assert.True(Focus.FocusedElement(d).IsNull);
        EV.Is(seen, "blur", "focusout");
        Assert.Empty(host.Errors);
    }

    private sealed class Registered(Action? pre, List<string> log) : ActivationBehavior
    {
        public override object? LegacyPreActivation(MutableNode element, DomEvent e)
        {
            pre?.Invoke();
            return null;
        }

        public override void LegacyCanceledActivation(MutableNode element, DomEvent e, object? state) => log.Add("canceled");

        public override void Activate(MutableNode element, DomEvent e) => log.Add("activate");
    }

    [Fact]
    public void A_registered_behaviour_is_skipped_for_a_released_element()
    {
        var log = new List<string>();
        MutableDocument d = EV.Doc("<div id=x></div><a id=a href=#x>x</a>");
        MutableNode x = EV.In(d, "x");
        x.SetActivationBehavior(new Registered(() => Take(x, release: true), log));
        Click(x, new Host());
        MutableNode a = EV.In(d, "a");
        a.SetActivationBehavior(new Registered(null, log));
        var host = new Host { OnFollow = () => Take(a, release: true) };
        Click(a, host);
        EV.Is(host.Log, "follow:a");
        Assert.Empty(log);
    }
}
