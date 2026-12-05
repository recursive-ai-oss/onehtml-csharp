using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>
/// Translations of the focus pages in <c>shadow-dom/focus/</c> that are about focus targets and delegation rather than pixels:
/// <c>focus-method-delegatesFocus</c> runs from the vendored page, the others are written out. Pages that need hit testing,
/// scroll, selection or <c>:focus</c> styling belong to the renderer and are listed in <c>docs/events.md</c>.
/// </summary>
public class WptFocusBehaviourTests
{
    private sealed class NoSlotHooks : EventHostHooks
    {
        public override bool IsFocusable(MutableNode element) => element.LocalName != "slot" && Focus.IsFocusableByMarkup(element);
    }

    private static readonly EventHostHooks Hooks = new NoSlotHooks();

    private static MutableNode El(MutableDocument d, string id) => EV.In(d, id);

    private static string? Active(MutableNode scope) => Focus.ActiveElement(scope) is { IsNull: false } n ? n.GetAttribute("id") : null;

    private static bool Focus_(MutableNode n) => Focus.FocusElement(n, FocusTrigger.Other, 0, Hooks);

    private static MutableDocument Page(string body)
    {
        MutableDocument d = EV.Doc(body);
        d.EventHooks = Hooks;
        return d;
    }

    private static readonly string[] MethodFlat = ["host", "aboveSlots", "firstSlot", "slottedToFirstSlot", "secondSlot", "slottedToSecondSlot", "belowSlots", "outside"];

    [Fact] // focus-method-delegatesFocus.html, every test() before createNestedHosts
    public void Focus_method_on_a_delegating_host_page_cases()
    {
        string file = Path.Combine(TestPaths.TestData, "wpt", "shadow", "shadow-dom", "focus", "focus-method-delegatesFocus.html");
        string script = WptFocusNavigationTests.Script(file);
        script = script.Substring(0, script.IndexOf("function createNestedHosts", StringComparison.Ordinal));
        int cases = 0;
        foreach (string block in script.Split("test(() => {").Skip(1))
        {
            MutableDocument d = Page("<div id=host><div id=slottedToSecondSlot slot=secondSlot>a</div><div id=slottedToFirstSlot slot=firstSlot>b</div>" +
                "<template shadowrootmode=open shadowrootdelegatesfocus><div id=aboveSlots>c</div><slot id=firstSlot name=firstSlot></slot><slot id=secondSlot name=secondSlot></slot><div id=belowSlots>d</div></template></div><div id=outside>e</div>");
            MutableNode root = EV.RootOf(d, "host");
            foreach (string raw in block.Split(';'))
            {
                string t = Regex.Replace(raw, @"//[^\n]*", string.Empty).Trim();
                Match m;
                if ((m = Regex.Match(t, @"setAllTabIndex\((-?\d+)\)$")).Success)
                {
                    foreach (string id in MethodFlat)
                    {
                        El(d, id).SetAttribute("tabindex", m.Groups[1].Value);
                    }
                }
                else if ((m = Regex.Match(t, @"setTabIndex\(\[([^\]]*)\],\s*(-?\d+)\)$")).Success)
                {
                    foreach (Match n in Regex.Matches(m.Groups[1].Value, @"\w+"))
                    {
                        El(d, n.Value).SetAttribute("tabindex", m.Groups[2].Value);
                    }
                }
                else if (t.EndsWith("removeAllTabIndex()", StringComparison.Ordinal) && !t.Contains("function", StringComparison.Ordinal))
                {
                    foreach (string id in MethodFlat)
                    {
                        El(d, id).RemoveAttribute("tabindex");
                    }
                }
                else if ((m = Regex.Match(t, @"^(\w+)\.focus\(\)$")).Success)
                {
                    Focus_(El(d, m.Groups[1].Value));
                }
                else if ((m = Regex.Match(t, @"assert_equals\(shadowRoot\.activeElement,\s*(\w+)\)")).Success)
                {
                    Assert.Equal(m.Groups[1].Value == "null" ? null : m.Groups[1].Value, Active(root));
                    cases++;
                }
                else if ((m = Regex.Match(t, @"assert_equals\(document\.activeElement,\s*([\w.]+)\)")).Success)
                {
                    Assert.Equal(m.Groups[1].Value == "document.body" ? null : m.Groups[1].Value, Active(d.Root));
                }
            }
        }

        Assert.Equal(12, cases);
    }

    [Fact] // focus-method-delegatesFocus.html: nested hosts and slotted focusable children
    public void Focus_method_nested_hosts()
    {
        foreach (bool innerDelegates in new[] { false, true })
        {
            string del = innerDelegates ? " shadowrootdelegatesfocus" : string.Empty;
            MutableDocument d = Page("<div id=oh><input id=olc><template shadowrootmode=closed shadowrootdelegatesfocus><span id=ih><template shadowrootmode=closed" + del + "><input id=isc></template></span><input id=osc></template></div>");
            Assert.True(Focus_(El(d, "oh")));
            Assert.Equal("oh", Active(d.Root));
            Assert.Equal(innerDelegates ? "ih" : "osc", Active(EV.RootOf(d, "oh")));
            if (innerDelegates)
            {
                Assert.Equal("isc", Active(EV.RootOf(d, "ih")));
            }
        }

        MutableDocument s = Page("<div id=h><div><input></div><template shadowrootmode=open shadowrootdelegatesfocus><slot></slot><input id=first></template></div>");
        Focus_(El(s, "h"));
        Assert.Equal("first", Active(EV.RootOf(s, "h")));
    }

    [Fact] // focus-method-with-delegatesFocus.html (the custom elements are replaced by their declarative shadow roots)
    public void Focus_method_with_delegates_focus()
    {
        const string Tpl = "<ul><li tabindex=0 id=one>One</li><li tabindex=0 id=two>Two</li><li id=three>Three</li></ul>";
        const string Plain = "<ul><li id=one>One</li><li id=two>Two</li><li id=three>Three</li></ul>";
        MutableDocument d = Page(
            "<input id=input0><div id=x0><template shadowrootmode=open>" + Tpl + "</template></div>" +
            "<div id=x1 tabindex=0><template shadowrootmode=open>" + Tpl + "</template></div>" +
            "<div id=x2 tabindex=0><template shadowrootmode=open shadowrootdelegatesfocus>" + Tpl + "</template></div>" +
            "<div id=x3><template shadowrootmode=open>" + Plain + "</template></div>" +
            "<div id=x4 tabindex=0><template shadowrootmode=open>" + Plain + "</template></div>" +
            "<div id=x5 tabindex=0><template shadowrootmode=open shadowrootdelegatesfocus>" + Plain + "</template></div>");
        MutableNode In(string host, string id)
        {
            WorkingSnapshot s = d.Snapshot();
            return s.ToMutable(s.ToNode(El(d, host)).ShadowRoot.QuerySelector("#" + id));
        }

        Focus_(El(d, "x0"));
        Assert.Null(Active(d.Root));
        Focus_(El(d, "x1"));
        Assert.Equal("x1", Active(d.Root));
        Assert.Null(Active(EV.RootOf(d, "x1")));
        Focus_(El(d, "x2"));
        Assert.Equal("x2", Active(d.Root));
        Assert.Equal("one", Active(EV.RootOf(d, "x2")));
        Focus_(In("x2", "two"));
        Assert.Equal("two", Active(EV.RootOf(d, "x2")));
        Focus_(El(d, "x2"));
        Assert.Equal("two", Active(EV.RootOf(d, "x2")));
        Focus_(El(d, "input0"));
        Focus_(In("x1", "three"));
        Focus_(In("x2", "three"));
        Assert.Equal("input0", Active(d.Root));
        Focus_(El(d, "x3"));
        Assert.Equal("input0", Active(d.Root));
        Focus_(El(d, "x4"));
        Assert.Equal("x4", Active(d.Root));
        Focus_(El(d, "x5"));
        Assert.Equal("x4", Active(d.Root));
    }

    [Fact] // DocumentOrShadowRoot-activeElement.html
    public void Active_element_per_tree_scope()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open><div id=inShadow tabindex=0></div><div id=nest><template shadowrootmode=open><div id=deep tabindex=0></div></template></div></template><div id=slotted tabindex=0></div></div>" +
            "<div id=neighbor><template shadowrootmode=open></template></div><div id=plain tabindex=0></div>");
        MutableNode root = EV.RootOf(d, "host"), nested = EV.RootOf(d, "nest"), neighbor = EV.RootOf(d, "neighbor");
        Focus_(El(d, "inShadow"));
        Assert.Equal("host", Active(d.Root));
        Assert.Equal("inShadow", Active(root));
        Assert.Null(Active(neighbor));
        Assert.Null(Active(nested));
        Focus_(El(d, "plain"));
        Assert.Equal("plain", Active(d.Root));
        Assert.Null(Active(root));
        Focus_(El(d, "slotted"));
        Assert.Equal("slotted", Active(d.Root));
        Assert.Null(Active(root));
        Focus_(El(d, "deep"));
        Assert.Equal("host", Active(d.Root));
        Assert.Equal("nest", Active(root));
        Assert.Equal("deep", Active(nested));
    }

    [Fact] // ShadowRoot-delegatesFocus.html
    public void Delegates_focus_init_values()
    {
        MutableDocument d = Page("<div id=a></div><div id=b></div><div id=c></div>");
        Assert.False(El(d, "a").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)).DelegatesFocus);
        Assert.False(El(d, "b").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { DelegatesFocus = false }).DelegatesFocus);
        Assert.True(El(d, "c").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { DelegatesFocus = true }).DelegatesFocus);
    }

    [Fact] // blur-on-shadow-host-delegatesFocus.html
    public void Blur_on_a_delegating_host()
    {
        MutableDocument d = Page("<div id=host><input id=slotted><template shadowrootmode=open shadowrootdelegatesfocus><input id=inner><slot></slot></template></div>");
        MutableNode host = El(d, "host");
        Focus_(host);
        Assert.Equal("host", Active(d.Root));
        Assert.Equal("inner", Active(EV.RootOf(d, "host")));
        Focus.Unfocus(host, 0, Hooks);
        Assert.Null(Active(d.Root));
        Assert.Null(Active(EV.RootOf(d, "host")));
        Focus_(El(d, "slotted"));
        Assert.Equal("slotted", Active(d.Root));
        Focus.Unfocus(host, 0, Hooks);
        Assert.Equal("slotted", Active(d.Root));
    }

    [Fact] // delegatesFocus-tabindex-change.html
    public void Changing_the_host_tabindex_keeps_the_focus()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open shadowrootdelegatesfocus><input id=i></template></div>");
        Focus_(El(d, "host"));
        Assert.Equal("host", Active(d.Root));
        El(d, "host").SetAttribute("tabindex", "0");
        Assert.Equal("host", Active(d.Root));
        Assert.Equal("i", Active(EV.RootOf(d, "host")));
    }

    private static MutableDocument AutofocusTree(string outer, string innerHostExtra, string inner, string after)
    {
        return Page("<div id=host><template shadowrootmode=open shadowrootdelegatesfocus>" + outer +
            "<div id=innerHost><template shadowrootmode=open" + innerHostExtra + ">" + inner + "</template></div>" + after + "</template></div>");
    }

    [Fact] // focus-autofocus.html
    public void Autofocus_decides_the_delegate()
    {
        // 1. the second outer div has autofocus.
        MutableDocument d = AutofocusTree("<div id=f tabindex=0></div>", string.Empty, "<div id=i1 tabindex=0></div><div id=i2 tabindex=0></div>", "<div id=s tabindex=0 autofocus></div>");
        Focus_(El(d, "host"));
        Assert.Equal("host", Active(d.Root));
        Assert.Equal("s", Active(EV.RootOf(d, "host")));

        // 2. autofocus inside an inner host that does not delegate is not found.
        d = AutofocusTree("<div id=f></div>", string.Empty, "<div id=i1 tabindex=0></div><div id=i2 tabindex=0 autofocus></div>", "<div id=s></div>");
        Focus_(El(d, "host"));
        Assert.Null(Active(d.Root));
        Assert.Null(Active(EV.RootOf(d, "host")));

        // 3. the inner host delegates, so the autofocus element in it is found.
        d = AutofocusTree("<div id=f></div>", " shadowrootdelegatesfocus", "<div id=i1 tabindex=0></div><div id=i2 tabindex=0 autofocus></div>", "<div id=s></div>");
        Focus_(El(d, "host"));
        Assert.Equal("host", Active(d.Root));
        Assert.Equal("innerHost", Active(EV.RootOf(d, "host")));
        Assert.Equal("i2", Active(EV.RootOf(d, "innerHost")));

        // 4. slotted autofocus elements are not descendants of the root.
        d = Page("<div id=host><div id=sa tabindex=0 autofocus></div><template shadowrootmode=open shadowrootdelegatesfocus><slot></slot><div id=f tabindex=0></div></template></div>");
        Focus_(El(d, "host"));
        Assert.Equal("f", Active(EV.RootOf(d, "host")));

        // 5. a nested div with autofocus, in tree order.
        d = Page("<div id=host><template shadowrootmode=open shadowrootdelegatesfocus><div id=f><div id=n1 tabindex=0><div id=n2 tabindex=0><div id=n3 tabindex=0 autofocus></div></div></div></div>" +
            "<div id=s tabindex=0 autofocus></div></template></div>");
        Focus_(El(d, "host"));
        Assert.Equal("n3", Active(EV.RootOf(d, "host"))); // autofocus candidates come in tree order
    }

    [Fact] // focus-preserved-on-slot-reorder.html: moving the slot wrapper fires no blur and keeps the focus
    public void Focus_survives_a_slot_wrapper_reorder()
    {
        MutableDocument d = Page("<div id=host><div slot=b><input id=input></div><template shadowrootmode=open><div id=rowA>A</div><div id=rowB><slot name=b></slot></div></template></div>");
        MutableNode input = El(d, "input");
        Assert.True(Focus_(input));
        bool blurred = false;
        input.AddEventListener("blur", _ => blurred = true);
        MutableNode root = EV.RootOf(d, "host");
        root.InsertBefore(El(d, "rowB"), El(d, "rowA"));
        Assert.Equal("input", Active(d.Root));
        Assert.False(blurred);
    }

    [Fact] // click-focus-delegatesFocus-click.html: click() does not move focus; click-focus-delegatesFocus-tabindex-varies: the delegate for a click
    public void Click_does_not_focus_and_the_click_delegate()
    {
        MutableDocument d = Page("<div id=host tabindex=0><div id=slotted tabindex=0>s</div><template shadowrootmode=open shadowrootdelegatesfocus><div id=aboveSlot tabindex=0></div><slot id=slot tabindex=0></slot></template></div><div id=outside tabindex=0></div>");
        El(d, "host").Click();
        Assert.Null(Active(d.Root));
        El(d, "slotted").Click();
        Assert.Null(Active(d.Root));

        d = Page("<div id=host><div id=slotted tabindex=1></div><template shadowrootmode=open shadowrootdelegatesfocus><div id=spacer></div><div id=aboveSlot tabindex=2></div><slot id=slot tabindex=1></slot></template></div><div id=outside></div>");
        Assert.Equal("aboveSlot", Focus.FocusDelegate(El(d, "host"), FocusTrigger.Click, Hooks).GetAttribute("id"));
    }

    [Fact] // focus-within-shadow.html: clearing the light DOM does not clear a focus inside the shadow root
    public void Focus_inside_the_root_survives_light_dom_changes()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open><button id=b><slot></slot></button></template><span>Content</span></div>");
        Assert.True(Focus_(El(d, "b")));
        Assert.Equal("host", Active(d.Root));
        El(d, "host").SetTextContent("New Content");
        Assert.Equal("host", Active(d.Root));
    }

    [Fact] // click-focus-delegatesFocus-tabindex-zero.html: the delegate for a click skips the spacer without a tabindex
    public void Click_delegate_with_all_tabindex_zero_except_the_spacer()
    {
        MutableDocument d = Page("<div id=host tabindex=0><div id=slotted tabindex=0></div><template shadowrootmode=open shadowrootdelegatesfocus><div id=spacer></div><div id=aboveSlot tabindex=0></div><slot id=slot tabindex=0></slot></template></div><div id=outside tabindex=0></div>");
        Assert.Equal("aboveSlot", Focus.FocusDelegate(El(d, "host"), FocusTrigger.Click, Hooks).GetAttribute("id"));
        Assert.True(Focus_(El(d, "host")));
        Assert.Equal("aboveSlot", Active(EV.RootOf(d, "host")));
    }
}
