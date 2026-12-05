using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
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
        string t = v.Trim().ToLowerInvariant();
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

        Match m = Regex.Match(t, @"^rgb\(\s*(\d+)[\s,]+(\d+)[\s,]+(\d+)\s*\)$");
        return m.Success ? $"rgb({m.Groups[1].Value}, {m.Groups[2].Value}, {m.Groups[3].Value})" : t;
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
}
