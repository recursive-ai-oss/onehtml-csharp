using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A mutable page whose styles are computed fresh for every read, over shadow trees: the translated scripts of the web-platform CSS Shadow tests.</summary>
internal sealed class ShadowPage
{
    public ShadowPage(string html = "<!doctype html><body></body>") => D = MutableDocument.Parse(html);

    public MutableDocument D { get; }

    public StyleSourceOptions Options { get; set; } = new();

    public MutableNode El(string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(D.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }

            if (n.IsShadowHost)
            {
                stack.Push(n.ShadowRoot);
            }
        }

        throw new InvalidOperationException("no element #" + id);
    }

    public MutableNode Make(string tag, params (string Name, string Value)[] attrs)
    {
        MutableNode e = D.CreateElement(tag);
        foreach ((string n, string v) in attrs)
        {
            e.SetAttribute(n, v);
        }

        return e;
    }

    public MutableNode Attach(MutableNode host, string html, ShadowRootMode mode = ShadowRootMode.Open, bool manual = false)
    {
        Assert.Same(D, host.Document);
        MutableNode root = host.AttachShadow(new ShadowRootInit(mode) { SlotAssignment = manual ? SlotAssignmentMode.Manual : SlotAssignmentMode.Named });
        root.SetInnerHtml(html);
        return root;
    }

    public (Document Doc, DocumentStyles Styles, WorkingSnapshot Snap) Compute(StyleContext? context = null)
    {
        D.Commit();
        WorkingSnapshot snap = D.Snapshot();
        DocumentStyles st = DocumentStyles.Create(snap.Document, context, D.CreateStyleSourceOptions(snap, Options));
        return (snap.Document, st, snap);
    }

    public string Prop(MutableNode n, string property, PseudoElementKind? pseudo = null)
    {
        (Document doc, DocumentStyles st, WorkingSnapshot snap) = Compute();
        Node node = snap.ToNode(n);
        ComputedStyle? s = pseudo is { } k ? st.GetPseudoStyle(node, k) : st.GetStyle(node);
        return s is null ? string.Empty : Norm(s.GetPropertyValue(property));
    }

    public string Prop(string id, string property, PseudoElementKind? pseudo = null) => Prop(El(id), property, pseudo);

    public static string Norm(string v)
    {
        string raw = v.Trim();
        string t = raw.ToLowerInvariant();
        switch (t)
        {
            case "red": return "rgb(255, 0, 0)";
            case "green": return "rgb(0, 128, 0)";
            case "blue": return "rgb(0, 0, 255)";
            case "lime": return "rgb(0, 255, 0)";
            case "black": return "rgb(0, 0, 0)";
            case "yellow": return "rgb(255, 255, 0)";
            case "white": return "rgb(255, 255, 255)";
            case "purple": return "rgb(128, 0, 128)";
            case "transparent": return "rgba(0, 0, 0, 0)";
        }

        Match hex = Regex.Match(t, "^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$");
        if (hex.Success)
        {
            return $"rgb({Convert.ToInt32(hex.Groups[1].Value, 16)}, {Convert.ToInt32(hex.Groups[2].Value, 16)}, {Convert.ToInt32(hex.Groups[3].Value, 16)})";
        }

        Match m = Regex.Match(t, @"^rgb\(\s*(\d+)[\s,]+(\d+)[\s,]+(\d+)\s*\)$");
        return m.Success ? $"rgb({m.Groups[1].Value}, {m.Groups[2].Value}, {m.Groups[3].Value})" : raw;
    }

    public const string Red = "rgb(255, 0, 0)";
    public const string Green = "rgb(0, 128, 0)";
    public const string Blue = "rgb(0, 0, 255)";
    public const string Lime = "rgb(0, 255, 0)";
}

public class ShadowCascadeWptTests
{
    private const string Body = "<!doctype html><body id=body><div id=host></div></body>";

    [Fact]
    public void Css_scoping_shadow_dynamic_remove_style_detached()
    {
        var p = new ShadowPage(Body);
        MutableNode host = p.El("host");
        MutableNode root = p.Attach(host, "<style>div{color:red}</style><div id=in></div>");
        Assert.Equal(ShadowPage.Red, p.Prop("in", "color"));
        host.Remove();
        root.Children.First(c => c.LocalName == "style").Remove();
        p.El("body").AppendChild(host);
        Assert.NotEqual(ShadowPage.Red, p.Prop("in", "color"));
    }

    [Fact]
    public void Host_context_and_host_in_host_and_featureless_never_match()
    {
        foreach (string css in new[] { ":host-context(:host){--x:FAIL}", ":host(:host){--x:FAIL}", "div{--x:FAIL}" })
        {
            Document doc = Document.Parse("<!doctype html><div id=host><template shadowrootmode=open><style>" + css + "</style></template></div>");
            DocumentStyles st = DocumentStyles.Create(doc);
            Assert.Equal(string.Empty, st.GetStyle(doc.GetElementById("host")).GetPropertyValue("--x"));
        }
    }

    [Fact]
    public void Host_dom_001_matches_from_outside_and_inside()
    {
        var p = new ShadowPage(Body);
        MutableNode host = p.El("host");
        MutableNode root = p.Attach(host, "<div></div>");
        (Document doc, _, WorkingSnapshot snap) = p.Compute();
        Node h = snap.ToNode(host);
        Node r = snap.ToNode(root);
        Assert.False(h.Matches(SelectorList.Parse(":host")));
        // Matching ":host div" from inside the tree: the host stands above the root, so the plain DOM API sees no host.
        Assert.True(r.FirstElementChild.IsElement);
        Assert.Empty(r.QuerySelectorAll(":host div"));
        _ = doc;
    }

    [Fact]
    public void Host_descendant_and_functional_descendant_invalidation()
    {
        var p = new ShadowPage("<!doctype html><div id=host><div id=slotted></div></div>");
        MutableNode host = p.El("host");
        p.Attach(host, "<style>:host ::slotted(div){width:100px;height:100px;background:red} :host ::slotted(.foo){background:green}</style><slot></slot>");
        Assert.Equal(ShadowPage.Red, p.Prop("slotted", "background-color"));
        host.FirstChild.AddClass("foo");
        Assert.Equal(ShadowPage.Green, p.Prop("slotted", "background-color"));

        var q = new ShadowPage("<!doctype html><div id=host><div id=slotted></div></div>");
        MutableNode h2 = q.El("host");
        q.Attach(h2, "<style>:host ::slotted(div){width:100px;height:100px;background:red} :host(.foo) ::slotted(div){background:green}</style><slot></slot>");
        Assert.Equal(ShadowPage.Red, q.Prop("slotted", "background-color"));
        h2.AddClass("foo");
        Assert.Equal(ShadowPage.Green, q.Prop("slotted", "background-color"));
    }

    [Fact]
    public void Host_part_001_to_003_and_nesting()
    {
        var p = new ShadowPage(Body);
        MutableNode host = p.El("host");
        p.Attach(host, "<style>:host::part(mypart){color:lime} :host(.tweak)::part(mypart){color:blue}</style><div id=part part=mypart></div>");
        Assert.Equal(ShadowPage.Lime, p.Prop("part", "color"));
        host.AddClass("tweak");
        Assert.Equal(ShadowPage.Blue, p.Prop("part", "color"));

        var q = new ShadowPage(Body);
        q.Attach(q.El("host"), "<style>div[part=\"part-name\"]{color:red} :host::part(part-name){color:lime;background-color:red} div[part=\"part-name\"]{background-color:green}</style><div id=d part=part-name></div>");
        Assert.Equal(ShadowPage.Lime, q.Prop("d", "color"));
        Assert.Equal(ShadowPage.Green, q.Prop("d", "background-color"));

        Document doc = Document.Parse("<!doctype html><div id=outer><template shadowrootmode=open><style>:host::part(x){color:red}</style><div id=inner><template shadowrootmode=open><style>p{color:green}</style><p id=p part=x>t</p></template></div></template></div>");
        Node pe = doc.GetElementById("outer").ShadowRoot.GetElementById("inner").ShadowRoot.GetElementById("p");
        Assert.Equal("green", DocumentStyles.Create(doc).GetStyle(pe).GetPropertyValue("color"));

        var n = new ShadowPage(Body);
        n.Attach(n.El("host"), "<style>:host{&::part(mypart){color:lime}}</style><div id=d part=mypart>t</div>");
        Assert.Equal(ShadowPage.Lime, n.Prop("d", "color"));
    }

    [Fact]
    public void Part_both_with_exportparts_and_multiple_names_and_style_sharing()
    {
        var p = new ShadowPage("<!doctype html><style>::part(bar){color:green} ::part(baz){background:lime}</style><div id=foo></div>");
        MutableNode outer = p.Make("div", ("id", "outer"), ("part", "bar"), ("exportparts", "baz"));
        p.Attach(p.El("foo"), "").AppendChild(outer);
        p.Attach(outer, "<div id=inner part=baz>x</div>");
        Assert.Equal(ShadowPage.Green, p.Prop("outer", "color"));
        Assert.Equal(ShadowPage.Lime, p.Prop("inner", "background-color"));

        var q = new ShadowPage("<!doctype html><style>::part(inner-part){color:red;background:blue} ::part(inner-part-alias){color:green} .change-1::part(inner-part){background:green} .change-2::part(inner-part-alias){color:blue}</style><div id=outer></div>");
        MutableNode div = q.Make("div", ("exportparts", "inner-part, inner-part: inner-part-alias"));
        q.Attach(q.El("outer"), "").AppendChild(div);
        q.Attach(div, "<div id=ip part=inner-part></div>");
        Assert.Equal(ShadowPage.Green, q.Prop("ip", "color"));
        Assert.Equal(ShadowPage.Blue, q.Prop("ip", "background-color"));
        q.El("outer").AddClass("change-1");
        Assert.Equal(ShadowPage.Green, q.Prop("ip", "background-color"));
        q.El("outer").AddClass("change-2");
        Assert.Equal(ShadowPage.Blue, q.Prop("ip", "color"));
        Assert.Equal(ShadowPage.Green, q.Prop("ip", "background-color"));

        var s = new ShadowPage("<!doctype html><style>::part(part1){color:green}</style><div id=host></div>");
        s.Attach(s.El("host"), "<div></div><div id=pt part=part1></div>");
        Assert.Equal(ShadowPage.Green, s.Prop("pt", "color"));
    }

    [Fact]
    public void Part_multiple_scopes_with_before_in_place_of_file_selector_button()
    {
        var p = new ShadowPage("<!doctype html><style>::part(e1)::before{border-top-width:7px} ::part(p1)::before{border-top-color:red}</style><div id=outerhost></div>");
        MutableNode oh = p.El("outerhost");
        p.Attach(oh, "<style>::part(e1)::before{border-right-width:6px} ::part(p1)::before{border-right-color:lime;content:'x'} ::before{border-right-style:dotted}</style><div id=innerhost exportparts='p1:e1'></div>");
        MutableNode ih = p.El("innerhost");
        p.Attach(ih, "<style>::part(e1)::before{border-bottom-width:5px} ::part(p1)::before{border-bottom-color:red} ::before{border:3px double black;content:'y'}</style><div id=target part=p1></div>");
        MutableNode target = p.El("target");
        // The document sees the exported name e1 (and not p1); the middle scope sees p1 itself (and not e1); the inner scope's own sheet has no host to look into.
        Assert.Equal("7px", p.Prop(target, "border-top-width", PseudoElementKind.Before));
        Assert.Equal("rgb(0, 0, 0)", p.Prop(target, "border-top-color", PseudoElementKind.Before));
        Assert.Equal("3px", p.Prop(target, "border-right-width", PseudoElementKind.Before));
        Assert.Equal(ShadowPage.Lime, p.Prop(target, "border-right-color", PseudoElementKind.Before));
        Assert.Equal("rgb(0, 0, 0)", p.Prop(target, "border-bottom-color", PseudoElementKind.Before));
        Assert.Equal("double", p.Prop(target, "border-top-style", PseudoElementKind.Before));
    }

    [Fact]
    public void Scope_pseudo_does_not_match_in_a_root_and_the_host_is_removed_cleanly()
    {
        var p = new ShadowPage(Body);
        p.Attach(p.El("host"), "<style>div{background-color:green} :scope div{background-color:red} :scope > div{background-color:red}</style><div id=d>Test</div>");
        Assert.Equal(ShadowPage.Green, p.Prop("d", "background-color"));

        var q = new ShadowPage("<!doctype html><body><div id=host style='color:green'></div></body>");
        q.Attach(q.El("host"), "<style>:host{color:red !important}</style>");
        Assert.Equal(ShadowPage.Red, q.Prop("host", "color"));
        q.El("host").ShadowRoot.Children.First(c => c.LocalName == "style").Remove();
        Assert.Equal(ShadowPage.Green, q.Prop("host", "color"));
    }

    [Fact]
    public void Shadow_shared_style_cache_and_reassign_dynamic_003()
    {
        var p = new ShadowPage("<!doctype html><div id=host-1></div><div id=host-2></div>");
        const string Common = "<style>:host{background-color:red !important}</style>";
        p.Attach(p.El("host-1"), Common);
        Assert.Equal(ShadowPage.Red, p.Prop("host-1", "background-color"));
        MutableNode root = p.Attach(p.El("host-2"), Common);
        Assert.Equal(ShadowPage.Red, p.Prop("host-2", "background-color"));
        root.SetInnerHtml("<style>:host{background-color:lime;width:100px;height:100px}</style>");
        Assert.Equal(ShadowPage.Lime, p.Prop("host-2", "background-color"));

        var q = new ShadowPage("<!doctype html><div id=host><div id=slotted>x</div></div>");
        MutableNode r2 = q.Attach(q.El("host"), "<slot name=\"nomatch\" style=\"color:green\"></slot><slot style=\"color:red\"></slot>");
        Assert.Equal(ShadowPage.Red, q.Prop("slotted", "color"));
        r2.Children.First(c => c.LocalName == "slot").RemoveAttribute("name");
        Assert.Equal(ShadowPage.Green, q.Prop("slotted", "color"));
    }

    [Fact]
    public void Slot_non_html_display_and_slotted_matches_link_and_slot_exclusion()
    {
        Document doc = Document.Parse("<!doctype html><body><svg><slot id=s></slot></svg></body>");
        string display = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("s")).GetPropertyValue("display");
        Assert.True(display is not ("contents" or "none"), display);

        Assert.False(Document.Parse("<!doctype html><div id=slotted></div>").GetElementById("slotted").Matches(SelectorList.Parse("::slotted(div)")));

        var p = new ShadowPage("<!doctype html><div id=host><a id=a href='#notvisited'>x</a></div>");
        p.Attach(p.El("host"), "<style>::slotted(:link){color:green} ::slotted(:visited){color:red}</style><slot></slot>");
        Assert.Equal(ShadowPage.Green, p.Prop("a", "color"));

        var q = new ShadowPage("<!doctype html><div id=host style=\"color:green\">text</div>");
        MutableNode r = q.Attach(q.El("host"), "<div id=ih><slot id=slot></slot></div>");
        MutableNode ih = r.Children.First(c => c.LocalName == "div");
        MutableNode ir = ih.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        ir.SetInnerHtml("<style>::slotted(#slot){color:red}</style><slot></slot>");
        Assert.Equal(ShadowPage.Green, q.Prop("slot", "color"));
    }

    [Fact]
    public void Slotted_invalidation_and_nested_slots()
    {
        var p = new ShadowPage("<!doctype html><div id=host><div><span></span></div><div id=slotted><span></span></div></div>");
        MutableNode root = p.Attach(p.El("host"), "<style>.outer ::slotted(#slotted){background-color:red} .outer .inner::slotted(#slotted){background-color:green}</style><div id=outer><slot id=inner></slot></div>");
        Assert.Equal("rgba(0, 0, 0, 0)", p.Prop("slotted", "background-color"));
        root.GetElementById("outer").SetAttribute("class", "outer");
        Assert.Equal(ShadowPage.Red, p.Prop("slotted", "background-color"));
        root.GetElementById("inner").SetAttribute("class", "inner");
        Assert.Equal(ShadowPage.Green, p.Prop("slotted", "background-color"));

        var q = new ShadowPage("<!doctype html><div id=host><p id=p>text</p></div>");
        MutableNode shadow = q.Attach(q.El("host"), "<style>.container ::slotted(p){color:red !important} #nested ::slotted(p){background-color:green}</style><div id=nested><slot></slot></div>");
        MutableNode nested = q.Attach(shadow.GetElementById("nested"), "<style>.container ::slotted(p){color:green}</style><div class=container id=cont><slot></slot></div>");
        Assert.Equal(ShadowPage.Green, q.Prop("p", "color"));
        Assert.Equal(ShadowPage.Green, q.Prop("p", "background-color"));
        nested.GetElementById("cont").RemoveAttribute("class");
        Assert.NotEqual(ShadowPage.Green, q.Prop("p", "color"));
        shadow.GetElementById("nested").RemoveAttribute("id");
        Assert.NotEqual(ShadowPage.Green, q.Prop("p", "background-color"));
    }

    [Fact]
    public void Has_slotted_changing_001_and_manual_assignment_and_query_selector()
    {
        const string Tree = "<slot></slot><p id=target>This text will be styled.</p><style>p{color:rgb(0 255 0)} slot:not(:has-slotted)+p{color:rgb(0 0 255)}</style>";
        var p = new ShadowPage("<!doctype html><div id=test></div>");
        MutableNode test = p.El("test");
        p.Attach(test, Tree);
        Assert.Equal(ShadowPage.Blue, p.Prop("target", "color"));
        test.SetInnerHtml(" ");
        Assert.Equal(ShadowPage.Lime, p.Prop("target", "color"));
        test.SetInnerHtml(string.Empty);
        Assert.Equal(ShadowPage.Blue, p.Prop("target", "color"));
        test.ReplaceChildren([p.Make("div")]);
        Assert.Equal(ShadowPage.Lime, p.Prop("target", "color"));
        test.ReplaceChildren([]);
        Assert.Equal(ShadowPage.Blue, p.Prop("target", "color"));
        test.AppendChild(p.D.CreateTextNode(" "));
        Assert.Equal(ShadowPage.Lime, p.Prop("target", "color"));

        // The manual assignment variants of has-slotted-changing-002 and has-slotted-manual-assignment, with the custom element's constructor written out.
        var m = new ShadowPage("<!doctype html><my-element id=test>Test</my-element>");
        MutableNode me = m.El("test");
        MutableNode mr = m.Attach(me, Tree, manual: true);
        MutableNode slot = mr.Children.First(c => c.LocalName == "slot");
        Assert.Equal(ShadowPage.Blue, m.Prop("target", "color"));
        slot.Assign(me.FirstChild);
        Assert.Single(slot.GetAssignedNodes());
        Assert.Equal(ShadowPage.Lime, m.Prop("target", "color"));
        slot.Assign();
        Assert.Equal(ShadowPage.Blue, m.Prop("target", "color"));
        me.SetInnerHtml("<div></div>");
        Assert.Equal(ShadowPage.Blue, m.Prop("target", "color"));
        slot.Assign(me.FirstChild);
        Assert.Equal(ShadowPage.Lime, m.Prop("target", "color"));

        var h = new ShadowPage("<!doctype html><test-element id=host></test-element>");
        MutableNode hr = h.Attach(h.El("host"), "<slot></slot>", manual: true);
        MutableNode hs = hr.FirstChild;
        (Document doc, _, WorkingSnapshot snap) = h.Compute();
        Assert.False(snap.ToNode(hs).Matches(SelectorList.Parse(":has-slotted")));
        h.El("host").AppendChild(h.Make("div"));
        Assert.False(h.Compute().Snap.ToNode(hs).Matches(SelectorList.Parse(":has-slotted")));
        hs.Assign(h.El("host").FirstChild);
        (doc, _, snap) = h.Compute();
        Assert.True(snap.ToNode(hs).Matches(SelectorList.Parse(":has-slotted")));
        Assert.Single(snap.ToNode(hr).QuerySelectorAll(":has-slotted"));
        hs.Assign();
        Assert.Empty(h.Compute().Snap.ToNode(hr).QuerySelectorAll(":has-slotted"));
        _ = doc;

        // has-slotted-query-selector: a slot in a host inside an ancestor's root; flattened assignment through the host's own slot.
        var a = new ShadowPage("<!doctype html><div id=ancestor></div>");
        MutableNode ar = a.Attach(a.El("ancestor"), "<div id=host2></div>");
        MutableNode host2 = ar.GetElementById("host2");
        MutableNode r3 = a.Attach(host2, "<style>slot:has-slotted{color:rgb(0 255 0)} slot{color:rgb(0 0 0)}</style>");
        MutableNode innerSlot = a.Make("slot", ("id", "sl"));
        host2.AppendChild(innerSlot);
        r3.AppendChild(a.Make("slot", ("id", "sl2")));
        MutableNode shadowSlot = r3.Children.Last(c => c.LocalName == "slot");
        foreach (MutableNode container in new[] { host2, a.El("ancestor") })
        {
            Assert.Equal("rgb(0, 0, 0)", a.Prop(shadowSlot, "color"));
            container.AppendChild(a.Make("div"));
            Assert.Equal("rgb(0, 255, 0)", a.Prop(shadowSlot, "color"));
            container.ReplaceChildren([]);
            if (container == host2)
            {
                host2.AppendChild(innerSlot);
            }
        }
    }

    [Fact]
    public void Shadow_multiple_links_and_style_title_and_disabled_do_not_fail()
    {
        var p = new ShadowPage(Body);
        MutableNode root = p.Attach(p.El("host"), "<link rel=stylesheet href='data:text/css,'><link rel=stylesheet href='data:text/css,'>");
        Assert.NotNull(p.Compute().Styles);
        _ = root;

        var q = new ShadowPage(Body);
        MutableNode r = q.Attach(q.El("host"), "<style>div{width:100px;height:100px}</style><style title=Foo>div{background:purple}</style><style title=Bar>div{background:green}</style><div id=d></div>");
        // A title only selects among alternate sheets in the document tree; in a root every style element applies.
        Assert.Equal(ShadowPage.Green, q.Prop("d", "background-color"));
        foreach (MutableNode s in r.Children.Where(c => c.LocalName == "style"))
        {
            s.SetAttribute("title", "Foo");
        }

        Assert.Equal(ShadowPage.Green, q.Prop("d", "background-color"));
    }

    // ---- cascade order (shadow-cascade-order-001): the cases are read from the vendored page ----

    public static IEnumerable<object[]> CascadeOrderCases()
    {
        string html = File.ReadAllText(Path.Combine(TestPaths.TestData, "wpt", "shadow", "css", "css-shadow", "shadow-cascade-order-001.html"));
        foreach (string mode in new[] { "open", "closed" })
        {
            foreach (Match m in Regex.Matches(html, @"title:\s*'(?<t>[^']*)',\s*documentStyle:\s*'(?<d>[^']*)',\s*slottedStyle:\s*'(?<s>[^']*)',\s*hostStyle:\s*'(?<h>[^']*)',\s*inlineStyle:\s*'(?<i>[^']*)'"))
            {
                yield return [mode, m.Groups["t"].Value, m.Groups["d"].Value, m.Groups["s"].Value, string.Empty, m.Groups["h"].Value, m.Groups["i"].Value];
            }

            foreach (Match m in Regex.Matches(html, @"title:\s*'(?<t>[^']*)',\s*documentStyle:\s*'(?<d>[^']*)',\s*slottedStyle1:\s*'(?<s>[^']*)',\s*slottedStyle2:\s*'(?<s2>[^']*)',\s*hostStyle:\s*'(?<h>[^']*)'"))
            {
                yield return [mode, m.Groups["t"].Value, m.Groups["d"].Value, m.Groups["s"].Value, m.Groups["s2"].Value, m.Groups["h"].Value, null!];
            }
        }
    }

    [Fact]
    public void Cascade_order_cases_are_all_read_from_the_page()
    {
        Assert.Equal(2 * (26 + 6), CascadeOrderCases().Count());
    }

    [Theory]
    [MemberData(nameof(CascadeOrderCases))]
    public void Shadow_cascade_order(string mode, string title, string documentStyle, string slotted, string slotted2, string hostStyle, string? inline)
    {
        var p = new ShadowPage("<!doctype html><html><head><style>" + documentStyle + "</style></head><body id=body></body></html>");
        ShadowRootMode m = mode == "open" ? ShadowRootMode.Open : ShadowRootMode.Closed;
        MutableNode list = p.Make("my-list");
        p.El("body").AppendChild(list);
        MutableNode item;
        if (inline is not null)
        {
            p.Attach(list, "<style>" + slotted + "</style><slot></slot>", m);
            item = p.Make("my-item", ("id", "item"));
            if (inline.Length > 0)
            {
                item.SetAttribute("style", inline);
            }

            list.AppendChild(item);
        }
        else
        {
            MutableNode root = p.Attach(list, "<style>" + slotted + "</style><div><slot></slot></div>", m);
            p.Attach(root.Children.First(c => c.LocalName == "div"), "<style>" + slotted2 + "</style><slot></slot>", m);
            item = p.Make("my-item", ("id", "item"));
            list.AppendChild(item);
        }

        p.Attach(item, "<style>" + hostStyle + "</style><slot></slot>", m);
        item.AppendChild(p.D.CreateTextNode("ITEM"));
        Assert.True(ShadowPage.Green == p.Prop("item", "color"), title + " (" + mode + ")");
    }

    // ---- keyframes-001 to 006: tree-scoped @keyframes names ----

    private static int Animations(ShadowPage p, string id, PseudoElementKind? pseudo = null)
    {
        (Document doc, DocumentStyles st, WorkingSnapshot snap) = p.Compute();
        Node n = snap.ToNode(p.El(id));
        ComputedStyle? s = pseudo is { } k ? st.GetPseudoStyle(n, k) : st.GetStyle(n);
        return s is null ? 0 : st.GetAnimationKeyframes(s).Count(k => k is not null);
    }

    [Fact]
    public void Keyframes_are_tree_scoped()
    {
        const string KF = "@keyframes myanim{from{background:red}to{background:green}}";

        // 001: a name defined in the shadow tree applies there and not in the document.
        var a = new ShadowPage("<!doctype html><style>#in-document{width:100px;height:100px;background:blue;animation:myanim 10s infinite}</style><div id=host><div id=in-document></div></div>");
        a.Attach(a.El("host"), "<style>" + KF + " #in-shadow{width:100px;height:100px;background:blue;animation:myanim 10s infinite}</style><slot></slot><div id=in-shadow></div>");
        Assert.Equal(0, Animations(a, "in-document"));
        Assert.Equal(1, Animations(a, "in-shadow"));

        // 002: the document's names are visible in the shadow tree.
        var b = new ShadowPage("<!doctype html><style>@keyframes myanim{from{background:red}to{background:red}}</style><div id=host></div>");
        b.Attach(b.El("host"), "<style>#in-shadow{width:100px;height:100px;background:blue;animation:myanim 10s infinite}</style><div id=in-shadow></div>");
        Assert.Equal(1, Animations(b, "in-shadow"));

        // 003: a :host rule of the shadow tree animates the host with the shadow tree's keyframes.
        var c = new ShadowPage(Body);
        c.Attach(c.El("host"), "<style>" + KF + " :host{width:100px;height:100px;background:blue;animation:myanim 10s infinite}</style>");
        Assert.Equal(1, Animations(c, "host"));

        // 004: and a ::slotted() rule the slotted element.
        var d = new ShadowPage("<!doctype html><div id=host><div id=in-document></div></div>");
        d.Attach(d.El("host"), "<style>" + KF + " ::slotted(#in-document){width:100px;height:100px;background:blue;animation:myanim 10s infinite}</style><slot></slot>");
        Assert.Equal(1, Animations(d, "in-document"));

        // 005: names do not leak out of the shadow tree.
        var e = new ShadowPage("<!doctype html><style>#host{width:100px;height:100px;background:blue;animation:myanim 10s infinite}</style><div id=host></div>");
        e.Attach(e.El("host"), "<style>" + KF + "</style>");
        Assert.Equal(0, Animations(e, "host"));

        // 006: generated boxes of the host animate too: the first keyframe is red with step-end.
        var f = new ShadowPage(Body);
        f.Attach(f.El("host"), "<style>" + KF + " :host::before,:host::after{content:'';display:block;width:100px;height:100px;background:blue;animation:myanim 10s infinite step-end}</style>");
        Assert.Equal(1, Animations(f, "host", PseudoElementKind.Before));
        Assert.Equal(1, Animations(f, "host", PseudoElementKind.After));
    }

    [Fact]
    public void Keyframes_of_a_nested_tree_see_the_outer_trees_names_and_the_inner_wins()
    {
        var p = new ShadowPage("<!doctype html><style>@keyframes a{from{opacity:0}to{opacity:1}}</style><div id=h1></div>");
        MutableNode r1 = p.Attach(p.El("h1"), "<style>@keyframes b{from{opacity:0}to{opacity:1}}</style><div id=h2></div>");
        p.Attach(r1.GetElementById("h2"), "<style>@keyframes a{from{opacity:.2}to{opacity:.4}} #x{animation:a 1s} #y{animation:b 1s} #z{animation:c 1s}</style><i id=x></i><i id=y></i><i id=z></i>");
        Assert.Equal(1, Animations(p, "x"));
        Assert.Equal(1, Animations(p, "y"));
        Assert.Equal(0, Animations(p, "z"));
        (_, DocumentStyles st, WorkingSnapshot snap) = p.Compute();
        ResolvedKeyframes? inner = st.GetAnimationKeyframes(st.GetStyle(snap.ToNode(p.El("x"))))[0];
        Assert.NotNull(inner);
        Assert.Contains(inner!.Keyframes, k => k.Values.Any(v => v.Value.Contains(".2", StringComparison.Ordinal)));
    }

    // ---- part/grouping-with-checked and -disabled, invalidation-part-pseudo ----

    [Theory]
    [InlineData("checkbox", "<input part=checkbox type=checkbox checked>", ":checked")]
    [InlineData("button", "<button part=button disabled>x</button>", ":disabled")]
    public void Part_with_state_pseudo_class_in_a_grouped_selector(string part, string markup, string state)
    {
        string css = "my-element::part(" + part + "){font-family:fantasy;background-color:#ff0000} #grouped{color:#ff0000} my-element::part(" + part + ")" + state + "{background-color:#00ff00} my-element::part(" + part + ")" + state + ",#grouped{color:#00ff00} my-element::part(not-a-part)" + state + ",#grouped{font-family:monospace}";
        var p = new ShadowPage("<!doctype html><style>" + css + "</style><my-element id=subject></my-element><p id=grouped>Text</p>");
        MutableNode root = p.Attach(p.El("subject"), markup);
        MutableNode inner = root.FirstChild;
        Assert.Equal("fantasy", p.Prop(inner, "font-family"));
        Assert.Equal(ShadowPage.Lime, p.Prop(inner, "background-color"));
        Assert.Equal(ShadowPage.Lime, p.Prop(inner, "color"));
        Assert.Equal(ShadowPage.Lime, p.Prop("grouped", "color"));
        Assert.Equal("monospace", p.Prop("grouped", "font-family"));
    }

    [Fact]
    public void Part_pseudo_class_follows_hover_of_the_nested_part()
    {
        var p = new ShadowPage("<!doctype html><style>#host::part(a):hover{background:blue}</style><div id=host></div>");
        MutableNode root = p.Attach(p.El("host"), "<div id=ih exportparts='a'></div>");
        MutableNode inner = p.Attach(root.GetElementById("ih"), "<style>div{width:100px;height:100px;background:black;color:white}</style><div id=part part=a>x</div>");
        Assert.Equal("rgb(0, 0, 0)", p.Prop("part", "background-color"));
        (Document doc, _, WorkingSnapshot snap) = p.Compute();
        Node part = snap.ToNode(p.El("part"));
        DocumentStyles hovered = DocumentStyles.Create(doc, new StyleContext { Hover = part });
        Assert.Equal(ShadowPage.Blue, ShadowPage.Norm(hovered.GetStyle(part).GetPropertyValue("background-color")));
        _ = inner;
    }

    // ---- shadow-dom/untriaged selectors-api-001, 002 ----

    [Fact]
    public void Queries_do_not_cross_the_upper_boundary_of_a_shadow_tree()
    {
        var p = new ShadowPage("<!doctype html><body id=b><p class=test-class id=test-id></p></body>");
        MutableNode body = p.El("b");
        MutableNode root = body.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode pShadow = p.Make("p", ("class", "test-class"), ("id", "test-id"));
        root.AppendChild(pShadow);
        (Document doc, _, WorkingSnapshot snap) = p.Compute();
        Node b = snap.ToNode(body);
        Node r = snap.ToNode(root);
        Node pHost = b.FirstElementChild;
        foreach (string sel in new[] { "p", ".test-class", "#test-id" })
        {
            Assert.Equal(pHost, doc.Root.QuerySelector(sel));
            Assert.Equal([pHost], doc.Root.QuerySelectorAll(sel));
            Assert.Equal(snap.ToNode(pShadow), r.QuerySelector(sel));
            Assert.Equal([snap.ToNode(pShadow)], r.QuerySelectorAll(sel));
        }
    }

    // ---- crash tests: the setup runs without a failure ----

    [Fact]
    public void Crash_tests_of_the_cascade_list_run_without_failure()
    {
        // modify-style-element-in-disconnected-shadow-crash
        var a = new ShadowPage(Body);
        MutableNode d = a.Make("div");
        MutableNode s = d.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode style = a.Make("style");
        s.AppendChild(style);
        style.SetTextContent("lol");
        Assert.NotNull(a.Compute().Styles);

        // scrollbar-pseudo-attach-shadow-crash
        var b = new ShadowPage("<!doctype html><style>#t1::before{display:block;width:100px;height:100px;overflow:scroll;content:'.'}</style><div id=host></div><div id=t1></div>");
        b.El("host").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        Assert.NotNull(b.Prop("t1", "display"));

        // invalidate-shadow-dom-crash: a sibling rule and a class change on a details summary with a textarea
        var c = new ShadowPage("<!doctype html><style>.c~*{}</style><details><summary id=a></summary><textarea id=b>");
        c.El("a").SetAttribute("class", "c");
        Assert.NotNull(c.Compute().Styles);

        // restyle-on-disconnected-child-after-attach-crash
        var e = new ShadowPage("<!doctype html><div id=container><span id=outer><slot id=slot><span id=inner>before</span></slot></span></div>");
        e.El("container").SetAttribute("hidden", string.Empty);
        e.El("outer").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        e.El("inner").SetTextContent("hello");
        Assert.NotNull(e.Compute().Styles);

        // shadow-host-child-restyle-crash
        var f = new ShadowPage("<!doctype html><body><dialog id=dialog open><select><option id=option style='display:contents'><div id=host></div></option></select></dialog></body>");
        f.El("option").SetAttribute("dir", "rtl");
        f.El("dialog").RemoveAttribute("open");
        f.El("host").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.NotNull(f.Compute().Styles);

        // same-rules-bug-2044746-crash and the directionality / pseudo-element crash tests are runnable pages: they must load and style.
        foreach (string path in new[] { "css/css-shadow/same-rules-bug-2044746-crash.html", "shadow-dom/directionality-003-crash.html", "shadow-dom/event-on-pseudo-element-crash.html" })
        {
            Document doc = Document.Parse(File.ReadAllBytes(Path.Combine(TestPaths.TestData, "wpt", "shadow", path)));
            DocumentStyles st = DocumentStyles.Create(doc);
            Assert.True(st.ComputeAll() > 0);
        }
    }

    // ---- the reftests with script the page harness cannot read: the picture's styles asserted instead ----

    [Fact]
    public void Slot_fallback_nested_slot_display_override_and_reslot_inheritance()
    {
        // css-scoping-shadow-slot-fallback: the slot is display:contents, so its red border never paints, and the fallback is green.
        var p = new ShadowPage("<!doctype html><style>slot{border:solid 10px red}</style><my-host id=host></my-host>");
        p.Attach(p.El("host"), "<slot id=sl style=\"border:solid 10px red\"><div id=fb style=\"width:100%;height:100%;background-color:green\"></div></slot>");
        Assert.Equal("contents", p.Prop("sl", "display"));
        Assert.Equal(ShadowPage.Green, p.Prop("fb", "background-color"));

        // css-scoping-shadow-nested-slot-display-override: the inner slot's inline display decides, and a later change applies.
        var q = new ShadowPage("<!doctype html><div id=outerHost> </div>");
        MutableNode outerRoot = q.Attach(q.El("outerHost"), "<div id=innerHost><slot id=os></slot></div>");
        q.Attach(outerRoot.GetElementById("innerHost"), "<slot id=is style=\"display:none;border:solid 50px green\"></slot>");
        Assert.Equal("none", q.Prop("is", "display"));
        q.El("is").SetStyleProperty("display", "block");
        Assert.Equal("block", q.Prop("is", "display"));
        Assert.Equal(ShadowPage.Green, q.Prop("is", "border-top-color"));

        // reslot-text-inheritance: a text node takes the colour of the slot it is re-slotted into.
        var r = new ShadowPage("<!doctype html><p id=host>This text should be green.</p>");
        MutableNode rr = r.Attach(r.El("host"), "<slot id=a style=\"color:green\" name=no-match></slot><slot id=b style=\"color:red\"></slot>");
        (Document doc, DocumentStyles st, WorkingSnapshot snap) = r.Compute();
        Node text = snap.ToNode(r.El("host").FirstChild);
        Assert.Equal("red", st.GetStyle(text.FlatParent).GetPropertyValue("color"));
        rr.FirstChild.RemoveAttribute("name");
        (doc, st, snap) = r.Compute();
        text = snap.ToNode(r.El("host").FirstChild);
        Assert.Equal("green", st.GetStyle(text.FlatParent).GetPropertyValue("color"));
        _ = doc;
    }

    [Fact]
    public void Slotted_nested_closed_roots_style_every_slotted_span_green()
    {
        const string Doc = "<!doctype html><style>outer-host{display:block;width:100px;height:100px;background:red} outer-host>*{display:block;width:100px;height:25px}</style>" +
            "<outer-host id=oh><span slot=outer id=s1>FAIL1</span><span slot=inner id=s2>FAIL2</span><span slot=both id=s3>FAIL3</span></outer-host>";
        var p = new ShadowPage(Doc);
        MutableNode outerShadow = p.Attach(p.El("oh"),
            "<inner-host id=ih><style>::slotted([slot=outer]){background:green;color:green} ::slotted([slot=both]){background:green} span{display:block;width:100px;height:25px}</style>" +
            "<slot name=outer></slot><slot name=inner></slot><slot name=both></slot><span slot=inner id=s4>FAIL4</span></inner-host>", ShadowRootMode.Closed);
        p.Attach(outerShadow.GetElementById("ih"), "<style>::slotted([slot=inner]){background:green;color:green} ::slotted([slot=both]){color:green}</style><slot></slot><slot name=inner></slot>", ShadowRootMode.Closed);
        foreach (string id in new[] { "s1", "s2", "s3", "s4" })
        {
            Assert.Equal(ShadowPage.Green, p.Prop(id, "background-color"));
        }

        Assert.Equal(ShadowPage.Green, p.Prop("s1", "color"));
        Assert.Equal(ShadowPage.Green, p.Prop("s3", "color"));
    }

    [Fact]
    public void A_style_element_disabled_in_a_root_stops_applying()
    {
        var p = new ShadowPage(Body);
        MutableNode root = p.Attach(p.El("host"), "<style>div{background:green;width:100px;height:100px}</style><style id=second>div{background:red}</style><div id=d></div>");
        Assert.Equal(ShadowPage.Red, p.Prop("d", "background-color"));
        root.GetElementById("second").SetAttribute("disabled", string.Empty);
        Assert.Equal(ShadowPage.Green, p.Prop("d", "background-color"));
    }

    // ---- event-inside-slotted-node (events on the flat tree) ----

    private static List<(MutableNode Current, MutableNode Target)> Dispatch(ShadowPage p, MutableNode target, IEnumerable<MutableNode> starts)
    {
        var log = new List<(MutableNode, MutableNode)>();
        var attached = new HashSet<ulong>();
        foreach (MutableNode start in starts)
        {
            for (MutableNode n = start; !n.IsNull; n = n.IsShadowRoot ? default : n.Parent)
            {
                if (!attached.Add(n.Key))
                {
                    continue;
                }

                MutableNode node = n;
                node.AddEventListener("foo", ev => log.Add((node, ev.Target.Node)));
            }
        }

        target.DispatchEvent(new DomEvent("foo", bubbles: true, composed: true));
        _ = p;
        return log;
    }

    [Theory]
    [InlineData(ShadowRootMode.Open)]
    [InlineData(ShadowRootMode.Closed)]
    public void Event_path_through_a_slotted_grandchild_in_a_detached_and_an_attached_host(ShadowRootMode mode)
    {
        var p = new ShadowPage("<!doctype html><body id=body></body>");
        MutableNode host = p.Make("div");
        MutableNode b = p.Make("b");
        MutableNode i = p.Make("i");
        b.AppendChild(i);
        host.AppendChild(b);
        MutableNode root = host.AttachShadow(new ShadowRootInit(mode));
        MutableNode span = p.Make("span");
        MutableNode slot = p.Make("slot");
        span.AppendChild(slot);
        root.AppendChild(span);
        var starts = new[] { i, slot, span, root, host };
        List<(MutableNode, MutableNode)> log = Dispatch(p, i, starts);
        Assert.Equal([i, b, slot, span, root, host], log.Select(l => l.Item1));
        Assert.All(log, l => Assert.Equal(i, l.Item2));

        p.El("body").AppendChild(host);
        var cleanStarts = new[] { i, slot, span, root, host, p.El("body") };
        List<(MutableNode, MutableNode)> log2 = Dispatch(p, i, cleanStarts);
        Assert.Equal(host, log2[5].Item1);
        Assert.Equal(p.El("body"), log2[6].Item1);
    }

    // ---- the nested trees of event-inside-slotted-node: upper-host > p > lower-host > a, with slots in three roots ----

    [Theory]
    [InlineData(ShadowRootMode.Open, ShadowRootMode.Open, ShadowRootMode.Open)]
    [InlineData(ShadowRootMode.Open, ShadowRootMode.Closed, ShadowRootMode.Closed)]
    [InlineData(ShadowRootMode.Closed, ShadowRootMode.Open, ShadowRootMode.Closed)]
    [InlineData(ShadowRootMode.Closed, ShadowRootMode.Closed, ShadowRootMode.Open)]
    public void Event_path_under_two_shadow_roots_with_an_inner_root(ShadowRootMode upperMode, ShadowRootMode lowerMode, ShadowRootMode innerMode)
    {
        var p = new ShadowPage("<!doctype html><body></body>");
        MutableNode a = p.Make("a");
        MutableNode lowerHost = p.Make("lower-host");
        lowerHost.AppendChild(a);
        MutableNode pe = p.Make("p");
        pe.AppendChild(lowerHost);
        MutableNode upperHost = p.Make("upper-host");
        upperHost.AppendChild(pe);
        MutableNode upperShadow = upperHost.AttachShadow(new ShadowRootInit(upperMode));
        MutableNode b = p.Make("b");
        MutableNode upperSlot = p.Make("slot");
        b.AppendChild(upperSlot);
        upperShadow.AppendChild(b);
        MutableNode lowerShadow = lowerHost.AttachShadow(new ShadowRootInit(lowerMode));
        MutableNode em = p.Make("em");
        MutableNode innerHost = p.Make("inner-host");
        MutableNode span = p.Make("span");
        MutableNode lowerSlot = p.Make("slot");
        span.AppendChild(lowerSlot);
        innerHost.AppendChild(span);
        em.AppendChild(innerHost);
        lowerShadow.AppendChild(em);
        MutableNode innerShadow = innerHost.AttachShadow(new ShadowRootInit(innerMode));
        MutableNode i = p.Make("i");
        MutableNode innerSlot = p.Make("slot");
        i.AppendChild(innerSlot);
        innerShadow.AppendChild(i);

        MutableNode[] starts = [a, lowerSlot, innerSlot, upperSlot, upperHost];
        List<(MutableNode, MutableNode)> log = Dispatch(p, a, starts);
        MutableNode[] expected = [a, lowerSlot, span, innerSlot, i, innerShadow, innerHost, em, lowerShadow, lowerHost, pe, upperSlot, b, upperShadow, upperHost];
        Assert.Equal(expected, log.Select(l => l.Item1));
        Assert.All(log.Where(l => l.Item1 != a), l => Assert.Equal(a, l.Item2) );
    }

    // ---- hover-invalidates-slotted-descendant ----

    [Fact]
    public void Hovering_a_slotted_ancestor_restyles_a_descendant_slotted_into_a_tree()
    {
        const string Html = "<!doctype html><style>.option{width:100px;height:100px} .content{width:100%;height:100%;background-color:red} :is(.option):hover .content{background-color:green}</style>" +
            "<div id=host><template shadowrootmode=open><style>.icon{width:100px;height:30px;background:black}</style><div class=icon id=icon></div><slot></slot></template><div class=option id=option><div class=content id=content></div></div></div>";
        Document doc = Document.Parse(Html);
        DocumentStyles st = DocumentStyles.Create(doc);
        Node content = doc.GetElementById("content");
        Assert.Equal("red", st.GetStyle(content).GetPropertyValue("background-color"));
        Node icon = doc.GetElementById("host").ShadowRoot.GetElementById("icon");
        DocumentStyles onIcon = st.WithContext(new StyleContext { Hover = icon });
        Assert.Equal("red", onIcon.GetStyle(content).GetPropertyValue("background-color"));
        DocumentStyles onContent = onIcon.WithContext(new StyleContext { Hover = content });
        Assert.Equal("green", onContent.GetStyle(content).GetPropertyValue("background-color"));
        LiveDocumentStyles live = LiveDocumentStyles.Create(st);
        live.ApplyState(ElementStateChange.Hover(icon));
        Assert.Equal("red", live.GetStyle(content).GetPropertyValue("background-color"));
        live.ApplyState(ElementStateChange.Hover(content));
        Assert.Equal("green", live.GetStyle(content).GetPropertyValue("background-color"));
    }

    // ---- the remaining script reftests and tentative ones, as style assertions ----

    [Fact]
    public void Dynamic_slot_insertion_and_a_host_built_detached_then_inserted()
    {
        // shadow-fallback-dynamic-004: a new slot of the same name, placed first, takes the assigned node; the old slot gets none.
        var p = new ShadowPage("<!doctype html><div id=host><div id=d slot=myslot style='width:100px;height:100px;background:green'></div></div>");
        MutableNode root = p.Attach(p.El("host"), "<slot id=old name=myslot></slot>");
        MutableNode fresh = p.Make("slot", ("name", "myslot"), ("id", "new"));
        fresh.AppendChild(p.D.CreateTextNode("FAIL"));
        root.InsertBefore(fresh, root.FirstChild);
        (_, _, WorkingSnapshot snap) = p.Compute();
        Assert.Equal(p.El("new"), snap.ToMutable(snap.ToNode(p.El("d")).AssignedSlot));
        Assert.Equal(ShadowPage.Green, p.Prop("d", "background-color"));

        // shadow-root-insert-into-document: a root built while its host is detached styles correctly once the host is inserted.
        var q = new ShadowPage("<!doctype html><body id=body></body>");
        MutableNode host = q.Make("div");
        MutableNode r = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        r.SetInnerHtml("<style>div{background:green;width:100px;height:100px}</style><div id=in></div>");
        q.El("body").AppendChild(host);
        Assert.Equal(ShadowPage.Green, q.Prop("in", "background-color"));

        // shadow-directionality-002: the root inherits its direction from the host's parent.
        var d = new ShadowPage("<!doctype html><div id=hp dir=rtl></div>");
        MutableNode h = d.Make("div");
        MutableNode dr = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        dr.SetInnerHtml("<style>:dir(rtl){background:green;height:100px;width:100px}</style><div id=x></div>");
        d.El("hp").AppendChild(h);
        Assert.Equal(ShadowPage.Green, d.Prop("x", "background-color"));
    }

    [Fact]
    public void Host_and_slotted_generated_boxes_and_a_class_added_later()
    {
        // shadow-host-with-before-after
        var p = new ShadowPage("<!doctype html><div id=host1 class=test></div><div id=host2 class=test></div><div id=host3 class=test><div>text</div></div><div id=host4 class=test><div>text</div></div>");
        const string Box = "width:50%;height:100%;background:green;display:inline-block;content:\"test\"";
        p.Attach(p.El("host1"), "<style>:host::before,:host::after{" + Box + "}</style>", ShadowRootMode.Closed);
        p.Attach(p.El("host2"), "<style>:host(.green)::before,:host(.green)::after{" + Box + "}</style>", ShadowRootMode.Closed);
        p.El("host2").AddClass("green");
        p.Attach(p.El("host3"), "<style>:host{color:green !important} :host::before{" + Box + "}</style><slot></slot>", ShadowRootMode.Closed);
        p.Attach(p.El("host4"), "<style>:host(.green){color:green !important} :host(.green)::after{" + Box + "}</style><slot></slot>", ShadowRootMode.Closed);
        p.El("host4").AddClass("green");
        foreach (string id in new[] { "host1", "host2" })
        {
            Assert.Equal(ShadowPage.Green, p.Prop(id, "background-color", PseudoElementKind.Before));
            Assert.Equal(ShadowPage.Green, p.Prop(id, "background-color", PseudoElementKind.After));
        }

        Assert.Equal(ShadowPage.Green, p.Prop("host3", "background-color", PseudoElementKind.Before));
        Assert.Equal(ShadowPage.Green, p.Prop("host3", "color"));
        Assert.Equal(ShadowPage.Green, p.Prop("host4", "background-color", PseudoElementKind.After));
        Assert.Equal(ShadowPage.Green, p.Prop("host4", "color"));

        // slotted-with-pseudo-element
        var q = new ShadowPage("<!doctype html><style>#host3>span::before{content:'PASS'}</style><div id=host1><span id=s1></span></div><div id=host2><span id=s2></span></div><div id=host3><span id=s3></span></div><div id=host4><span id=s4></span></div>");
        q.Attach(q.El("host1"), "<style>::slotted(span)::before{content:'PASS'}</style><slot></slot>");
        q.Attach(q.El("host2"), "<style>::slotted(span)::after{content:'PASS'}</style><slot></slot>");
        q.Attach(q.El("host3"), "<style>::slotted(span)::before{content:'FAIL';color:green}</style><slot></slot>");
        q.Attach(q.El("host4"), "<style>::slotted(span)::before{content:'PASS';color:red} ::slotted(.foo)::before{color:green}</style><slot></slot>");
        Assert.Equal("'PASS'", q.Prop("s1", "content", PseudoElementKind.Before));
        Assert.Equal("'PASS'", q.Prop("s2", "content", PseudoElementKind.After));
        Assert.Equal("'PASS'", q.Prop("s3", "content", PseudoElementKind.Before));
        q.El("s4").AddClass("foo");
        Assert.Equal(ShadowPage.Green, q.Prop("s4", "color", PseudoElementKind.Before));
    }

    [Fact]
    public void Part_rules_after_a_combinator_follow_the_ancestor_and_a_focused_part_matches_nested_is()
    {
        var p = new ShadowPage("<!doctype html><style>.inactive>::part(content){color:red}</style><div class=inactive id=outer><div id=host></div></div>");
        p.Attach(p.El("host"), "<div id=c part=content>What color am I?</div>");
        Assert.Equal(ShadowPage.Red, p.Prop("c", "color"));
        p.El("outer").SetAttribute("class", string.Empty);
        Assert.NotEqual(ShadowPage.Red, p.Prop("c", "color"));

        var q = new ShadowPage("<!doctype html><style>:root{color:red} ::part(test):is(:focus){color:green}</style><div id=host></div>");
        MutableNode root = q.Attach(q.El("host"), "<button id=b part=test>Should be green on focus</button>", ShadowRootMode.Closed);
        // A button has its own system colour, so only the rule under test can make it green.
        Assert.NotEqual(ShadowPage.Green, q.Prop("b", "color"));
        (Document doc, _, WorkingSnapshot snap) = q.Compute();
        Node b = snap.ToNode(q.El("b"));
        DocumentStyles focused = DocumentStyles.Create(doc, new StyleContext { Focus = b });
        Assert.Equal(ShadowPage.Green, ShadowPage.Norm(focused.GetStyle(b).GetPropertyValue("color")));
        _ = root;
    }
}
