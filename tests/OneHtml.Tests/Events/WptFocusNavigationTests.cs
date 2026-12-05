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
}
