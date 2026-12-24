using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The fullscreen flag: <c>:fullscreen</c>, its user-agent rules, and its end when the element leaves the document (Fullscreen Standard).</summary>
public class FullscreenTests
{
    // Every way a rule can depend on the state: the element, logical pseudo-classes, :has() up and sideways, combinators, pseudo-elements,
    // inheritance, hover chains, and the rules of shadow trees.
    private const string Page = """
        <!doctype html><html><head><style>
        .a:fullscreen{color:red} .b:-webkit-full-screen{color:blue} :not(:fullscreen).b{letter-spacing:1px} :is(:fullscreen,.z) i{opacity:.5}
        section:has(:fullscreen){margin:1px} div:has(> .a:fullscreen){padding:2px} .a:fullscreen + p{color:green} .a:fullscreen ~ em{color:teal}
        p:has(+ x-host:fullscreen){color:navy} x-host:fullscreen ~ em{font-style:normal} body:has(x-host:fullscreen) h1{color:olive}
        .a:fullscreen::before{content:"f"} section:has(:fullscreen)::after{content:"s"} :modal b{text-indent:3px} div:hover{outline-style:solid}
        :fullscreen::backdrop{opacity:.9} x-host:fullscreen::part(p){color:maroon}
        </style></head><body><h1>h</h1>
        <section><div id=d><div class=a id=a><i>i</i><b>b</b></div><p>p</p><em>e</em></div></section>
        <section><div class=b id=b><i id=bi>i</i></div></section>
        <p id=before>q</p><x-host id=h><template shadowrootmode=open><style>:host(:fullscreen){background-color:yellow}
        div:fullscreen{color:purple} div:has(:fullscreen) span{color:orange} :host(:fullscreen) span{opacity:.25}</style>
        <div id=s><x-inner id=n><template shadowrootmode=open><i id=deep>deep</i></template></x-inner><span part=p>x</span></div><slot></slot></template>
        <div id=slotted class=a>l</div></x-host><em>after</em><iframe id=f></iframe><div id=c style="display:contents"><b>c</b></div>
        </body></html>
        """;

    private static readonly PseudoElementKind[] Pseudos = [PseudoElementKind.Before, PseudoElementKind.After, PseudoElementKind.Backdrop];

    private static IEnumerable<Node> Elements(Document d)
    {
        var stack = new Stack<Node>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement)
            {
                yield return n;
                if (!n.ShadowRoot.IsNull)
                {
                    stack.Push(n.ShadowRoot);
                }
            }

            foreach (Node c in n.ChildNodes)
            {
                stack.Push(c);
            }
        }
    }

    private static Node Id(Document d, string id) => Elements(d).First(e => e.GetAttribute("id") == id);

    private static string Matching(Document d, string selector, FormStateOverrides form)
    {
        var options = new SelectorMatchOptions { State = new InteractionState { FormState = form } };
        SelectorList list = SelectorList.Parse(selector);
        return string.Join(' ', Elements(d).Where(e => e.Matches(list, options)).Select(e => e.GetAttribute("id") ?? e.LocalName).Order(StringComparer.Ordinal));
    }

    private static void AssertSame(Func<Node, ComputedStyle> actual, Func<Node, ComputedStyle> expected, Func<Node, PseudoElementKind, ComputedStyle?> actualPseudo, Func<Node, PseudoElementKind, ComputedStyle?> expectedPseudo, Document d, string what)
    {
        foreach (Node e in Elements(d))
        {
            string? diff = actual(e).FirstComputedDifference(expected(e));
            Assert.True(diff is null, $"{what}: <{e.LocalName} id={e.GetAttribute("id")}> differs in {diff}: {actual(e).GetComputedValue(diff ?? "color")} for {expected(e).GetComputedValue(diff ?? "color")}");
            foreach (PseudoElementKind k in Pseudos)
            {
                ComputedStyle? a = actualPseudo(e, k);
                ComputedStyle? b = expectedPseudo(e, k);
                Assert.True((a is null) == (b is null) && (a is null || a.FirstComputedDifference(b!) is null),
                    $"{what}: {k} of <{e.LocalName} id={e.GetAttribute("id")}> differs ({(a is null ? "none" : b is null ? "present" : a.FirstComputedDifference(b))})");
            }
        }
    }

    private static void AssertSame(DocumentStyles actual, DocumentStyles expected, string what) =>
        AssertSame(actual.GetStyle, expected.GetStyle, actual.GetPseudoStyle, expected.GetPseudoStyle, expected.Document, what);

    private static void AssertSame(LiveDocumentStyles actual, DocumentStyles expected, string what) =>
        AssertSame(actual.GetStyle, expected.GetStyle, actual.GetPseudoStyle, expected.GetPseudoStyle, expected.Document, what);

    [Fact]
    public void Fullscreen_elements_and_the_shadow_hosts_above_them_match()
    {
        Document d = Document.Parse(Page);
        Assert.Equal(string.Empty, Matching(d, ":fullscreen", FormStateOverrides.Empty));
        FormStateOverrides two = FormStateOverrides.Empty.WithFullscreen(Id(d, "a"), true).WithFullscreen(Id(d, "b"), true);
        Assert.Equal("a b", Matching(d, ":fullscreen", two));
        Assert.Equal("a b", Matching(d, ":-webkit-full-screen", two));
        Assert.Equal("a b", Matching(d, ":modal", two));
        // A host of the element's tree, at any depth, matches :fullscreen; :modal is the element's own.
        FormStateOverrides deep = FormStateOverrides.Empty.WithFullscreen(Id(d, "deep"), true);
        Assert.Equal("deep h n", Matching(d, ":fullscreen", deep));
        Assert.Equal("deep", Matching(d, ":modal", deep));
        // A slotted element is in its host's tree of light children, not in the shadow tree.
        Assert.Equal("slotted", Matching(d, ":fullscreen", FormStateOverrides.Empty.WithFullscreen(Id(d, "slotted"), true)));
        // A variant made from another does not share what was worked out from it.
        Assert.Equal("a h s", Matching(d, ":fullscreen", deep.WithFullscreen(Id(d, "deep"), null).WithFullscreen(Id(d, "s"), true).WithFullscreen(Id(d, "a"), true)));
        Assert.Equal("deep h n", Matching(d, ":fullscreen", deep));
    }

    [Theory]
    [InlineData(":fullscreen", true)]
    [InlineData(":FullScreen", true)]
    [InlineData(":-webkit-full-screen", true)]
    [InlineData("x::part(a):-webkit-full-screen", true)]
    [InlineData("::slotted(:fullscreen)", true)]
    [InlineData(":host(:-webkit-full-screen)", true)]
    [InlineData(":-moz-full-screen", false)]
    [InlineData(":-ms-fullscreen", false)]
    [InlineData(":full-screen", false)]
    [InlineData("::before:fullscreen", false)]
    public void Which_names_parse(string selector, bool valid) => Assert.Equal(valid, SelectorList.IsValid(selector));

    [Fact]
    public void The_alias_serializes_as_written_in_lower_case()
    {
        Assert.Equal("div:-webkit-full-screen", SelectorList.Parse("div:-WEBKIT-FULL-SCREEN").ToString());
    }

    [Fact]
    public void The_state_shares_an_element_with_a_value_and_false_is_the_same_as_unset()
    {
        Document d = Document.Parse("<input id=i>");
        Node i = Id(d, "i");
        FormStateOverrides both = FormStateOverrides.Empty.WithValue(i, "v").WithFullscreen(i, true);
        Assert.Equal("v", both.GetValue(i));
        Assert.True(both.GetFullscreen(i));
        Assert.Equal("i", Matching(d, ":not(:placeholder-shown):fullscreen", both));
        Assert.Equal("v", both.WithFullscreen(i, false).GetValue(i));
        Assert.Null(both.WithFullscreen(i, false).GetFullscreen(i));
        Assert.True(both.WithValue(i, null).GetFullscreen(i));
        Assert.Same(FormStateOverrides.Empty, both.WithValue(i, null).WithFullscreen(i, null));
        Assert.Equal([i], both.GetDifferences(both.WithFullscreen(i, null)));
        Assert.Null(FormStateOverrides.Empty.WithFullscreen(i, false).GetFullscreen(i));

        MutableDocument m = MutableDocument.Parse("<input id=i>");
        MutableNode n = Mutation.MutableDocumentTests.Find(m, "i");
        n.Value = "v";
        m.SetFormState(n, FormStateKind.Fullscreen, true);
        n.Value = "w";
        Assert.True(m.GetFormState(n, FormStateKind.Fullscreen));
        m.SetFormState(n, FormStateKind.Fullscreen, false);
        Assert.Null(m.GetFormState(n, FormStateKind.Fullscreen));
        Assert.Equal("w", n.Value);
        Assert.Same(n.Document, m);
    }

    [Fact]
    public void The_user_agent_rules_apply_to_the_element_with_the_flag()
    {
        Document d = Document.Parse(Page);
        DocumentStyles plain = DocumentStyles.Create(d);
        var form = FormStateOverrides.Empty;
        foreach (string id in (string[])["a", "f", "c", "deep"])
        {
            form = form.WithFullscreen(Id(d, id), true);
        }

        DocumentStyles full = DocumentStyles.Create(d, new StyleContext { FormState = form });
        ComputedStyle a = full.GetStyle(Id(d, "a"));
        foreach ((string property, string value) in new[]
        {
            ("position", "fixed"), ("top", "0px"), ("right", "0px"), ("bottom", "0px"), ("left", "0px"), ("margin-top", "0px"),
            ("box-sizing", "border-box"), ("min-width", "0px"), ("max-width", "none"), ("min-height", "0px"), ("max-height", "none"),
            ("width", "100%"), ("height", "100%"), ("transform", "none"), ("object-fit", "contain"), ("display", "block"),
        })
        {
            Assert.True(value == a.GetComputedValue(property), property + ": " + a.GetComputedValue(property));
        }

        ComputedStyle frame = full.GetStyle(Id(d, "f"));
        Assert.Equal("none", frame.GetComputedValue("border-top-style"));
        Assert.Equal("0px", frame.GetComputedValue("padding-top"));
        Assert.Equal("block", frame.GetComputedValue("display"));
        Assert.Equal("block", full.GetStyle(Id(d, "c")).GetComputedValue("display"));
        Assert.Equal("contents", plain.GetStyle(Id(d, "c")).GetComputedValue("display"));
        ComputedStyle backdrop = full.GetPseudoStyle(Id(d, "a"), PseudoElementKind.Backdrop)!;
        Assert.Equal("rgb(0, 0, 0)", backdrop.GetComputedValue("background-color"));
        Assert.Equal("fixed", backdrop.GetComputedValue("position"));
        Assert.Equal("0px", backdrop.GetComputedValue("top"));
        Assert.Null(plain.GetPseudoStyle(Id(d, "a"), PseudoElementKind.Backdrop));

        // The hosts match author selectors and get none of the user-agent declarations.
        Assert.Equal("static", full.GetStyle(Id(d, "h")).GetComputedValue("position"));
        Assert.Equal("rgb(255, 255, 0)", full.GetStyle(Id(d, "h")).GetComputedValue("background-color"));
        Assert.Equal("static", full.GetStyle(Id(d, "n")).GetComputedValue("position"));

        // An important author declaration loses to the important user-agent one; object-fit is the author's to change.
        Document o = Document.Parse("<style>div{position:static!important;width:1px!important;object-fit:fill}</style><div id=x></div>");
        DocumentStyles os = DocumentStyles.Create(o, new StyleContext { FormState = FormStateOverrides.Empty.WithFullscreen(Id(o, "x"), true) });
        Assert.Equal("fixed", os.GetStyle(Id(o, "x")).GetComputedValue("position"));
        Assert.Equal("100%", os.GetStyle(Id(o, "x")).GetComputedValue("width"));
        Assert.Equal("fill", os.GetStyle(Id(o, "x")).GetComputedValue("object-fit"));

        // The document element matches and is left where it is.
        Node root = o.DocumentElement;
        DocumentStyles rs = DocumentStyles.Create(o, new StyleContext { FormState = FormStateOverrides.Empty.WithFullscreen(root, true) });
        Assert.Equal("static", rs.GetStyle(root).GetComputedValue("position"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Live_styles_and_context_changes_equal_fresh_styles(int seed)
    {
        var r = new Random(seed);
        Document d = Document.Parse(Page);
        List<Node> elements = Elements(d).Where(e => e.LocalName is not ("html" or "head" or "style" or "template")).ToList();
        string[] favored = ["a", "b", "deep", "s", "slotted", "h", "c", "f"];
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(d));
        DocumentStyles view = DocumentStyles.Create(d);
        FormStateOverrides form = FormStateOverrides.Empty;
        Node hover = default;
        for (int step = 0; step < 60; step++)
        {
            Node target = r.Next(3) == 0 ? elements[r.Next(elements.Count)] : Id(d, favored[r.Next(favored.Length)]);
            bool? value = form.GetFullscreen(target) is true || r.Next(5) == 0 ? null : true;
            if (step == 10 || step == 30)
            {
                hover = Id(d, step == 10 ? "bi" : "deep");
                live.ApplyState(ElementStateChange.Hover(hover));
            }

            form = form.WithFullscreen(target, value);
            live.ApplyFormState([FormStateChange.Fullscreen(target, value)]);
            var context = new StyleContext { FormState = form, Hover = hover };
            DocumentStyles fresh = DocumentStyles.Create(d, context);
            string what = $"seed {seed} step {step} {target.GetAttribute("id") ?? target.LocalName}={value}";
            AssertSame(live, fresh, "live, " + what);
            view = view.WithContext(context);
            AssertSame(view, fresh, "WithContext, " + what);
        }
    }

    [Fact]
    public void Removal_ends_the_state_and_a_move_keeps_it()
    {
        MutableDocument d = MutableDocument.Parse("<div id=o><div id=m><div id=i></div></div></div><div id=other></div><x-h id=h></x-h>");
        MutableNode Find(string id) => Mutation.MutableDocumentTests.Find(d, id);
        MutableNode o = Find("o"), m = Find("m"), i = Find("i"), other = Find("other"), h = Find("h");
        MutableNode body = o.Parent;
        void Set() => d.SetFormState(i, FormStateKind.Fullscreen, true);
        bool Is() => d.GetFormState(i, FormStateKind.Fullscreen) is true;

        Set();
        d.SetFormState(o, FormStateKind.Fullscreen, true);
        other.MoveBefore(m, default);
        Assert.True(Is());
        o.MoveBefore(m, default);

        // The element itself, then an ancestor; putting it back does not restore it.
        i.Remove();
        Assert.False(Is());
        m.AppendChild(i);
        Assert.False(Is());
        Assert.True(d.GetFormState(o, FormStateKind.Fullscreen));
        Set();
        m.Remove();
        Assert.False(Is());
        o.AppendChild(m);
        Assert.False(Is());

        // Moving by inserting is a removal first.
        Set();
        other.AppendChild(m);
        Assert.False(Is());
        o.AppendChild(m);

        Set();
        o.SetTextContent("t");
        Assert.False(Is());
        o.AppendChild(m);
        Set();
        o.SetInnerHtml("<p></p>");
        Assert.False(Is());
        o.AppendChild(m);

        // Through a shadow root: the host's removal ends it.
        MutableNode shadow = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        shadow.AppendChild(m);
        Set();
        Assert.False(d.Root.QuerySelector("x-h:fullscreen").IsNull);
        h.Remove();
        Assert.False(Is());
        body.AppendChild(h);
        Assert.False(Is());
    }

    [Fact]
    public void The_live_view_follows_a_move_under_another_host()
    {
        MutableDocument d = MutableDocument.Parse("<x-a id=a><template shadowrootmode=open><div id=i></div></template></x-a><x-b id=b><template shadowrootmode=open></template></x-b>");
        MutableNode a = Mutation.MutableDocumentTests.Find(d, "a"), b = Mutation.MutableDocumentTests.Find(d, "b");
        MutableNode i = a.ShadowRoot.FirstChild;
        d.SetFormState(i, FormStateKind.Fullscreen, true);
        Assert.True(a.Matches(":fullscreen"));
        Assert.False(b.Matches(":fullscreen"));
        b.ShadowRoot.MoveBefore(i, default);
        Assert.False(a.Matches(":fullscreen"));
        Assert.True(b.Matches(":fullscreen"));
        Assert.True(i.Matches(":fullscreen"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void A_commit_drops_the_state_of_removed_elements_and_restyles_as_fresh(int seed)
    {
        var r = new Random(seed);
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot snap = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(snap.Document));

        // The elements the steps move about, all from the first tree: a, its parent, b, the host, and two inside shadow trees.
        List<MutableNode> nodes = Elements(snap.Document).Where(e => e.GetAttribute("id") is not null || e.LocalName is "section" or "p" or "em")
            .Select(snap.ToMutable).ToList();
        for (int commit = 0; commit < 40; commit++)
        {
            var changes = new List<FormStateChange>();
            MutableNode set = nodes[r.Next(nodes.Count)];
            if (set.IsConnected)
            {
                d.SetFormState(set, FormStateKind.Fullscreen, r.Next(4) == 0 ? null : true);
                d.TakeFormStateChanges(snap, changes);
                live.ApplyFormState(changes.ToArray());
            }

            for (int step = r.Next(1, 4); step > 0; step--)
            {
                MutableNode x = nodes[r.Next(nodes.Count)];
                MutableNode to = nodes[r.Next(nodes.Count)];
                try
                {
                    switch (r.Next(4))
                    {
                        case 0:
                            to.AppendChild(x);
                            break;
                        case 1:
                            to.MoveBefore(x, to.FirstChild);
                            break;
                        case 2:
                            MutableNode parent = x.Parent, next = x.NextSibling;
                            if (parent.IsNull)
                            {
                                break;
                            }

                            x.Remove();
                            if (next.IsNull)
                            {
                                parent.AppendChild(x);
                            }
                            else
                            {
                                parent.InsertBefore(x, next);
                            }

                            break;
                        default:
                            x.Remove();
                            to.AppendChild(x);
                            break;
                    }
                }
                catch (DomException)
                {
                    // Into itself, or a move across roots: nothing changed.
                }
            }

            DocumentCommit c = d.Commit();
            if (c.IsEmpty)
            {
                continue;
            }

            string what = $"seed {seed} commit {commit}";
            RestyleResult rr = live.ToSnapshot().Restyle(c);
            var context = new StyleContext { FormState = d.GetFormStateOverrides(c.Snapshot) };
            DocumentStyles fresh = DocumentStyles.Create(c.Snapshot.Document, context);
            Assert.True(context.FormState.Equals(rr.Styles.Context.FormState), what + ": the restyled context has other state");
            AssertSame(rr.Styles, fresh, "restyle, " + what);
            live = LiveDocumentStyles.Rebase(live, rr, snap, c.Snapshot).Styles;
            snap = c.Snapshot;
            AssertSame(live, fresh, "rebase, " + what);
        }
    }

    [Fact]
    public void Removed_and_put_back_in_one_commit_is_no_longer_fullscreen()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot s0 = d.Snapshot();
        MutableNode a = Mutation.MutableDocumentTests.Find(d, "a");
        d.SetFormState(a, FormStateKind.Fullscreen, true);
        DocumentStyles styles = DocumentStyles.Create(s0.Document, new StyleContext { FormState = d.GetFormStateOverrides(s0) });
        Assert.Equal("fixed", styles.GetStyle(s0.ToNode(a)).GetComputedValue("position"));
        MutableNode parent = a.Parent, next = a.NextSibling;
        a.Remove();
        parent.InsertBefore(a, next);
        DocumentCommit c = d.Commit();
        RestyleResult rr = styles.Restyle(c);
        Assert.Equal("static", rr.Styles.GetStyle(c.Snapshot.ToNode(a)).GetComputedValue("position"));
        Assert.Contains(c.Snapshot.ToNode(a).Index, rr.RestyledElements);
        Assert.True(rr.Styles.Context.FormState.IsEmpty);

        // Set again before the next commit, it stays.
        d.SetFormState(a, FormStateKind.Fullscreen, true);
        a.Remove();
        parent.InsertBefore(a, next);
        d.SetFormState(a, FormStateKind.Fullscreen, true);
        a.Parent.SetAttribute("data-x", "1");
        DocumentCommit c2 = d.Commit();
        DocumentStyles with = rr.Styles.WithContext(rr.Styles.Context with { FormState = FormStateOverrides.Empty.WithFullscreen(c.Snapshot.ToNode(a), true) });
        Assert.Equal("fixed", with.Restyle(c2).Styles.GetStyle(c2.Snapshot.ToNode(a)).GetComputedValue("position"));
    }

    [Fact]
    public void A_document_that_never_had_one_reports_no_fullscreen_state()
    {
        MutableDocument d = MutableDocument.Parse("<input id=i type=checkbox>");
        WorkingSnapshot s = d.Snapshot();
        MutableNode i = Mutation.MutableDocumentTests.Find(d, "i");
        var changes = new List<FormStateChange>();
        d.SetFormState(i, FormStateKind.Checked, true);
        d.TakeFormStateChanges(s, changes);
        Assert.DoesNotContain(changes, c => c.Kind == FormStateKind.Fullscreen);

        d.SetFormState(i, FormStateKind.Fullscreen, true);
        d.ClearFormStateOverrides();
        changes.Clear();
        d.TakeFormStateChanges(s, changes);
        Assert.Contains(changes, c => c.Kind == FormStateKind.Fullscreen && c.Value is null);
    }
}
