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
/// The sequential focus navigation tests of <c>shadow-dom/focus-navigation/</c> run from the vendored pages themselves: the
/// markup is parsed (templates with <c>data-mode</c> become declarative shadow roots, as the page's script converts them), the
/// <c>elements</c> list each test hands to <c>assert_focus_navigation_*</c> is the order Tab visits, and
/// <see cref="Focus.SequentialOrder"/> must produce exactly that list. Rendering is not modelled, so a slot (which is
/// <c>display: contents</c>) is never a focusable area, as in the browser.
/// </summary>
public partial class WptFocusNavigationTests
{
    private static readonly string Dir = Path.Combine(TestPaths.TestData, "wpt", "shadow", "shadow-dom", "focus-navigation");

    private sealed class NoSlotHooks : EventHostHooks
    {
        public override bool IsFocusable(MutableNode element) => element.LocalName != "slot" && Focus.IsFocusableByMarkup(element);
    }

    internal static string ConvertTemplates(string html) =>
        Regex.Replace(html, @"<template\b([^>]*)>", m =>
        {
            string a = m.Groups[1].Value;
            Match mode = Regex.Match(a, @"data-mode\s*=\s*['""]?(\w+)", RegexOptions.IgnoreCase);
            if (!mode.Success && a.Contains("shadowrootmode", StringComparison.Ordinal))
            {
                return m.Value;
            }

            string d = Regex.IsMatch(a, @"data-delegatesFocus", RegexOptions.IgnoreCase) ? " shadowrootdelegatesfocus" : string.Empty;
            return "<template shadowrootmode=" + (mode.Success ? mode.Groups[1].Value : "open") + d + ">";
        });

    internal static string Body(string file)
    {
        string html = File.ReadAllText(file);
        html = Regex.Replace(html, @"<script\b[^>]*>.*?</script>", string.Empty, RegexOptions.Singleline | RegexOptions.IgnoreCase);
        return ConvertTemplates(html);
    }

    internal static string Script(string file)
    {
        var sb = new System.Text.StringBuilder();
        foreach (Match m in Regex.Matches(File.ReadAllText(file), @"<script\b(?![^>]*\bsrc=)[^>]*>(.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            sb.Append(m.Groups[1].Value).Append('\n');
        }

        return sb.ToString();
    }

    internal static List<string> Order(MutableDocument d)
    {
        var order = new List<MutableNode>();
        Focus.SequentialOrder(d.Root, order, new NoSlotHooks());
        return order.Select(n => n.GetAttribute("id") ?? "?" + n.LocalName).ToList();
    }

    private static List<string> ParseList(string literal) =>
        Regex.Matches(Regex.Replace(literal, @"//[^\n]*", string.Empty), @"['""]([^'""]+)['""]").Select(m => m.Groups[1].Value.Split('/')[^1]).ToList();

    // Pages whose expectations need a rendered page or a keyboard driver, or whose scripts build the tree imperatively
    // (those are in WptFocusImperativeTests).
    private static readonly HashSet<string> NotRunnable =
    [
        "delegatesFocus-highlight-sibling.html",
        "focus-navigation-web-component-radio.html",
        "focus-navigation-with-delegatesFocus.html",
        "focus-negative-tabindex-at-end-of-shadow-tree.html",
        "focus-nested-slots.html",
        "focus-unassignable-slot.html",
    ];

    // Pages whose later assertions start from an element that is not in the order (Tab from a negative-tabindex element), which
    // is the sequential navigation search algorithm's DOM selection mechanism: onerender's interaction code owns that walk.
    private static readonly Dictionary<string, int> OnlyFirst = new() { ["focus-with-negative-index.html"] = 1 };

    public static IEnumerable<object[]> Pages() =>
        Directory.GetFiles(Dir, "*.html").Select(Path.GetFileName)
            .Where(f => !NotRunnable.Contains(f!) && Regex.IsMatch(File.ReadAllText(Path.Combine(Dir, f!)), "assert_focus_navigation_(bidirectional|forward|backward)\\(elements"))
            .Select(f => new object[] { f! });

    [Theory, MemberData(nameof(Pages))]
    public void Order_matches_the_page(string file)
    {
        string path = Path.Combine(Dir, file);
        MutableDocument d = MutableDocument.Parse(Body(path));
        string script = Script(path);
        var lists = new Dictionary<string, List<string>>();
        int checkedCount = 0;
        foreach (Match m in Regex.Matches(script, @"(?:(?:let|const|var)\s+)?(\w+)\s*=\s*\[([^\]]*)\]\s*;|assert_focus_navigation_(\w+)\((\w+)"))
        {
            if (m.Groups[1].Success)
            {
                lists[m.Groups[1].Value] = ParseList(m.Groups[2].Value);
                continue;
            }

            if (OnlyFirst.TryGetValue(file, out int max) && checkedCount >= max)
            {
                break;
            }

            List<string> expected = lists[m.Groups[4].Value];
            List<string> actual = Order(d);
            if (m.Groups[3].Value == "backward")
            {
                actual.Reverse();
            }

            Assert.Equal(expected, actual);
            checkedCount++;
        }

        Assert.True(checkedCount > 0, "no assertion found in " + file);
    }

    [Fact] // focus-navigation-with-delegatesFocus.html: every (mode, tabindex, delegatesFocus) case of the page
    public void Delegates_focus_page_cases()
    {
        string script = Script(Path.Combine(Dir, "focus-navigation-with-delegatesFocus.html"));
        var ids = new Dictionary<string, string> { ["inputBefore"] = "input-before", ["hostDiv"] = "host-div", ["innerInput"] = "inner-input", ["inputAfter"] = "input-after" };
        int cases = 0;
        foreach (string block in script.Split("promise_test(").Skip(1))
        {
            Match call = Regex.Match(block, @"prepareDOMTree\(sandbox,\s*'(\w+)',\s*(null|-?\d+),\s*(true|false)\)");
            Match list = Regex.Match(block, @"const elements = \[(.*?)\n  \];", RegexOptions.Singleline);
            if (!call.Success || !list.Success)
            {
                continue;
            }

            string tab = call.Groups[2].Value == "null" ? string.Empty : " tabindex=" + call.Groups[2].Value;
            string del = call.Groups[3].Value == "true" ? " shadowrootdelegatesfocus" : string.Empty;
            MutableDocument d = EV.Doc("<div id=testform><input id=input-before><div id=host-div" + tab + "><template shadowrootmode=" + call.Groups[1].Value + del +
                "><input id=inner-input></template></div><input id=input-after></div>");
            string text = Regex.Replace(list.Groups[1].Value, @"//[^\n]*", string.Empty);
            List<string> expected = text.Contains('\'', StringComparison.Ordinal)
                ? ParseList(text)
                : Regex.Matches(text, @"\[(\w+)").Select(m => ids[m.Groups[1].Value]).ToList();
            Assert.Equal(expected, Order(d));
            cases++;
        }

        Assert.Equal(16, cases);
    }

    [Fact] // focus-nested-slots.html, focus-unassignable-slot.html (Tab between elements that are in the order)
    public void Slots_without_shadow_roots_and_mixed_nested_slots()
    {
        MutableDocument d = MutableDocument.Parse(Body(Path.Combine(Dir, "focus-nested-slots.html")));
        Assert.Equal(["div1", "div2", "div3", "div4", "div5"], Order(d));
        d = MutableDocument.Parse(Body(Path.Combine(Dir, "focus-unassignable-slot.html")));
        Assert.Equal(["input1", "input2"], Order(d));
    }

    private static readonly string[] FlatOrder = ["aboveHost", "host", "aboveSlot", "slotAbove", "slottedAbove", "slotBelow", "slottedBelow", "belowSlot", "belowHost"];

    // shadow-dom/focus/resources/shadow-utils.js prepareDOM, with the variable names as ids.
    private static MutableDocument PrepareDom(bool delegatesFocus)
    {
        MutableDocument d = EV.Doc(string.Empty);
        MutableNode body = d.DocumentElement.LastChild;
        MutableNode Make(string name, string tag = "div")
        {
            MutableNode n = d.CreateElement(tag);
            n.SetAttribute("id", name);
            return n;
        }

        MutableNode aboveHost = Make("aboveHost"), host = Make("host"), belowHost = Make("belowHost");
        MutableNode slottedBelow = Make("slottedBelow"), slottedAbove = Make("slottedAbove");
        slottedBelow.SetAttribute("slot", "below");
        slottedAbove.SetAttribute("slot", "above");
        body.AppendChild(aboveHost);
        body.AppendChild(host);
        body.AppendChild(belowHost);
        host.AppendChild(slottedBelow);
        host.AppendChild(slottedAbove);
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { DelegatesFocus = delegatesFocus });
        MutableNode slotAbove = Make("slotAbove", "slot"), slotBelow = Make("slotBelow", "slot");
        slotAbove.SetAttribute("name", "above");
        slotBelow.SetAttribute("name", "below");
        root.AppendChild(Make("aboveSlot"));
        root.AppendChild(slotAbove);
        root.AppendChild(slotBelow);
        root.AppendChild(Make("belowSlot"));
        d.Commit();
        return d;
    }

    private static List<string> Names(string list) => Regex.Matches(list, @"\w+").Select(m => m.Value).ToList();

    [Fact] // shadow-dom/focus/focus-tabindex-order-shadow-*.html: the prepareDOM based pages
    public void Tabindex_order_pages_with_prepare_dom()
    {
        string dir = Path.Combine(TestPaths.TestData, "wpt", "shadow", "shadow-dom", "focus");
        int cases = 0;
        foreach (string file in Directory.GetFiles(dir, "focus-tabindex-order-*.html").Order(StringComparer.Ordinal))
        {
            string script = Script(file);
            if (!script.Contains("prepareDOM(", StringComparison.Ordinal))
            {
                continue; // varying-tabindex-2 and -3 build hosts by hand and use Tab from a forwarding listener
            }

            Match prep = Regex.Match(script, @"prepareDOM\(document\.body,\s*(true|false)\)");
            MutableDocument d = PrepareDom(prep.Groups[1].Value == "true");
            foreach (string stmt in script.Split(';'))
            {
                string t = Regex.Replace(stmt, @"//[^\n]*", string.Empty).Trim();
                Match m;
                if ((m = Regex.Match(t, @"^setTabIndex\((elementsInFlatTreeOrder|\[[^\]]*\]),\s*(-?\d+)\)")).Success)
                {
                    foreach (string n in m.Groups[1].Value == "elementsInFlatTreeOrder" ? [.. FlatOrder] : Names(m.Groups[1].Value))
                    {
                        EV.In(d, n).SetAttribute("tabindex", m.Groups[2].Value);
                    }
                }
                else if ((m = Regex.Match(t, @"^removeTabIndex\((\[[^\]]*\])\)")).Success)
                {
                    foreach (string n in Names(m.Groups[1].Value))
                    {
                        EV.In(d, n).RemoveAttribute("tabindex");
                    }
                }
                else if ((m = Regex.Match(t, @"(\w+)\.tabIndex = (-?\d+)$")).Success)
                {
                    EV.In(d, m.Groups[1].Value).SetAttribute("tabindex", m.Groups[2].Value);
                }
                else if ((m = Regex.Match(t, @"assertFocusOrder\((.*)\)\s*\}?", RegexOptions.Singleline)).Success)
                {
                    string expr = m.Groups[1].Value;
                    List<string> expected;
                    if (expr.StartsWith("elementsInFlatTreeOrder.filter", StringComparison.Ordinal))
                    {
                        var excluded = Regex.Matches(expr, @"el !== (\w+)").Select(x => x.Groups[1].Value).ToHashSet();
                        expected = FlatOrder.Where(n => !excluded.Contains(n)).ToList();
                    }
                    else
                    {
                        expected = Names(expr.Substring(0, expr.IndexOf(']', StringComparison.Ordinal)));
                    }

                    Assert.True(expected.SequenceEqual(Order(d)), Path.GetFileName(file) + ": expected " + string.Join(",", expected) + " got " + string.Join(",", Order(d)));
                    cases++;
                }
            }
        }

        Assert.Equal(12, cases);
    }

    private static List<string?> Walk(MutableDocument d, string startId, bool forward, int steps)
    {
        var seen = new List<string?>();
        MutableNode cur = EV.In(d, startId);
        for (int i = 0; i < steps; i++)
        {
            cur = Focus.NextSequential(d.Root, cur, forward, new NoSlotHooks());
            seen.Add(cur.IsNull ? null : cur.GetAttribute("id"));
            if (cur.IsNull)
            {
                break;
            }
        }

        return seen;
    }

    [Fact] // focus-with-negative-index.html, second test: Tab and Shift+Tab from elements that are not in the order
    public void Navigation_from_elements_outside_the_order_negative_index()
    {
        MutableDocument d = MutableDocument.Parse(Body(Path.Combine(Dir, "focus-with-negative-index.html")));
        Assert.Equal(["ignored-input-in-shadow-host2", "j6"], Walk(d, "ignored-input-in-shadow-host1", true, 2));
        Assert.Equal(["ignored-input-in-shadow-host1", "k0"], Walk(d, "ignored-input-in-shadow-host2", false, 2));
    }

    [Fact] // focus-negative-tabindex-at-end-of-shadow-tree.html
    public void Tab_leaves_the_shadow_tree_from_a_negative_tabindex_end()
    {
        MutableDocument d = MutableDocument.Parse(Body(Path.Combine(Dir, "focus-negative-tabindex-at-end-of-shadow-tree.html")));
        Assert.Equal(["after"], Walk(d, "last", true, 1));
        Assert.Equal(["before"], Walk(d, "first", false, 1));
    }

    [Fact] // shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex-2.html and -3.html
    public void Tab_from_inside_a_negative_tabindex_host()
    {
        MutableDocument d = EV.Doc(
            "<div id=host1><template shadowrootmode=open><input id=in1></template></div><div id=forwarder tabindex=0></div>" +
            "<div id=host2 tabindex=-1><template shadowrootmode=open><input id=in2></template></div><div id=host3><template shadowrootmode=open><input id=in3></template></div>");
        Assert.Equal(["forwarder"], Walk(d, "in1", true, 1));
        Assert.Equal(["in3"], Walk(d, "in2", true, 1));
        d = EV.Doc(
            "<div id=host1><template shadowrootmode=open><input id=in1></template></div><div id=forwarder tabindex=0></div>" +
            "<div id=host2 tabindex=-1><template shadowrootmode=open>" +
            "<div id=h21><template shadowrootmode=open><input id=in21></template></div>" +
            "<div id=h22 tabindex=-1><template shadowrootmode=open><input id=in22></template></div>" +
            "<div id=h23><template shadowrootmode=open><input id=in23></template></div></template></div>");
        Assert.Equal(["forwarder"], Walk(d, "in1", true, 1));
        Assert.Equal(["in23"], Walk(d, "in22", true, 1));
    }

    [Fact] // focus-reverse-unassignable-slot.html (the order has both inputs, so Shift+Tab from the second reaches the first)
    public void Reverse_in_slots_without_a_shadow_root()
    {
        MutableDocument d = MutableDocument.Parse(Body(Path.Combine(Dir, "focus-reverse-unassignable-slot.html")));
        Assert.Equal(["input1", "input2"], Order(d));
        Assert.Equal(["input1"], Walk(d, "input2", false, 1));
    }

    [Fact] // focus-navigation-web-component-radio.html, with declarative shadow roots in place of the custom element
    public void Delegating_hosts_are_visited_through_their_inner_focusable()
    {
        const string Shadow = "<template shadowrootmode=open shadowrootdelegatesfocus><span tabindex=0>o</span><slot></slot></template>";
        MutableDocument d = EV.Doc("<div tabindex=0 id=start>OUT</div><form><div id=A>" + Shadow + "A</div><div id=B>" + Shadow + "B</div></form>" +
            "<form><div id=C>" + Shadow + "C</div><div id=D>" + Shadow + "D</div></form><div tabindex=0 id=end>OUT</div>");
        var order = new List<MutableNode>();
        Focus.SequentialOrder(d.Root, order);
        // Each host is represented by its delegate: the span inside its shadow root, whose host is the id Tab reports.
        Assert.Equal(["start", "A", "B", "C", "D", "end"], order.Select(n => n.IsShadowRoot || !n.Parent.IsNull && n.Parent.IsShadowRoot ? n.Parent.Host.GetAttribute("id")! : n.GetAttribute("id")!));
    }
}
