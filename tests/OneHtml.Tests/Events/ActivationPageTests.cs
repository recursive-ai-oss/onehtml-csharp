using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>dom/events pages about activation behaviour: single activation, detached controls, click rules.</summary>
public class ActivationPageTests
{
    private sealed class Recorder : EventHostHooks
    {
        public List<string> Activated { get; } = [];

        public override void FollowHyperlink(MutableNode element, DomEvent e) => Activated.Add(element.GetAttribute("id")!);
    }

    // The items of Event-dispatch-single-activation-behavior.html: markup with `{n}` replaced by a unique suffix, the id of the element
    // that is clicked, the id of the element that holds children (the container), and the ids that activate when clicked.
    private static readonly (string Html, string Click, string Container, string[] Activates)[] Items =
    [
        ("<input id=c{n} type=checkbox>", "c{n}", "c{n}", ["c{n}"]),
        ("<input id=r{n} type=radio>", "r{n}", "r{n}", ["r{n}"]),
        ("<form id=fs{n} class=a><input id=s{n} type=submit></form>", "s{n}", "s{n}", ["fs{n}"]),
        ("<form id=fi{n} class=a><input id=i{n} type=image></form>", "i{n}", "i{n}", ["fi{n}"]),
        ("<form id=fr{n} class=a><input id=x{n} type=reset></form>", "x{n}", "x{n}", ["fr{n}"]),
        ("<form id=fb{n} class=a><button id=b{n} type=submit></button></form>", "b{n}", "b{n}", ["fb{n}"]),
        ("<form id=fR{n} class=a><button id=B{n} type=reset></button></form>", "B{n}", "B{n}", ["fR{n}"]),
        ("<a id=a{n} href='#link'></a>", "a{n}", "a{n}", ["a{n}"]),
        ("<area id=ar{n} href='#link'>", "ar{n}", "ar{n}", ["ar{n}"]),
        ("<details id=d{n}><summary id=sm{n}></summary></details>", "sm{n}", "sm{n}", ["d{n}"]),
        ("<label id=l{n}><input id=lc{n} type=checkbox><span id=ls{n}>label</span></label>", "ls{n}", "ls{n}", ["lc{n}"]),
        ("<label id=lb{n}><button id=lbb{n} type=button></button></label>", "lbb{n}", "lb{n}", []),
    ];

    [Fact] // Event-dispatch-single-activation-behavior.html: every ordered pair, the target nested in the other's container
    public void Only_the_innermost_activation_target_activates()
    {
        int pairs = 0;
        for (int t = 0; t < Items.Length; t++)
        {
            for (int p = 0; p < Items.Length; p++)
            {
                if (t == p)
                {
                    continue;
                }

                var rec = new Recorder();
                MutableDocument d = EV.Doc(string.Empty);
                d.EventHooks = rec;
                MutableNode body = d.DocumentElement.LastChild;
                MutableNode parentFrag = d.ParseFragment(Items[p].Html.Replace("{n}", "P", StringComparison.Ordinal), body);
                body.AppendChild(parentFrag);
                MutableNode targetFrag = d.ParseFragment(Items[t].Html.Replace("{n}", "T", StringComparison.Ordinal), body);
                d.Commit();
                MutableNode container = EV.In(d, Items[p].Container.Replace("{n}", "P", StringComparison.Ordinal));
                container.AppendChild(targetFrag);
                d.Commit();

                var activated = new List<string>();
                foreach (string id in Items.SelectMany(i => i.Activates).Select(a => a.Replace("{n}", "T", StringComparison.Ordinal)).Concat(Items.SelectMany(i => i.Activates).Select(a => a.Replace("{n}", "P", StringComparison.Ordinal))).Distinct())
                {
                    MutableNode n;
                    try
                    {
                        n = EV.In(d, id);
                    }
                    catch (InvalidOperationException)
                    {
                        continue;
                    }

                    string tag = n.LocalName;
                    if (tag == "form")
                    {
                        // Count the form's own submit and reset: a nested form's event also bubbles through this one.
                        n.AddEventListener("submit", e => { e.PreventDefault(); if (e.Target.Node == n) { activated.Add(id); } });
                        n.AddEventListener("reset", e => { if (e.Target.Node == n) { activated.Add(id); } });
                    }
                    else if (tag == "input")
                    {
                        n.AddEventListener("input", _ => { if (n.HasAttribute("checked")) { activated.Add(id); } });
                    }
                }

                MutableNode click = EV.In(d, Items[t].Click.Replace("{n}", "T", StringComparison.Ordinal));
                click.DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true));
                activated.AddRange(rec.Activated);
                MutableNode details = d.Root;
                foreach (string id in new[] { "dT", "dP" })
                {
                    try
                    {
                        if (EV.In(d, id).HasAttribute("open"))
                        {
                            activated.Add(id);
                        }
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }

                _ = details;
                string[] expected = Items[t].Activates.Select(a => a.Replace("{n}", "T", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
                Assert.True(expected.SequenceEqual(activated.Order(StringComparer.Ordinal)), $"target {Items[t].Click} in {Items[p].Click}: got [{string.Join(",", activated)}]");
                pairs++;
            }
        }

        Assert.Equal(132, pairs);
    }

    [Fact] // Event-dispatch-detached-input-and-change.html
    public void Detached_controls_fire_no_input_or_change()
    {
        foreach (string type in new[] { "checkbox", "radio" })
        {
            foreach (bool useClick in new[] { true, false })
            {
                MutableDocument d = EV.Doc(string.Empty);
                MutableNode input = d.CreateElement("input");
                input.SetAttribute("type", type);
                bool fired = false;
                input.AddEventListener("input", _ => fired = true);
                input.AddEventListener("change", _ => fired = true);
                if (useClick)
                {
                    input.Click();
                }
                else
                {
                    input.DispatchEvent(new MouseEvent("click"));
                }

                Assert.False(fired);
            }
        }
    }

    [Fact] // Event-dispatch-click.html
    public void Click_dispatch_rules()
    {
        MutableDocument d = EV.Doc("<input id=a type=checkbox><input id=b type=checkbox><input id=c type=checkbox>");
        MutableNode a = EV.In(d, "a"), b = EV.In(d, "b"), c = EV.In(d, "c");
        bool checkedInHandler = false;
        a.SetEventHandler("click", _ => checkedInHandler = a.HasAttribute("checked"));
        a.Click();
        Assert.True(checkedInHandler);
        checkedInHandler = true;
        b.SetEventHandler("click", _ => checkedInHandler = b.HasAttribute("checked"));
        b.DispatchEvent(new DomEvent("click", bubbles: true)); // not a MouseEvent
        Assert.False(checkedInHandler);
        Assert.False(b.HasAttribute("checked"));
        MutableNode child = d.CreateTextNode("x");
        c.AppendChild(child);
        child.DispatchEvent(new MouseEvent("click")); // does not bubble: the parent control is not an activation target
        Assert.False(c.HasAttribute("checked"));
        child.DispatchEvent(new MouseEvent("click", bubbles: true));
        Assert.True(c.HasAttribute("checked"));
    }

    [Fact] // legacy-pre-activation-behavior.window.js
    public void Phase_is_none_during_activation()
    {
        MutableDocument d = EV.Doc("<input id=r type=radio>");
        MutableNode r = EV.In(d, "r");
        var click = new MouseEvent("click");
        EventPhase? seen = null;
        r.AddEventListener("change", _ => seen = click.EventPhase);
        r.DispatchEvent(click);
        Assert.Equal(EventPhase.None, seen);
    }

    [Fact] // preventDefault-during-activation-behavior.html
    public void Cancelling_the_click_inside_the_submit_event_changes_nothing()
    {
        var submitted = new List<string>();
        MutableDocument d = EV.Doc("<form id=f><input type=submit id=b></form>");
        MutableNode form = EV.In(d, "f"), b = EV.In(d, "b");
        DomEvent? clicked = null;
        b.AddEventListener("click", e => clicked = e);
        form.AddEventListener("submit", e =>
        {
            clicked!.PreventDefault();
            e.PreventDefault();
            submitted.Add("submit");
        });
        b.Click();
        Assert.Equal(["submit"], submitted);
    }

    [Fact] // CustomEvent.html, Event-dispatch-other-document.html, Event-initEvent: events dispatch in any document
    public void Custom_events_and_srcElement()
    {
        MutableDocument d = EV.Doc("<div id=t></div>");
        MutableNode t = EV.In(d, "t");
        string? type = null;
        EventTargetRef src = default;
        t.AddEventListener("foo", e => { type = e.Type; src = e.SrcElement; }, ListenerOptions.ForCapture(true));
        var ev = new CustomEvent();
        ev.InitEvent("foo", true, true);
        t.DispatchEvent(ev);
        Assert.Equal("foo", type);
        Assert.Equal(t, src.Node);
        Assert.False(new CustomEvent("foo").Bubbles);
        Assert.Null(new CustomEvent("foo").Detail);
    }
}
