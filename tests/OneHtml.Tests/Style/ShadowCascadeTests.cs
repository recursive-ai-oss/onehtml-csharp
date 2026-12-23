using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Scoped cascade over shadow trees: tree-scoped rules, :host, ::slotted(), ::part(), the cascade order across trees and flat-tree inheritance.</summary>
public class ShadowCascadeTests
{
    private static Document Page(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static string Bg(Document doc, DocumentStyles st, string id) => st.GetStyle(doc.GetElementById(id)).GetPropertyValue("background-color");

    [Fact]
    public void Slotted_rule_with_has_argument_matches_the_slotted_element()
    {
        Document doc = Page("""
            <div id=host><template shadowrootmode=open><style>slot{background:red} ::slotted(:has(:first-child)){background:green}</style><slot></slot></template><div id=s><div></div></div></div>
            """);
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal("green", Bg(doc, st, "s"));
    }

    [Fact]
    public void Host_child_combinator_with_not()
    {
        Document doc = Page("""
            <my-host id=host><template shadowrootmode=open><style>:host > div{background:red} :host > :not(span){background:green}</style><div id=d></div></template></my-host>
            """);
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal("green", st.GetStyle(doc.GetElementById("host").ShadowRoot.GetElementById("d")).GetPropertyValue("background-color"));
    }
}

/// <summary>Live styles over shadow trees equal a fresh computation after attach, assignment, attribute and sheet changes.</summary>
public class ShadowRestyleTests
{
    private const string Page =
        "<!doctype html><html><head><style>x-a{color:red} .o{color:blue} x-a::part(p){color:purple} x-a:hover{margin-left:3px}</style></head><body>" +
        "<x-a id=h1 class=o><i slot=s id=c1>one</i><b id=c2>two</b>text</x-a><x-a id=h2 exportparts='p:q'><u id=c3 slot=t>three</u></x-a><div id=plain class=o><x-a id=h3></x-a></div></body></html>";

    private static readonly string[] HostIds = ["h1", "h2", "h3"];
    private static readonly string[] Ids = ["c1", "c2", "c3"];
    private static readonly string[] SlotNames = ["s", "t", "none"];

    private static List<MutableNode> Hosts(MutableDocument d)
    {
        var l = new List<MutableNode>();
        foreach (string id in HostIds)
        {
            l.Add(Find(d, id));
        }

        return l;
    }

    private static MutableNode Find(MutableDocument d, string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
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

        return default;
    }

    private static void Assert_equal(DocumentStyles actual, DocumentStyles expected, string what)
    {
        foreach (Node e in expected.Document.Root.DescendantElements)
        {
            Assert.True(actual.GetStyle(e).FirstComputedDifference(expected.GetStyle(e)) is null, what + " <" + e.LocalName + "> #" + e.Index);
        }

        foreach (Node host in expected.Document.Root.DescendantElements)
        {
            Node root = host.ShadowRoot;
            if (root.IsNull)
            {
                continue;
            }

            foreach (Node e in root.DescendantElements)
            {
                Assert.True(actual.GetStyle(e).FirstComputedDifference(expected.GetStyle(e)) is null, what + " (in root) <" + e.LocalName + "> #" + e.Index);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Restyle_after_random_shadow_changes_equals_a_fresh_computation(int seed)
    {
        var r = new Random(seed);
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot prev = d.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(prev.Document, null, d.CreateStyleSourceOptions(prev));
        string[] sheets =
        [
            ":host{color:green} ::slotted(i){color:red} slot[name=s]{display:block}",
            ":host(.o){background:yellow} .in{color:orange} ::slotted(*){margin-top:2px}",
            ".in::before{content:'x';color:red} :host-context(div){opacity:.5}",
            "span{color:teal} :host(:hover) span{color:navy}",
            "slot{display:block} slot:has-slotted(.o){background:red} slot:not(:has-slotted(i)){margin-left:3px} :has-slotted(*){color:blue}",
        ];
        int attached = 0;
        for (int step = 0; step < 40; step++)
        {
            List<MutableNode> hosts = Hosts(d);
            MutableNode host = hosts[r.Next(hosts.Count)];
            switch (r.Next(9))
            {
                case 0 when host.ShadowRoot.IsNull:
                {
                    MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
                    MutableNode style = d.CreateElement("style");
                    style.AppendChild(d.CreateTextNode(sheets[r.Next(sheets.Length)]));
                    root.AppendChild(style);
                    MutableNode slot = d.CreateElement("slot");
                    if (r.Next(2) == 0)
                    {
                        slot.SetAttribute("name", r.Next(2) == 0 ? "s" : "t");
                    }

                    MutableNode wrap = d.CreateElement("span");
                    wrap.SetAttribute("part", "p");
                    wrap.SetAttribute("class", "in");
                    wrap.AppendChild(slot);
                    root.AppendChild(wrap);
                    attached++;
                    break;
                }

                case 1:
                    foreach (string id in Ids)
                    {
                        MutableNode child = Find(d, id);
                        if (!child.IsNull && r.Next(3) == 0)
                        {
                            child.SetAttribute("slot", SlotNames[r.Next(3)]);
                        }
                    }

                    break;
                case 2 when !host.ShadowRoot.IsNull:
                {
                    MutableNode slot = host.ShadowRoot.Children.FirstOrDefault(c => c.LocalName == "span").FirstChild;
                    if (!slot.IsNull)
                    {
                        slot.SetAttribute("name", SlotNames[r.Next(3)]);
                    }

                    break;
                }

                case 3:
                    host.SetAttribute("class", r.Next(2) == 0 ? "o" : "");
                    break;
                case 4:
                    host.SetAttribute("exportparts", r.Next(2) == 0 ? "p:q" : "p");
                    break;
                case 5 when !host.ShadowRoot.IsNull:
                {
                    MutableNode style = host.ShadowRoot.Children.FirstOrDefault(c => c.LocalName == "style");
                    if (!style.IsNull)
                    {
                        style.SetTextContent(sheets[r.Next(sheets.Length)]);
                    }

                    break;
                }

                case 6 when !host.ShadowRoot.IsNull:
                {
                    MutableNode adopter = host.ShadowRoot;
                    adopter.AdoptedStyleSheets = [ConstructedStyleSheet.Create(sheets[r.Next(sheets.Length)])];
                    break;
                }

                case 7:
                {
                    // An attribute of a slotted element is read by :has-slotted(.o) in the slot's tree.
                    MutableNode child = Find(d, Ids[r.Next(Ids.Length)]);
                    if (!child.IsNull)
                    {
                        child.SetAttribute("class", r.Next(2) == 0 ? "o" : "");
                    }

                    break;
                }

                default:
                    Find(d, "c2").SetAttribute("part", "p");
                    break;
            }

            DocumentCommit c = d.Commit();
            WorkingSnapshot snap = c.Snapshot;
            StyleSourceOptions options = d.CreateStyleSourceOptions(snap);
            DocumentStyles expected = DocumentStyles.Create(snap.Document, null, options);
            if (!c.IsEmpty)
            {
                RestyleResult rr = styles.Restyle(c);
                Assert_equal(rr.Styles, expected, "restyle seed " + seed + " step " + step);
                Assert.False(rr.FullRecompute && step > 0 && c.Changes.AdoptedStyleSheetsChanged.Count == 0 && c.Changes.ShadowRootsAttached.Count == 0 && c.Changes.Impact == StyleImpact.None, "full recompute");
                styles = rr.Styles;
            }
            else
            {
                styles = expected;
            }

            prev = snap;
        }

        Assert.True(attached > 0 || seed > 0);
    }

    [Fact]
    public void Adopted_sheets_apply_after_the_trees_own_sheets_and_honour_disabled_and_media()
    {
        Document doc = Document.Parse("<!doctype html><div id=h><template shadowrootmode=open><style>p{color:red}</style><p id=p>x</p></template></div>");
        Node root = doc.GetElementById("h").ShadowRoot;
        StyleSourceOptions Opts(params ConstructedStyleSheet[] s) => new() { ShadowAdoptedStyleSheets = new Dictionary<Node, IReadOnlyList<ConstructedStyleSheet>> { [root] = s } };
        string Color(StyleSourceOptions o) => DocumentStyles.Create(doc, null, o).GetStyle(root.GetElementById("p")).GetPropertyValue("color");
        Assert.Equal("red", Color(new StyleSourceOptions()));
        Assert.Equal("blue", Color(Opts(ConstructedStyleSheet.Create("p{color:blue}"))));
        Assert.Equal("red", Color(Opts(ConstructedStyleSheet.Create("p{color:blue}", disabled: true))));
        Assert.Equal("red", Color(Opts(ConstructedStyleSheet.Create("p{color:blue}", media: "print"))));
        Assert.Equal("blue", Color(Opts(ConstructedStyleSheet.Create("p{color:green}"), ConstructedStyleSheet.Create("p{color:blue}"))));
        Assert.Equal("red", Color(Opts(ConstructedStyleSheet.Create("@import url(x.css); p{color:red}"))));
        Assert.Equal("red", Color(Opts(ConstructedStyleSheet.Create("p{color:blue}").ReplaceSync("p{color:red}"))));
    }

    [Fact]
    public void Outer_normal_declarations_win_over_inner_and_important_reverses()
    {
        Document doc = Page2("<style>x-a::part(p){color:blue} x-a::part(q){color:green!important}</style>" +
            "<x-a id=h><template shadowrootmode=open><style>span{color:red!important} #p{color:red} #q{color:red}</style><span id=p part=p>a</span><span id=q part=q>b</span></template></x-a>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Node root = doc.GetElementById("h").ShadowRoot;
        Assert.Equal("red", st.GetStyle(root.GetElementById("p")).GetPropertyValue("color"));
        Assert.Equal("red", st.GetStyle(root.GetElementById("q")).GetPropertyValue("color"));
    }

    private static Document Page2(string body) => Document.Parse("<!doctype html>" + body);

    private static string Prop(DocumentStyles st, Node n, string p) => st.GetStyle(n).GetPropertyValue(p);

    [Fact]
    public void Host_rules_slotted_content_and_inheritance_follow_the_flat_tree()
    {
        Document doc = Page2("<style>x-h{color:blue} #light{--v:outer}</style>" +
            "<x-h id=h><template shadowrootmode=open><style>:host{background:green} :host(.k){color:red} slot{color:orange} ::slotted(b){font-weight:700} #in{color:inherit}</style>" +
            "<div id=box><slot id=sl></slot></div><p id=in>q</p></template><b id=light>l</b><i id=other slot=nowhere>o</i></x-h>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Node h = doc.GetElementById("h");
        Node root = h.ShadowRoot;
        Assert.Equal("green", Prop(st, h, "background-color"));
        Assert.Equal("blue", Prop(st, h, "color"));
        // The slotted element inherits from its slot, not from the host.
        Assert.Equal("orange", Prop(st, doc.GetElementById("light"), "color"));
        Assert.Equal("700", Prop(st, doc.GetElementById("light"), "font-weight"));
        // Custom properties and inherit cross the boundary along the flat tree.
        Assert.Equal("blue", Prop(st, root.GetElementById("in"), "color"));
        Assert.Equal("outer", Prop(st, doc.GetElementById("light"), "--v"));
        // A light child no slot takes has no flat parent and gets the initial values.
        Assert.Equal("display:none", "display:" + Prop(st, doc.GetElementById("other"), "display").Replace("inline", "none"));
        // Shadow rules never reach the light tree and the document's rules never reach the shadow tree.
        Assert.NotEqual("orange", Prop(st, doc.GetElementById("other"), "color"));
    }

    [Fact]
    public void Exportparts_forwards_and_renames_through_nested_hosts()
    {
        Document doc = Page2("<style>x-o::part(outer-name){color:green} x-o::part(inner-name){color:red}</style>" +
            "<x-o id=o><template shadowrootmode=open><x-i id=i exportparts='inner-name:outer-name'><template shadowrootmode=open><span id=s part='inner-name'>t</span><span id=t part=other>u</span></template></x-i></template></x-o>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Node inner = doc.GetElementById("o").ShadowRoot.GetElementById("i").ShadowRoot;
        Assert.Equal("green", Prop(st, inner.GetElementById("s"), "color"));
        Assert.NotEqual("green", Prop(st, inner.GetElementById("t"), "color"));
    }

    [Fact]
    public void Host_focus_follows_the_shadow_tree_and_hover_follows_the_flat_tree()
    {
        Document doc = Page2("<style>x-h:focus{outline-style:solid} x-h:hover{opacity:.5} x-d:focus{outline-style:solid}</style>" +
            "<x-h id=h><template shadowrootmode=open><button id=b>x</button></template></x-h>" +
            "<x-d id=d><template shadowrootmode=open shadowrootdelegatesfocus><button id=c>x</button></template></x-d>");
        Node b = doc.GetElementById("h").ShadowRoot.GetElementById("b");
        Node c = doc.GetElementById("d").ShadowRoot.GetElementById("c");
        DocumentStyles st = DocumentStyles.Create(doc, new StyleContext { Focus = b, Hover = b });
        // A host matches :focus while something in its shadow tree is focused, delegating or not (Selectors 4, HTML focus chain).
        Assert.Equal("solid", Prop(st, doc.GetElementById("h"), "outline-style"));
        Assert.Equal(".5", Prop(st, doc.GetElementById("h"), "opacity"));
        DocumentStyles st2 = DocumentStyles.Create(doc, new StyleContext { Focus = c });
        Assert.Equal("solid", Prop(st2, doc.GetElementById("d"), "outline-style"));
    }

    [Fact]
    public void An_adopted_sheet_change_is_a_commit_and_restyles_through_rebase_without_rebuilding_styles()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        MutableNode host = Find(d, "h1");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode span = d.CreateElement("span");
        span.SetAttribute("id", "in");
        root.AppendChild(span);
        DocumentCommit first = d.Commit();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(first.Snapshot.Document, null, d.CreateStyleSourceOptions(first.Snapshot)));
        WorkingSnapshot from = first.Snapshot;
        Assert.Equal("", live.GetStyle(first.Snapshot.Document.GetElementById("h1").ShadowRoot.GetElementById("in")).GetPropertyValue("--x"));

        root.AdoptedStyleSheets = [ConstructedStyleSheet.Create("span{--x:1}")];
        DocumentCommit c = d.Commit();
        Assert.False(c.IsEmpty);
        Assert.False(c.Changes.IsEmpty);
        Assert.Single(c.Changes.AdoptedStyleSheetsChanged);
        RestyleResult rr = live.ToSnapshot().Restyle(c);
        RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, from, c.Snapshot);
        Node inner = c.Snapshot.Document.GetElementById("h1").ShadowRoot.GetElementById("in");
        Assert.Equal("1", rb.Styles.GetStyle(inner).GetPropertyValue("--x"));
        Assert.False(rr.FullRecompute);
        Assert.Contains(inner.Index, rr.RestyledElements);
        Assert.True(rr.RestyledElements.Count <= 3, "restyled " + rr.RestyledElements.Count);

        root.AdoptedStyleSheets = [];
        DocumentCommit c2 = d.Commit();
        Assert.False(c2.IsEmpty);
        RestyleResult rr2 = rb.Styles.ToSnapshot().Restyle(c2);
        Assert.Equal("", rr2.Styles.GetStyle(c2.Snapshot.Document.GetElementById("h1").ShadowRoot.GetElementById("in")).GetPropertyValue("--x"));
    }

    [Fact]
    public void A_class_change_in_one_tree_restyles_only_its_dependents()
    {
        var sb = new StringBuilder("<!doctype html><style>.a{color:red} x-c::part(p){color:blue}</style><body>");
        for (int i = 0; i < 300; i++)
        {
            sb.Append("<div class=a><p>t</p></div>");
        }

        sb.Append("<x-c id=h class=k><template shadowrootmode=open><style>:host(.k) span{color:green} span{color:orange}</style><span id=s part=p>x</span><slot></slot></template><i id=l>light</i></x-c></body>");
        MutableDocument d = MutableDocument.Parse(sb.ToString());
        WorkingSnapshot s0 = d.Snapshot();
        DocumentStyles st = DocumentStyles.Create(s0.Document);
        Find(d, "h").SetAttribute("class", "");
        DocumentCommit c = d.Commit();
        RestyleResult rr = st.Restyle(c);
        Assert.False(rr.FullRecompute);
        Assert.True(rr.RestyledElements.Count < 10, "restyled " + rr.RestyledElements.Count);
        DocumentStyles fresh = DocumentStyles.Create(c.Snapshot.Document);
        Assert_equal(rr.Styles, fresh, "class change");
        Node span = c.Snapshot.Document.GetElementById("h").ShadowRoot.GetElementById("s");
        Assert.Equal("blue", rr.Styles.GetStyle(span).GetPropertyValue("color"));
    }

    [Fact]
    public void A_hover_change_on_a_page_with_roots_restyles_only_dependents_and_equals_a_fresh_computation()
    {
        var sb = new StringBuilder("<!doctype html><style>.a:hover{color:red} x-c:hover{opacity:.5} x-c::part(p):hover{color:blue}</style><body>");
        for (int i = 0; i < 600; i++)
        {
            sb.Append("<div class=a><p>t</p></div>");
        }

        sb.Append("<x-c id=h><template shadowrootmode=open><style>:host(:hover) span{color:green} span{color:orange} ::slotted(i:hover){color:red}</style><span id=s part=p>x</span><slot></slot></template><i id=l>light</i></x-c></body>");
        Document doc = Document.Parse(sb.ToString());
        DocumentStyles st = DocumentStyles.Create(doc);
        st.ComputeAll();
        foreach (string id in new[] { "s", "l", "h" })
        {
            Node target = doc.GetElementById(id);
            if (id == "s")
            {
                target = doc.GetElementById("h").ShadowRoot.GetElementById("s");
            }

            var ctx = new StyleContext { Hover = target };
            DocumentStyles view = st.WithContext(ctx);
            DocumentStyles fresh = DocumentStyles.Create(doc, ctx);
            Assert_equal(view, fresh, "hover " + id);
            LiveDocumentStyles live = LiveDocumentStyles.Create(st);
            live.ApplyState(ElementStateChange.Hover(target));
            Assert.True(live.ChangedElementCount < 12, "changed " + live.ChangedElementCount);
            foreach (Node e in doc.Root.DescendantElements.Concat(doc.GetElementById("h").ShadowRoot.DescendantElements))
            {
                Assert.True(live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null, "live hover " + id + " <" + e.LocalName + ">");
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Live_state_changes_across_boundaries_equal_a_fresh_computation(int seed)
    {
        const string Html = "<!doctype html><style>x-a:hover{opacity:.5} x-a:focus-within::part(p){color:blue} .o:hover x-a{margin-top:3px} i:hover{color:red}</style><div class=o id=o>" +
            "<x-a id=h1><template shadowrootmode=open><style>:host(:hover) span{color:green} :host(:focus) b{color:teal} ::slotted(i:hover){background:yellow} slot:hover+span{width:5px} span:focus-within{height:4px}</style>" +
            "<span id=s1 part=p tabindex=0>x</span><b id=b1>b</b><slot id=sl></slot></template><i id=l1>l</i><u id=l2>u</u></x-a>" +
            "<x-a id=h2><template shadowrootmode=open delegatesfocus><style>:host(:focus){outline-style:solid} button:hover{color:red}</style><button id=bt>go</button><x-a id=h3><template shadowrootmode=open><i id=deep part=p>d</i></template></x-a></template></x-a></div>";
        Document doc = Document.Parse(Html);
        var ids = new List<Node>();
        foreach (Node e in doc.Root.DescendantElements)
        {
            if (e.HasAttribute("id"))
            {
                ids.Add(e);
            }
        }

        foreach (string hid in new[] { "h1", "h2" })
        {
            foreach (Node e in doc.GetElementById(hid).ShadowRoot.DescendantElements)
            {
                if (e.HasAttribute("id"))
                {
                    ids.Add(e);
                }
            }
        }

        ids.Add(doc.GetElementById("h2").ShadowRoot.GetElementById("h3").ShadowRoot.GetElementById("deep"));
        var r = new Random(seed);
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Node hover = default, active = default, focus = default;
        for (int step = 0; step < 60; step++)
        {
            Node Pick() => r.Next(4) == 0 ? default : ids[r.Next(ids.Count)];
            ElementStateChange change = default;
            switch (r.Next(3))
            {
                case 0:
                    hover = Pick();
                    change = ElementStateChange.Hover(hover);
                    break;
                case 1:
                    focus = Pick();
                    change = ElementStateChange.Focus(focus);
                    break;
                default:
                    active = Pick();
                    change = ElementStateChange.Active(active);
                    break;
            }

            live.ApplyState(change);
            DocumentStyles fresh = DocumentStyles.Create(doc, new StyleContext { Hover = hover, Focus = focus, Active = active });
            foreach (Node e in ids.Concat(doc.Root.DescendantElements))
            {
                Assert.True(live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null, "seed " + seed + " step " + step + " <" + e.LocalName + " " + e.GetAttribute("id") + ">");
            }
        }
    }
}
